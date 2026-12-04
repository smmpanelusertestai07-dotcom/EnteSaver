class_name RoomList
extends RefCounted
## CUSTOM ROOM's list page (LobbyFriends, the "rooms" page), laid out as the reference's room list
## with our own drawing: side tabs that filter by team size with the live number of rooms on each
## (ALL TEAM SIZES / SOLO / DUO / SQUAD), a field at the top right ALL ROOMS / OPEN ONLY (rooms with a free
## place), the rows, and a bottom bar: REFRESH, the room ID field with PASTE and SEARCH, QUICK JOIN and
## the yellow CREATE.
## A row (PublicRoom_<code>, 88 px): the map's picture with its name on a dark strip, then an amber
## plate that brightens to the right under slanted bands, a hazard edge along its foot and a cut
## corner: the room's name over "ID <code>" and its host, the mode over the rules, the team size over
## a people mark and n / max, a padlock when it has a password, a divider and the join mark (a flag
## with a plus). A full room is dimmed, reads FULL and sorts last; a room whose match runs reads
## PLAYING in gold where the join mark is (NetRooms "playing": not joined, QUICK JOIN skips it) and
## is back to normal when its host opens it again. A tap on the join mark joins (the password asked
## first when it has one); a tap on the rest of the row opens its RULES SHEET over the list
## (RoomSheet: the mode in yellow caps, the team size, the whole rule table with what is off
## CLASSIC in yellow, JOIN at its foot; a tap outside closes it).
## A PAID CUSTOM room (its challenge on the game's server: ServerApi.fetch_open's list, matched by
## the room's ID and its host, ServerApi.card_for) is marked on its picture: our coin and "ENTRY 20"
## in gold on a dark band at its top, "POOL 80" (the fee x the places) on its foot strip; its RULES
## SHEET says the same under the mode line (RoomSheetFee). Its JOIN asks the fee first
## (LobbyFriends.join_public). The list is read from the server when the page opens and on REFRESH.
## The head's count: the rooms that can be joined now (NetRooms.joinable), then the full ones and
## those playing. For LOOK_MS after the listening (re)starts (the page opened, REFRESH, the relay
## back) an empty list says LOOKING FOR ROOMS. REFRESH re-reads the list at once (back to its top)
## and then counts REFRESH_S down where its mark is.
## The list is LIVE (NetRooms): a new room, a closed one and every join or leave show within a
## moment; nothing is drawn again while only the cards' times change. The rows are KEPT (fill): a
## room that stays keeps its node and its place among the rooms of its kind (a new room goes under
## them), so a finger that comes down on a row joins the room that row showed; when a row above
## goes, the rows under it move up and NetRooms.moved_ms says so (LobbyFriends.room_tapped lets a
## tap right after that pass). A room whose host plays an older version that cannot prove its
## answers is dimmed and reads UPDATE where the join mark is (a tap says why it cannot be joined).
## Under the rows a line says so when rooms are hidden because this phone's clock is wrong
## (RoomsClock: NetRooms.hidden_for_time).
## Node names: RoomsTab_<0|1|2|4>, RoomsOpenOnly, RoomsCount, PublicRoom_<code>, RoomsMore,
## RoomsClock, RoomsEmpty (RoomsEmptyCreate), RoomsBar with RoomsRefresh, RoomsIdField, RoomsPaste,
## RoomsJoin (the search square), RoomsQuick, RoomsCreate.

const SIZE_TABS := [[0, "ALL TEAM SIZES"], [1, "SOLO"], [2, "DUO"], [4, "SQUAD"]]
const SIZE_WORD := {1: "SOLO", 2: "DUO", 4: "SQUAD"}
const ROW_H := 88.0
const PIC_W := 176.0
const PLATE_A := Color(0.36, 0.23, 0.04, 0.96)       # the row's plate, left ..
const PLATE_B := Color(0.76, 0.51, 0.05, 0.96)       # .. to right (white caps stay readable on it)
const MAP_NAME := "CARGO CAGE"
const JOIN_W := 104.0                # the join mark's part of a row (a tap there joins, elsewhere: the rules)
const LOOK_MS := 2000
const REFRESH_S := 10
const PLAYING_GOLD := Color(1.0, 0.8, 0.28)

static var refresh_until := 0        # (the countdown outlives the page being built again)


## The side tabs: the team-size filter, each with the number of rooms it would list.
static func build_tabs(lf: LobbyFriends, tabs: VBoxContainer) -> void:
	for t: Array in SIZE_TABS:
		var n := int(t[0])
		var b := UI.side_tab(String(t[1]), lf.rooms_size == n, 19, Vector2(0, 64))
		b.name = "RoomsTab_%d" % n
		b.set_meta("word", String(t[1]))
		b.pressed.connect(func() -> void:
			if lf.rooms_size != n:
				lf.rooms_size = n
				lf.open("rooms"))
		tabs.add_child(b)


## The head row: the section title with its "?", the number of rooms, and the OPEN ONLY field.
static func build_head(lf: LobbyFriends, v: VBoxContainer, help_text: String) -> void:
	var head := HBoxContainer.new()
	head.add_theme_constant_override("separation", 10)
	head.add_child(kind_tab(lf, false))
	head.add_child(kind_tab(lf, true))
	head.add_child(UI.help_button(PAID_HELP if lf.rooms_paid else help_text))
	var n := UI.label("", 18, UI.ACCENT, "heavy")
	n.name = "RoomsCount"
	n.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	n.size_flags_vertical = Control.SIZE_FILL
	head.add_child(n)
	var gap := Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	gap.mouse_filter = Control.MOUSE_FILTER_IGNORE
	head.add_child(gap)
	var only := RoomCreate.field("OPEN ONLY" if lf.rooms_open_only else "ALL ROOMS", true)
	only.name = "RoomsOpenOnly"
	only.custom_minimum_size = Vector2(230, UI.TOUCH_MIN)
	only.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	only.pressed.connect(func() -> void:
		lf.rooms_open_only = not lf.rooms_open_only
		lf.open("rooms"))
	head.add_child(only)
	v.add_child(head)


## The bottom bar under the list.
static func build_bar(lf: LobbyFriends, v: VBoxContainer) -> void:
	var bar := HBoxContainer.new()
	bar.name = "RoomsBar"
	bar.add_theme_constant_override("separation", 8)
	var again := icon_button("refresh")
	again.name = "RoomsRefresh"
	again.tooltip_text = "REFRESH"
	again.pressed.connect(func() -> void:
		if Time.get_ticks_msec() < refresh_until:
			return
		Game.cloud_service().refresh_rooms()
		Server.fetch_open(true)          # (the PAID rooms again too)
		if lf._net_scroll and is_instance_valid(lf._net_scroll):
			lf._net_scroll.scroll_vertical = 0      # (back to the top: the list is read again)
		refresh_until = Time.get_ticks_msec() + REFRESH_S * 1000
		count_down(again))
	bar.add_child(again)
	if Time.get_ticks_msec() < refresh_until:
		count_down(again)
	var code := lf._text_field("TAP TO ENTER A ROOM ID", 6, true)
	code.name = "RoomsIdField"
	code.size_flags_horizontal = Control.SIZE_FILL
	code.custom_minimum_size = Vector2(330, UI.TOUCH_MIN)
	code.add_theme_font_size_override("font_size", 20)
	bar.add_child(code)
	var paste := icon_button("paste")
	paste.name = "RoomsPaste"
	paste.tooltip_text = "PASTE"
	paste.pressed.connect(func() -> void:
		var d := digits(DisplayServer.clipboard_get()).left(6)
		if d == "":
			lf.note("NOTHING TO PASTE: COPY A 6-DIGIT ROOM ID FIRST")
			return
		code.text = d
		code.caret_column = d.length())
	bar.add_child(paste)
	var go := UI.search_button(UI.TOUCH_MIN)
	go.name = "RoomsJoin"
	go.tooltip_text = "JOIN BY ID"
	var join := func() -> void: lf.join_by_id(code.text)
	go.pressed.connect(join)
	code.text_submitted.connect(func(_t: String) -> void: join.call())
	bar.add_child(go)
	var gap := Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	gap.mouse_filter = Control.MOUSE_FILTER_IGNORE
	bar.add_child(gap)
	if not lf.rooms_paid:
		var quick := UI.button("QUICK JOIN", 19, "light", Vector2(200, UI.TOUCH_MIN))
		quick.name = "RoomsQuick"
		quick.pressed.connect(lf.quick_join)
		bar.add_child(quick)
	var make := UI.button("CREATE PAID" if lf.rooms_paid else "CREATE", 22, "primary", Vector2(250 if lf.rooms_paid else 210, UI.TOUCH_MIN))
	make.name = "RoomsCreate"
	make.pressed.connect(lf.create_page.bind(lf.rooms_paid))
	bar.add_child(make)
	v.add_child(bar)


## REFRESH after a tap: dimmed, the seconds left where its mark is, itself again at the end.
static func count_down(b: Button) -> void:
	b.disabled = true
	b.queue_redraw()
	var t := Timer.new()
	t.wait_time = 0.25
	t.autostart = true
	b.add_child(t)
	t.timeout.connect(func() -> void:
		if Time.get_ticks_msec() >= refresh_until:
			b.disabled = false
			t.queue_free()
		b.queue_redraw())


## Whether an empty list is still being heard: the first LOOK_MS after the listening (re)started.
static func looking(cloud: Cloud, ticks := Time.get_ticks_msec()) -> bool:
	return cloud.status == "online" and ticks - cloud._rooms_sub_ms < LOOK_MS


## Only the digits of a text (a pasted "ROOM 123 456" is 123456).
static func digits(t: String) -> String:
	var d := ""
	for ch in t:
		if ch >= "0" and ch <= "9":
			d += ch
	return d


## A square of the bottom bar with our own drawn mark: "refresh" (two turning arrows) or "paste"
## (a clipboard).
static func icon_button(kind: String) -> Button:
	var b := Button.new()
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(UI.TOUCH_MIN, UI.TOUCH_MIN)
	b.add_theme_stylebox_override("normal", UI.chamfer(Color(0.2, 0.19, 0.21, 0.95), 6, 1, Color(1, 1, 1, 0.22), 0.0, ["br"]))
	b.add_theme_stylebox_override("hover", UI.chamfer(Color(0.27, 0.26, 0.28, 0.95), 6, 1, Color(1, 1, 1, 0.35), 0.0, ["br"]))
	b.add_theme_stylebox_override("pressed", UI.chamfer(Color(UI.ACCENT, 0.35), 6, 1, UI.ACCENT, 0.0, ["br"]))
	b.add_theme_stylebox_override("focus", StyleBoxEmpty.new())
	b.add_theme_stylebox_override("disabled", UI.chamfer(Color(0.14, 0.13, 0.15, 0.95), 6, 1, Color(1, 1, 1, 0.12), 0.0, ["br"]))
	b.draw.connect(func() -> void:
		var c := b.size * 0.5
		var ink := UI.ACCENT if b.is_pressed() else UI.TEXT
		if kind == "refresh" and b.disabled and Time.get_ticks_msec() < refresh_until:
			# the countdown in place of the mark
			var left := ceili(float(refresh_until - Time.get_ticks_msec()) / 1000.0)
			HudDraw.text(b, str(left), c + Vector2(0, 1), 22, UI.TEXT_DIM, 1, 0, "number")
		elif kind == "refresh":
			var r := b.size.y * 0.21
			for k in 2:
				var a0 := PI * float(k) + 0.5
				b.draw_arc(c, r, a0, a0 + PI * 0.72, 16, ink, 3.0, true)
				var tip := c + Vector2.from_angle(a0 + PI * 0.72) * r
				var dir := Vector2.from_angle(a0 + PI * 0.72 + PI * 0.5)
				var side := dir.orthogonal()
				b.draw_colored_polygon(PackedVector2Array([tip + dir * 7.0, tip + side * 6.0, tip - side * 6.0]), ink)
		else:
			var body := Rect2(c + Vector2(-10, -11), Vector2(20, 25))
			b.draw_rect(body, ink, false, 2.5)
			b.draw_rect(Rect2(c + Vector2(-5, -15), Vector2(10, 7)), ink)
			for i in 3:
				b.draw_rect(Rect2(body.position + Vector2(5, 9 + i * 5), Vector2(10, 1.5)), ink))
	b.pressed.connect(func() -> void: Audio.play("ui_click", -4.0))
	return b


## What the rows of the page show now, as one text: drawn again only when it changes (a card that
## is only refreshed changes nothing here).
static func signature(rooms: Array, more: int, status: String, lf: LobbyFriends, hidden := 0) -> String:
	var parts := PackedStringArray(["rooms", status, str(lf.rooms_size), str(lf.rooms_open_only), str(more), str(hidden)])
	for e: Dictionary in rooms:
		parts.append(shown(e))
	return "|".join(parts)


## What a row shows of its room: its card (NetRooms.shown) and its ENTRY when it is a PAID room.
static func shown(e: Dictionary) -> String:
	return NetRooms.shown(e) + Server.paid_tag(String(e.get("code", "")), String(e.get("id", "")))


## The list page's rows, the tabs' numbers and the count, from the live list. A row is made once per
## room (its host) and kept while the room is listed: it is drawn again when what it shows changed,
## taken out when the room went, and never made again for another room's sake.
static func fill(lf: LobbyFriends, cloud: Cloud, list: VBoxContainer, page: Control) -> void:
	if lf.rooms_paid:
		fill_paid(lf, list, page)
		return
	var hub := NetRooms.hub()
	var online := cloud.status == "online"
	var ticks := Time.get_ticks_msec()
	var free := func(e: Dictionary) -> bool: return Server.card_for(String(e.get("code", "")), String(e.get("id", ""))).is_empty()
	var all: Array = hub.list(ticks).filter(free) if online else []          # (PAID rooms: the PAID CUSTOM tab's)
	var rooms: Array = hub.list(ticks, lf.rooms_size, lf.rooms_open_only).filter(free) if online else []
	var more := maxi(rooms.size() - NetRooms.LIST_MAX, 0)
	var hidden := hub.hidden_for_time(ticks) if online else 0
	rooms = rooms.slice(0, NetRooms.LIST_MAX)
	if page:
		for t: Array in SIZE_TABS:
			var n := int(t[0])
			var tab := page.find_child("RoomsTab_%d" % n, true, false) as Button
			if tab:
				var k := all.filter(func(e: Dictionary) -> bool: return n == 0 or int(e.size) == n).size()
				tab.text = "%s  %d" % [String(t[1]), k] if k > 0 else String(t[1])
		var count := page.find_child("RoomsCount", true, false) as Label
		if count:
			count.text = count_text(all)
	var look := looking(cloud, ticks)
	var sig := signature(rooms, more, cloud.status + ("|look" if look else ""), lf, hidden)
	if sig == lf._net_sig:
		return
	lf._net_sig = sig
	var have := {}                   # host id -> its row
	var was := {}                    # host id -> the row's place before
	for c in list.get_children():
		if c.has_meta("room") and not c.is_queued_for_deletion():
			var rid := String((c.get_meta("room") as Dictionary).id)
			was[rid] = have.size()
			have[rid] = c
		else:
			list.remove_child(c)         # (the empty state, the lines under the rows)
			c.queue_free()
	var at := 0
	var moved := false
	for e: Dictionary in rooms:
		var rid := String(e.id)
		var b := have.get(rid) as Button
		if b == null:
			b = row(lf, e)
			list.add_child(b)
		else:
			have.erase(rid)
			if int(was[rid]) != at:
				moved = true             # (a row above went or came: this one is somewhere else now)
			var had := b.get_meta("room") as Dictionary
			if String(b.get_meta("shown", "")) != shown(e):     # (what the row drew last: a card changed in place too)
				if String(had.code) != String(e.code):
					moved = true         # (this host's next room in the same row: a finger aimed at the one before)
				b.name = "PublicRoom_" + String(e.code)
				b.set_meta("shown", shown(e))
				b.queue_redraw()
			b.set_meta("room", e)
			b.set_meta("full", NetRooms.is_full(e))
			b.set_meta("paid", Server.card_for(String(e.code), String(e.id)))
		list.move_child(b, at)
		at += 1
	for rid: String in have:
		var gone := have[rid] as Control
		list.remove_child(gone)
		gone.queue_free()
	if moved:
		hub.moved_ms = ticks
	if rooms.is_empty():
		list.add_child(empty(lf, online, not all.is_empty(), look))
	if more > 0:
		var l := UI.label("+ %d MORE ROOM%s: PICK A TEAM SIZE OR OPEN ONLY TO NARROW THE LIST" % [more, "" if more == 1 else "S"], 16, UI.TEXT_DIM, "bold")
		l.name = "RoomsMore"
		l.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		list.add_child(l)
	if hidden > 0:
		var l := UI.label("%d ROOM%s NOT SHOWN: %s TIME AND THIS PHONE'S DO NOT AGREE. CHECK THAT THIS PHONE'S DATE AND TIME ARE SET TO AUTOMATIC" % [
			hidden, "" if hidden == 1 else "S", "ITS" if hidden == 1 else "THEIR"], 15, UI.ACCENT, "bold")
		l.name = "RoomsClock"
		l.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		list.add_child(l)


## The head's count: the rooms that can be joined now (OPEN), then the full ones and those playing.
static func count_text(all: Array) -> String:
	if all.is_empty():
		return ""
	var parts := PackedStringArray(["%d OPEN" % all.filter(NetRooms.joinable).size()])
	var full_n := all.filter(NetRooms.is_full).size()
	var play_n := all.filter(func(e: Dictionary) -> bool: return bool(e.get("playing", false)) and not NetRooms.is_full(e)).size()
	if full_n > 0:
		parts.append("%d FULL" % full_n)
	if play_n > 0:
		parts.append("%d PLAYING" % play_n)
	return "  ·  ".join(parts)


## Nothing to list: why, and a big CREATE ROOM (no rooms at all), or what the filter hides. look:
## the list is still being heard (looking): LOOKING FOR ROOMS.
static func empty(lf: LobbyFriends, online: bool, filtered: bool, look := false) -> Control:
	var word := "ROOMS" if lf.rooms_size == 0 else "%s ROOMS" % String(SIZE_WORD.get(lf.rooms_size, ""))
	var text := "CONNECTING..." if not online else ("NO %s%s RIGHT NOW" % ["OPEN " if lf.rooms_open_only or not filtered else "", word])
	if online and look:
		text = "LOOKING FOR ROOMS..."
	var box := UI.empty_state(text)
	box.name = "RoomsEmpty"
	box.custom_minimum_size.y = 300
	if not online or look:
		return box
	var sub := UI.label("SEE ALL ROOMS, OR CREATE YOURS" if filtered else "CREATE ONE: IT IS LISTED HERE FOR EVERY PLAYER ONLINE", 17, UI.TEXT_DIM, "semi")
	sub.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	box.add_child(sub)
	var make := UI.hero_button("CREATE ROOM", 30, Vector2(340, 72))
	make.name = "RoomsEmptyCreate"
	make.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	make.pressed.connect(lf.create_page.bind(false))
	box.add_child(make)
	return box


## `t` cut with "..." to fit `w` pixels.
static func fit(t: String, w: float, size: int, kind: String) -> String:
	if HudDraw.text_width(t, size, kind) <= w:
		return t
	while t.length() > 1 and HudDraw.text_width(t + "...", size, kind) > w:
		t = t.left(t.length() - 1)
	return t.strip_edges() + "..."


## One room's row. What it shows is its "room" (the card as listed), set again by `fill` when the
## card changes: the drawing and the tap read it from there.
static func row(lf: LobbyFriends, e: Dictionary) -> Button:
	var b := Button.new()
	b.name = "PublicRoom_" + String(e.code)
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(0, ROW_H)
	b.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS     # (a paid room's gem)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	var map := UI.texture("mode_lonewolf.jpg")
	var people := UI.icon_texture("v_player")
	b.set_meta("room", e)
	b.set_meta("shown", shown(e))
	b.set_meta("full", NetRooms.is_full(e))
	b.set_meta("paid", Server.card_for(String(e.code), String(e.id)))
	b.draw.connect(func() -> void: draw_row(b, b.get_meta("room") as Dictionary, map, people, b.get_meta("paid", {}) as Dictionary))
	for s in ["button_down", "button_up"]:
		b.connect(s, b.queue_redraw)
	b.gui_input.connect(func(ev: InputEvent) -> void:
		if (ev is InputEventMouseButton and (ev as InputEventMouseButton).pressed) or (ev is InputEventScreenTouch and (ev as InputEventScreenTouch).pressed):
			b.set_meta("tap_x", (ev as InputEventMouseButton).position.x if ev is InputEventMouseButton else (ev as InputEventScreenTouch).position.x))
	b.pressed.connect(func() -> void:
		var x := float(b.get_meta("tap_x", b.size.x))
		b.remove_meta("tap_x")
		if x >= b.size.x - JOIN_W:
			lf.room_tapped(b.get_meta("room") as Dictionary)     # (the join mark: joined at once)
		else:
			rules_sheet(lf, b.get_meta("room") as Dictionary))
	return b


## A row's RULES SHEET over the list (RoomSheet, in the page: the live list goes on under it): the
## room's name, the mode line in yellow caps with the team size at the right, its whole rule table
## (a value off CLASSIC in yellow; a host of a version before the table sends only its summary),
## JOIN at the foot (as the join mark: its password asked first). A tap outside closes it.
static func rules_sheet(lf: LobbyFriends, e: Dictionary) -> void:
	var page := lf.lobby.dialogs.modal if lf.lobby and lf.lobby.dialogs else null
	if page == null or not is_instance_valid(page):
		return
	var old := page.find_child("RoomSheet", false, false)
	if old:
		page.remove_child(old)
		old.queue_free()
	Audio.play("ui_click", -4.0)
	var shade := Button.new()            # (the dim outside the sheet: a tap closes it)
	shade.name = "RoomSheet"
	shade.focus_mode = Control.FOCUS_NONE
	UI.full_rect(shade)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		shade.add_theme_stylebox_override(st, UI.box(Color(0, 0, 0, 0.6), 0, 0, Color.TRANSPARENT, 0.0))
	shade.pressed.connect(func() -> void:
		Audio.play("ui_click", -6.0)
		shade.queue_free())
	page.add_child(shade)
	var size := int(e.get("size", 1))
	var rules: Dictionary = e.get("full_rules", {})
	var p := Panel.new()
	p.name = "RoomSheetPanel"
	p.mouse_filter = Control.MOUSE_FILTER_STOP     # (a tap on the sheet itself does not close it)
	p.add_theme_stylebox_override("panel", UI.chamfer(Color(0.07, 0.06, 0.075, 0.98), 12, 1, Color(1, 1, 1, 0.12), 0.0, ["br"]))
	var w := 600.0
	var h := 200.0 + ceilf(RoomRules.table(rules, size > 1).size() / 2.0) * 26.0 if not rules.is_empty() else 250.0     # (as tall as its table)
	var pc := Server.card_for(String(e.get("code", "")), String(e.get("id", "")))
	if not pc.is_empty():
		h += 40.0                        # (its ENTRY line)
	p.anchor_left = 0.5
	p.anchor_right = 0.5
	p.anchor_top = 0.5
	p.anchor_bottom = 0.5
	p.offset_left = -w * 0.5
	p.offset_right = w * 0.5
	p.offset_top = -h * 0.5
	p.offset_bottom = h * 0.5
	shade.add_child(p)
	p.draw.connect(func() -> void: p.draw_rect(Rect2(0, 0, 64, 3), UI.ACCENT))
	var v := VBoxContainer.new()
	v.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	v.offset_left = 22
	v.offset_right = -22
	v.offset_top = 16
	v.offset_bottom = -16
	v.add_theme_constant_override("separation", 8)
	p.add_child(v)
	var nm := UI.label(String(e.get("name", "CUSTOM ROOM")).to_upper(), 24, UI.TEXT, "heavy")
	nm.name = "RoomSheetName"
	UI.ellipsis(nm)
	v.add_child(nm)
	var mode_row := HBoxContainer.new()
	v.add_child(mode_row)
	var classic := RoomRules.is_classic(rules, size > 1) if not rules.is_empty() else false
	var mode := UI.label("LONE WOLF  ·  %s%s" % [String(SIZE_WORD.get(size, "SOLO")), ("  ·  CLASSIC" if classic else "  ·  CUSTOM") if not rules.is_empty() else ""],
		19, UI.ACCENT, "heavy")
	mode.name = "RoomSheetMode"
	mode.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	mode_row.add_child(mode)
	var vs := UI.label("%d VS %d" % [size, size], 19, UI.TEXT, "heavy")
	vs.name = "RoomSheetSize"
	mode_row.add_child(vs)
	if not pc.is_empty():
		var fee := int(pc.fee)
		var money := HBoxContainer.new()
		money.name = "RoomSheetFee"
		money.add_theme_constant_override("separation", 22)
		v.add_child(money)
		money.add_child(LobbyCoins.coin_line("ENTRY %d COINS" % fee, 18, UI.ACCENT, "RoomSheetEntry"))
		money.add_child(LobbyCoins.gem_line("PRIZE POOL %d DIAMONDS" % ServerApi.pool(fee, size), 18, LobbyCoins.GEM_BLUE, "RoomSheetPool"))
		money.add_child(UI.label("%d / %d PAID" % [int(pc.get("paid", 0)), 2 * size], 18, UI.TEXT, "heavy"))
	if not rules.is_empty():
		var g := RoomPage.rule_grid(rules, size > 1)
		g.name = "RoomSheetRules"
		v.add_child(g)
	else:
		var sum := UI.label(String(e.get("rules", "")), 18, UI.TEXT, "bold")
		sum.name = "RoomSheetSummary"
		v.add_child(sum)
	var gap := Control.new()
	gap.size_flags_vertical = Control.SIZE_EXPAND_FILL
	gap.mouse_filter = Control.MOUSE_FILTER_IGNORE
	v.add_child(gap)
	var join := UI.button("JOIN", 24, "primary", Vector2(0, 64))
	join.name = "RoomSheetJoin"
	join.disabled = not NetRooms.joinable(e)
	if bool(e.get("playing", false)):
		UI.set_caption(join, "PLAYING A MATCH")
	elif NetRooms.is_full(e):
		UI.set_caption(join, "FULL")
	join.pressed.connect(func() -> void:
		shade.queue_free()
		lf.room_tapped(e))
	v.add_child(join)


static func draw_row(b: Button, e: Dictionary, map: Texture2D, people: Texture2D, pc := {}) -> void:
	var full := NetRooms.is_full(e)
	var old := int(e.get("sv", 1)) < NetRooms.SIGNS     # its host cannot prove its answers: not joined from here
	var sz := b.size
	var h := sz.y - 4.0                     # (4 px of air under each row)
	var pic := Rect2(0, 0, PIC_W, h)
	var x0 := pic.end.x
	var cut := 14.0
	# the plate: a ramp from the picture to the right end, slanted bands over its right half
	var pts := PackedVector2Array([Vector2(x0, 0), Vector2(sz.x, 0), Vector2(sz.x, h - cut), Vector2(sz.x - cut, h), Vector2(x0, h)])
	b.draw_polygon(pts, PackedColorArray([PLATE_A, PLATE_B, PLATE_B, PLATE_B, PLATE_A]))
	var w := sz.x - x0
	for band: Array in [[0.5, 0.11, 0.07], [0.68, 0.06, 0.05], [0.8, 0.16, 0.06]]:
		var bx := x0 + w * float(band[0])
		var bw := w * float(band[1])
		var slanted := PackedVector2Array([Vector2(bx + h * 0.6, 0), Vector2(bx + h * 0.6 + bw, 0), Vector2(bx + bw, h), Vector2(bx, h)])
		for poly in Geometry2D.intersect_polygons(slanted, pts):
			b.draw_colored_polygon(poly, Color(1, 1, 1, float(band[2])))
	UI.draw_hazard(b, Rect2(x0, h - 6.0, w - cut - 2.0, 4.0), 5.0, UI.ACCENT, Color(0.06, 0.04, 0.01, 0.9))
	b.draw_rect(Rect2(sz.x - 62.0, 0, 22, 3), UI.ACCENT)
	# the map
	if map:
		var ts := map.get_size()
		var want := pic.size.x / pic.size.y
		var src := Rect2(0, 0, ts.x, ts.y)
		if ts.x / ts.y > want:
			src = Rect2((ts.x - ts.y * want) * 0.5, 0, ts.y * want, ts.y)
		else:
			src = Rect2(0, (ts.y - ts.x / want) * 0.5, ts.x, ts.x / want)
		b.draw_texture_rect_region(map, pic, src)
	else:
		b.draw_rect(pic, Color(0.1, 0.1, 0.12))
	b.draw_rect(Rect2(0, pic.end.y - 22, pic.size.x, 22), Color(0, 0, 0, 0.62))
	if pc.is_empty():
		HudDraw.text(b, MAP_NAME, Vector2(pic.get_center().x, pic.end.y - 11), 14, UI.TEXT, 1, 0, "heavy")
	else:
		# a PAID room: our coin and ENTRY (coins) on a band over the picture's top, our gem and the
		# PRIZE POOL (diamonds) on its foot
		var fee := int(pc.get("fee", 0))
		b.draw_rect(Rect2(0, 0, pic.size.x, 28), Color(0, 0, 0, 0.74))
		b.draw_rect(Rect2(0, 27, pic.size.x, 1), Color(UI.ACCENT, 0.8))
		LobbyCoins.draw_coin(b, Vector2(17, 14), 9.5)
		HudDraw.text(b, "ENTRY %d" % fee, Vector2(33, 14), 17, UI.ACCENT, 0, 0, "heavy")
		var prize := "PRIZE %d" % ServerApi.pool(fee, int(e.get("size", 1)))
		var px := pic.get_center().x - (HudDraw.text_width(prize, 14, "heavy") + 20.0) * 0.5
		LobbyCoins.draw_gem(b, Vector2(px + 7.0, pic.end.y - 11), 7.0)
		HudDraw.text(b, prize, Vector2(px + 20.0, pic.end.y - 11), 14, LobbyCoins.GEM_BLUE, 0, 0, "heavy")
	b.draw_rect(pic, Color(0, 0, 0, 0.55), false, 1.0)
	# the columns: name and ID, mode and rules, team size and players, lock, join
	var c2 := x0 + w * 0.5
	var c3 := x0 + w * 0.715
	var jx := sz.x - 58.0
	var tx := x0 + 14.0
	var name_w := c2 - w * 0.13 - tx
	HudDraw.text(b, fit(String(e.name), name_w, 21, "heavy"), Vector2(tx, 26), 21, UI.TEXT, 0, 0, "heavy")
	var idw := HudDraw.text(b, "ID:%s" % String(e.code), Vector2(tx, 56), 17, UI.TEXT, 0, 0, "bold")
	HudDraw.text(b, fit("HOST %s" % String(e.host), name_w - idw - 16.0, 14, "bold"), Vector2(tx + idw + 16.0, 57), 14, Color(1, 1, 1, 0.7), 0, 0, "bold")
	HudDraw.text(b, "LONE WOLF", Vector2(c2, 26), 18, UI.TEXT, 1, 0, "bold")
	HudDraw.text(b, fit(String(e.rules), w * 0.25, 16, "bold"), Vector2(c2, 56), 16, Color(1, 1, 1, 0.88), 1, 0, "bold")
	HudDraw.text(b, String(SIZE_WORD.get(int(e.size), "")), Vector2(c3, 26), 21, UI.TEXT, 1, 0, "heavy")
	var n_text := "%d / %d" % [int(e.filled), int(e.total)]
	var nw := HudDraw.text_width(n_text, 18, "number")
	HudDraw.icon(b, people, Vector2(c3 - nw * 0.5 - 6.0, 56), Vector2(20, 20), UI.TEXT)
	HudDraw.text(b, n_text, Vector2(c3 + 10.0, 56), 18, UI.BAD.lightened(0.25) if full else UI.TEXT, 1, 0, "number")
	if bool(e.pw):
		draw_lock(b, Vector2(jx - 86.0, h * 0.5 - 2.0), UI.TEXT)
	b.draw_line(Vector2(jx - 44.0, 20), Vector2(jx - 44.0, h - 24), Color(1, 1, 1, 0.3), 1.0)
	var playing := bool(e.get("playing", false))
	if full or old:
		HudDraw.text(b, "FULL" if full else "UPDATE", Vector2(jx, h * 0.5 - 2.0), 17 if full else 13, UI.TEXT, 1, 0, "heavy")
		b.draw_colored_polygon(PackedVector2Array([Vector2(0, 0), Vector2(sz.x, 0), Vector2(sz.x, h - cut), Vector2(sz.x - cut, h), Vector2(0, h)]),
			Color(0.04, 0.03, 0.05, 0.5))
	elif playing:
		# its match runs: PLAYING in gold where the join mark is, the row a little dimmed
		b.draw_colored_polygon(PackedVector2Array([Vector2(0, 0), Vector2(sz.x, 0), Vector2(sz.x, h - cut), Vector2(sz.x - cut, h), Vector2(0, h)]),
			Color(0.04, 0.03, 0.05, 0.38))
		HudDraw.text(b, "PLAYING", Vector2(jx - 4.0, h * 0.5 - 2.0), 15, PLAYING_GOLD, 1, 2, "heavy")
	else:
		# the join mark: a flag with a plus, ours
		var jc := Vector2(jx, h * 0.5 - 3.0)
		LobbyTeam.draw_flag(b, jc + Vector2(-4, 0), 30.0, UI.TEXT)
		b.draw_rect(Rect2(jc.x + 7, jc.y + 7, 14, 4), UI.TEXT)
		b.draw_rect(Rect2(jc.x + 12, jc.y + 2, 4, 14), UI.TEXT)
	if b.is_pressed() and not full and not old and not playing:
		b.draw_colored_polygon(PackedVector2Array([Vector2(0, 0), Vector2(sz.x, 0), Vector2(sz.x, h - cut), Vector2(sz.x - cut, h), Vector2(0, h)]),
			Color(1, 1, 1, 0.12))


## A small padlock (a room with a password), ours.
static func draw_lock(ci: CanvasItem, c: Vector2, col: Color) -> void:
	ci.draw_arc(c + Vector2(0, -4), 7.0, PI, TAU, 12, col, 3.0, true)
	ci.draw_rect(Rect2(c + Vector2(-10, -4), Vector2(20, 15)), col)
	ci.draw_rect(Rect2(c + Vector2(-1.5, 1), Vector2(3, 6)), Color(0.2, 0.13, 0.02))


# ---------------------------------------------------------------- PAID CUSTOM

## PAID CUSTOM (the second tab of the CUSTOM ROOM page, RoomsKind_paid; the first, RoomsKind_free,
## lists the free rooms only): the open paid challenges from the game's server (ServerApi.open_list:
## /v1/t/open, read when the tab opens, on REFRESH and every PAID_POLL_MS while it is shown), each a
## card of its own (PaidRoom_<code>, PAID_ROW_H): a gold frame, our PAID mark (a trophy with a coin,
## PrizeBanner.draw_paid_icon, glinting now and then), the room's name, its host and ID, the mode and
## team size, ENTRY (coins) and the PRIZE POOL (diamonds) in big numbers, the players paid / places, a padlock, its rules in one
## line, the time left before it closes, and JOIN (the fee asked first: LobbyFriends.join_paid). A
## tap on the rest of the card opens its DETAILS (paid_sheet: everything, ALL its rules). The side tabs filter by team size here too; OPEN ONLY hides the full
## ones. Off the server: SERVER NOT REACHABLE (PaidEmpty); paid rooms closed (switched off, a
## maintenance): NOT AVAILABLE RIGHT NOW and why (PaidClosed). CREATE PAID makes a paid room
## (LobbyFriends.create_page: the server's fees, no FREE).
const PAID_HELP := "PAID CUSTOM rooms ask an ENTRY FEE in coins from every player, the host too: the winners share the PRIZE POOL as diamonds, which can be withdrawn. Every fee comes back if the match does not start or no result is agreed. Free rooms are on the CUSTOM ROOM tab."
const PAID_ROW_H := 136.0
const PAID_POLL_MS := 20000
const PAID_JOIN_W := 132.0
const GOLD_DARK := Color(0.16, 0.11, 0.03, 0.97)
const GOLD_MID := Color(0.36, 0.25, 0.05, 0.97)


## A kind tab of the CUSTOM ROOM page: CUSTOM ROOM (free rooms) or PAID CUSTOM (our PAID mark, gold).
static func kind_tab(lf: LobbyFriends, paid: bool) -> Button:
	var on := lf.rooms_paid == paid
	var b := Button.new()
	b.name = "RoomsKind_paid" if paid else "RoomsKind_free"
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(250 if paid else 220, UI.TOUCH_MIN)
	b.set_meta("on", on)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	var word := "PAID CUSTOM" if paid else "CUSTOM ROOM"
	b.draw.connect(func() -> void:
		var s := b.size
		var pts := UI.chamfer_points(Rect2(Vector2.ZERO, s), 10.0, ["br"])
		var bg := (UI.ACCENT if not paid else PrizeBanner.GOLD_HI) if on else (GOLD_DARK if paid else UI.TAB_DARK)
		b.draw_colored_polygon(pts, bg)
		if on:
			b.draw_rect(Rect2(0, s.y - 3, s.x - 10, 3), UI.ACCENT_EDGE)
		else:
			pts.append(pts[0])
			b.draw_polyline(pts, Color(UI.ACCENT, 0.7) if paid else Color(1, 1, 1, 0.2), 1.5)
		var x := 16.0
		if paid:
			PrizeBanner.draw_paid_icon(b, Vector2(32, s.y * 0.5), 34.0, PrizeBanner.glint_at(Time.get_ticks_msec(), PrizeBanner.GLINT_S, 0.4))
			x = 56.0
		HudDraw.text(b, word, Vector2(x, s.y * 0.5), 21, UI.INK if on else (PrizeBanner.GOLD_HI if paid else UI.TEXT), 0, 0, "heavy"))
	if paid:
		PrizeBanner.glint_on(b, 0.4)
	b.pressed.connect(func() -> void:
		if lf.rooms_paid != paid:
			Audio.play("ui_select", -6.0)
			lf.rooms_paid = paid
			lf.open("rooms"))
	return b


## PAID CUSTOM's list (fill's, on its tab): the cards drawn again only when what they show changed.
static func fill_paid(lf: LobbyFriends, list: VBoxContainer, page: Control) -> void:
	if Server.open_ms < 0 or Time.get_ticks_msec() - Server.open_ms > PAID_POLL_MS:
		Server.fetch_open()
	var shut := Server.closed_why("paid")
	var all: Array = [] if shut != "" else Server.open_list     # (closed: no room counts either)
	var rooms := ServerApi.paid_rooms(all, lf.rooms_size)
	if lf.rooms_open_only:
		rooms = rooms.filter(func(c: Dictionary) -> bool: return int(c.get("paid", 0)) < int(c.get("total", 2)))
	if page:
		for t: Array in SIZE_TABS:
			var n := int(t[0])
			var tab := page.find_child("RoomsTab_%d" % n, true, false) as Button
			if tab:
				var k := ServerApi.paid_rooms(all, n).size()
				tab.text = "%s  %d" % [String(t[1]), k] if k > 0 else String(t[1])
		var count := page.find_child("RoomsCount", true, false) as Label
		if count:
			var open_n := all.filter(func(c: Dictionary) -> bool: return int(c.get("paid", 0)) < int(c.get("total", 2))).size()
			count.text = "%d OPEN" % open_n if not all.is_empty() else ""
	var reach := Server.reachable()
	var parts := PackedStringArray(["paid", str(lf.rooms_size), str(lf.rooms_open_only), str(reach), str(Server.open_ms >= 0), shut])
	for c: Dictionary in rooms:
		parts.append("%s:%s:%d:%d:%d:%s" % [String(c.tid), String(c.code), int(c.fee), int(c.paid), int(c.size), String(c.get("rules", "")).md5_text()])
	var sig := "|".join(parts)
	if sig == lf._net_sig:
		for kid in list.get_children():
			if kid is Button:
				(kid as Button).queue_redraw()      # (the time left before each closes)
		return
	lf._net_sig = sig
	for c in list.get_children():
		list.remove_child(c)
		c.queue_free()
	if shut != "":
		list.add_child(paid_closed(lf, shut))
		return
	if rooms.is_empty():
		list.add_child(paid_empty(lf, reach, not all.is_empty()))
		return
	for i in rooms.size():
		list.add_child(paid_row(lf, rooms[i] as Dictionary, i))


## PAID CUSTOM while paid rooms are closed (switched off by the owner, or a maintenance: `why`, the
## server's own words when it sent some): NOT AVAILABLE RIGHT NOW and why, never an error code;
## CREATE PAID ROOM stays and says the same (LobbyFriends.create_page). Free rooms go on.
static func paid_closed(lf: LobbyFriends, why: String) -> Control:
	var box := VBoxContainer.new()
	box.name = "PaidClosed"
	box.alignment = BoxContainer.ALIGNMENT_CENTER
	box.add_theme_constant_override("separation", 14)
	box.custom_minimum_size.y = 300
	var strip := LobbyCoins.closed_strip(why, "PaidClosedNote")
	strip.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	strip.custom_minimum_size.x = 620
	box.add_child(strip)
	var sub := UI.label(("" if why.to_upper().contains("FREE ROOMS") else "FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB. ")
		+ "YOUR COINS AND DIAMONDS ARE SAFE.", 17, UI.TEXT_DIM, "semi")
	sub.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	sub.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	box.add_child(sub)
	var make := UI.hero_button("CREATE PAID ROOM", 28, Vector2(380, 72), "light")
	make.name = "PaidEmptyCreate"
	make.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	make.pressed.connect(lf.create_page.bind(true))
	box.add_child(make)
	return box


## PAID CUSTOM with nothing to list: SERVER NOT REACHABLE, or none (a big CREATE PAID ROOM).
static func paid_empty(lf: LobbyFriends, reach: bool, filtered: bool) -> Control:
	var text := "NO PAID ROOMS RIGHT NOW" if reach or not Server.open_list.is_empty() else ServerApi.NO_ANSWER
	if Server.full:
		text = ServerApi.err_text("server_full")
	var box := UI.empty_state(text)
	box.name = "PaidEmpty"
	box.custom_minimum_size.y = 300
	var sub := UI.label(Server.full_text() if Server.full else "PAID CUSTOM NEEDS THE GAME'S SERVER: FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB" if text == ServerApi.NO_ANSWER
		else ("SEE ALL TEAM SIZES, OR CREATE YOURS" if filtered else "CREATE ONE: EVERY PLAYER ONLINE SEES IT HERE"), 17, UI.TEXT_DIM, "semi")
	sub.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	sub.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	box.add_child(sub)
	if text != ServerApi.NO_ANSWER and not Server.full:
		var make := UI.hero_button("CREATE PAID ROOM", 28, Vector2(380, 72))
		make.name = "PaidEmptyCreate"
		make.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
		make.pressed.connect(lf.create_page.bind(true))
		box.add_child(make)
	return box


## One PAID CUSTOM card (meta "paid": its CARD). A tap anywhere joins (JOIN at its right end says so).
static func paid_row(lf: LobbyFriends, c: Dictionary, i: int) -> Button:
	var b := Button.new()
	b.name = "PaidRoom_" + String(c.code)
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(0, PAID_ROW_H)
	b.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS     # (the prize pool's gem)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.set_meta("paid", c)
	var people := UI.icon_texture("v_player")
	b.draw.connect(func() -> void: draw_paid_row(b, b.get_meta("paid") as Dictionary, people))
	for s in ["button_down", "button_up"]:
		b.connect(s, b.queue_redraw)
	PrizeBanner.glint_on(b, float(i) * 0.9)
	b.gui_input.connect(func(ev: InputEvent) -> void:
		if (ev is InputEventMouseButton and (ev as InputEventMouseButton).pressed) or (ev is InputEventScreenTouch and (ev as InputEventScreenTouch).pressed):
			b.set_meta("tap_x", (ev as InputEventMouseButton).position.x if ev is InputEventMouseButton else (ev as InputEventScreenTouch).position.x))
	b.pressed.connect(func() -> void:
		var x := float(b.get_meta("tap_x", b.size.x))
		b.remove_meta("tap_x")
		if x >= b.size.x - PAID_JOIN_W:
			lf.join_paid(b.get_meta("paid") as Dictionary)       # (JOIN: the fee asked first)
		else:
			paid_sheet(lf, b.get_meta("paid") as Dictionary))    # (the rest: every detail, all its rules)
	return b


## A paid card's rules in one line: the create page's settings read back (RoomRules.summary), else
## the text as it came; "" for none.
static func rules_line(c: Dictionary) -> String:
	var r := ServerApi.card_rules(c)
	if not r.is_empty():
		return "  ·  ".join(RoomRules.summary(r, int(c.get("size", 1)) > 1))
	return ServerApi.clean_reason(c.get("rules", "")).to_upper()


## A PAID CUSTOM card's DETAILS over the list (PaidSheet, a tap outside closes it): every setting of
## the room seen from outside: its name, host, ID, the mode and team size, ENTRY (coins), the PRIZE
## POOL (diamonds), the players
## paid, a password, the time left before it closes, and ALL its rules (the room's rule table when
## they are the create page's settings, else their whole text, wrapped); JOIN at the foot.
static func paid_sheet(lf: LobbyFriends, c: Dictionary) -> void:
	var page := lf.lobby.dialogs.modal if lf.lobby and lf.lobby.dialogs else null
	if page == null or not is_instance_valid(page):
		return
	var old := page.find_child("PaidSheet", false, false)
	if old:
		page.remove_child(old)
		old.queue_free()
	Audio.play("ui_click", -4.0)
	var shade := Button.new()
	shade.name = "PaidSheet"
	shade.focus_mode = Control.FOCUS_NONE
	UI.full_rect(shade)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		shade.add_theme_stylebox_override(st, UI.box(Color(0, 0, 0, 0.6), 0, 0, Color.TRANSPARENT, 0.0))
	shade.pressed.connect(func() -> void:
		Audio.play("ui_click", -6.0)
		shade.queue_free())
	page.add_child(shade)
	var size := int(c.get("size", 1))
	var fee := int(c.get("fee", 0))
	var rules := ServerApi.card_rules(c)
	var p := PanelContainer.new()
	p.name = "PaidSheetPanel"
	p.mouse_filter = Control.MOUSE_FILTER_STOP
	p.add_theme_stylebox_override("panel", UI.chamfer(GOLD_DARK, 12, 2, PrizeBanner.GOLD_HI, 22.0, ["br"]))
	p.anchor_left = 0.5
	p.anchor_right = 0.5
	p.anchor_top = 0.5
	p.anchor_bottom = 0.5
	p.offset_left = -380
	p.offset_right = 380
	p.grow_vertical = Control.GROW_DIRECTION_BOTH
	shade.add_child(p)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 8)
	p.add_child(v)
	var top := HBoxContainer.new()
	top.add_theme_constant_override("separation", 14)
	v.add_child(top)
	var mark := Control.new()
	mark.custom_minimum_size = Vector2(64, 64)
	mark.mouse_filter = Control.MOUSE_FILTER_IGNORE
	mark.draw.connect(func() -> void: PrizeBanner.draw_paid_icon(mark, mark.size * 0.5, 56.0, PrizeBanner.glint_at(Time.get_ticks_msec(), PrizeBanner.GLINT_S)))
	PrizeBanner.glint_on(mark)
	top.add_child(mark)
	var tv := VBoxContainer.new()
	tv.add_theme_constant_override("separation", 0)
	tv.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	top.add_child(tv)
	var nm := UI.label(String(c.get("name", "PAID ROOM")).to_upper(), 26, UI.TEXT, "heavy")
	nm.name = "PaidSheetName"
	UI.ellipsis(nm)
	tv.add_child(nm)
	var host := String(c.get("host_name", ""))
	tv.add_child(UI.label("HOST %s  ·  ID %s%s" % [host if host != "" else "PLAYER", String(c.get("code", "")), "  ·  PASSWORD" if bool(c.get("pw", false)) else ""],
		17, Color(1, 1, 1, 0.8), "bold"))
	var left := ServerApi.left_text(ServerApi.time_left(c, Cloud.unix_ms() + Server.server_offset))
	var tl := UI.label(left, 17, PrizeBanner.GOLD_HI, "heavy")
	tl.name = "PaidSheetLeft"
	top.add_child(tl)
	var nums := HBoxContainer.new()
	nums.add_theme_constant_override("separation", 30)
	v.add_child(nums)
	nums.add_child(LobbyCoins.coin_line("ENTRY %d" % fee, 24, UI.TEXT, "PaidSheetEntry"))
	nums.add_child(LobbyCoins.gem_line("PRIZE %d" % ServerApi.pool(fee, size), 24, LobbyCoins.GEM_BLUE, "PaidSheetPool"))
	var mode := UI.label("LONE WOLF  ·  %s %d VS %d  ·  %d / %d PAID" % [String(SIZE_WORD.get(size, "SOLO")), size, size, int(c.get("paid", 0)), 2 * size],
		20, UI.ACCENT, "heavy")
	mode.name = "PaidSheetMode"
	nums.add_child(mode)
	v.add_child(UI.section("RULES", 18))
	if not rules.is_empty():
		var g := RoomPage.rule_grid(rules, size > 1)
		g.name = "PaidSheetRules"
		v.add_child(g)
	else:
		var raw := String(c.get("rules", "")).strip_edges()
		var t := UI.label(raw if raw != "" else "CLASSIC RULES", 17, UI.TEXT, "bold")
		t.name = "PaidSheetRulesText"
		t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		t.custom_minimum_size = Vector2(700, 0)
		v.add_child(t)
	var fee_t := UI.label(LobbyCoins.fee_text(fee), 15, UI.TEXT_DIM, "semi")
	fee_t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	fee_t.custom_minimum_size = Vector2(700, 0)
	v.add_child(fee_t)
	var full := int(c.get("paid", 0)) >= int(c.get("total", 2))
	var join := UI.button("ROOM FULL" if full else "JOIN FOR %d" % fee, 24, "primary", Vector2(0, 60))
	join.name = "PaidSheetJoin"
	join.disabled = full
	join.pressed.connect(func() -> void:
		shade.queue_free()
		lf.join_paid(c))
	v.add_child(join)


static func draw_paid_row(b: Button, c: Dictionary, people: Texture2D) -> void:
	var sz := b.size
	var h := sz.y - 6.0
	var cut := 16.0
	var full := int(c.get("paid", 0)) >= int(c.get("total", 2))
	var fee := int(c.get("fee", 0))
	var size := int(c.get("size", 1))
	var pts := PackedVector2Array([Vector2(0, 0), Vector2(sz.x, 0), Vector2(sz.x, h - cut), Vector2(sz.x - cut, h), Vector2(0, h)])
	b.draw_polygon(pts, PackedColorArray([GOLD_DARK, GOLD_MID, GOLD_MID, GOLD_MID, GOLD_DARK]))
	# a soft slanted sheen and the gold frame (a thin inner line under it)
	var sheen := PackedVector2Array([Vector2(sz.x * 0.42, 0), Vector2(sz.x * 0.5, 0), Vector2(sz.x * 0.46, h), Vector2(sz.x * 0.38, h)])
	b.draw_colored_polygon(sheen, Color(1, 0.9, 0.5, 0.05))
	var edge := pts.duplicate()
	edge.append(pts[0])
	b.draw_polyline(edge, PrizeBanner.GOLD_HI if not full else Color(PrizeBanner.GOLD_LO, 0.6), 2.5)
	b.draw_rect(Rect2(5, 5, sz.x - 10 - cut, h - 10), Color(PrizeBanner.GOLD_LO, 0.35), false, 1.0)
	# the badge: our PAID mark on a dark tile
	var badge := Rect2(10, 10, h - 20, h - 20)
	b.draw_rect(badge, Color(0, 0, 0, 0.45))
	b.draw_rect(badge, Color(PrizeBanner.GOLD_LO, 0.8), false, 1.5)
	var glint := PrizeBanner.glint_at(Time.get_ticks_msec(), PrizeBanner.GLINT_S, float(b.get_meta("glint_phase", 0.0)))
	PrizeBanner.draw_paid_icon(b, badge.get_center() + Vector2(0, 2), badge.size.y * 0.78, glint)
	# the name, host and ID
	var x0 := badge.end.x + 16.0
	var w := sz.x - x0 - PAID_JOIN_W
	var c1 := x0
	var c2 := x0 + w * 0.42
	var c3 := x0 + w * 0.62
	var c4 := x0 + w * 0.84
	HudDraw.text(b, fit(String(c.get("name", "PAID ROOM")).to_upper(), c2 - c1 - 14.0, 22, "heavy"), Vector2(c1, 26), 22, UI.TEXT, 0, 0, "heavy")
	var host := String(c.get("host_name", ""))
	HudDraw.text(b, fit("HOST %s" % (host if host != "" else "PLAYER"), c2 - c1 - 14.0, 16, "bold"), Vector2(c1, 54), 16, Color(1, 1, 1, 0.8), 0, 0, "bold")
	HudDraw.text(b, "ID:%s  ·  LONE WOLF %s %d VS %d" % [String(c.get("code", "")), String(SIZE_WORD.get(size, "SOLO")), size, size], Vector2(c1, 80), 15,
		Color(1, 1, 1, 0.7), 0, 0, "bold")
	# the rules in one line (all of them on a tap: paid_sheet) and the time left before it closes
	var left := ServerApi.left_text(ServerApi.time_left(c, Cloud.unix_ms() + Server.server_offset))
	var lw := HudDraw.text_width(left, 15, "heavy") if left != "" else 0.0
	var rl := rules_line(c)
	HudDraw.text(b, fit("RULES: %s" % (rl if rl != "" else "CLASSIC"), sz.x - PAID_JOIN_W - c1 - lw - 30.0, 15, "bold"), Vector2(c1, 108), 15,
		UI.ACCENT, 0, 0, "bold")
	if left != "":
		HudDraw.text(b, left, Vector2(sz.x - PAID_JOIN_W - 8.0, 108), 15, PrizeBanner.GOLD_HI, 2, 0, "heavy")
	# ENTRY and POOL: big numbers
	HudDraw.text(b, "ENTRY", Vector2(c2, 24), 15, Color(1, 1, 1, 0.7), 0, 0, "heavy")
	LobbyCoins.draw_coin(b, Vector2(c2 + 13, 60), 13.0)
	HudDraw.text(b, str(fee), Vector2(c2 + 34, 60), 36, UI.TEXT, 0, 0, "number")
	HudDraw.text(b, "PRIZE POOL", Vector2(c3, 24), 15, LobbyCoins.GEM_BLUE, 0, 0, "heavy")
	LobbyCoins.draw_gem(b, Vector2(c3 + 13, 60), 12.5)
	HudDraw.text(b, str(ServerApi.pool(fee, size)), Vector2(c3 + 34, 60), 36, LobbyCoins.GEM_BLUE, 0, 0, "number")
	# the players: paid / places
	HudDraw.text(b, "PLAYERS", Vector2(c4, 24), 15, Color(1, 1, 1, 0.7), 1, 0, "heavy")
	var n_text := "%d / %d" % [int(c.get("paid", 0)), int(c.get("total", 2))]
	var nw := HudDraw.text_width(n_text, 24, "number")
	HudDraw.icon(b, people, Vector2(c4 - nw * 0.5 - 8.0, 60), Vector2(22, 22), UI.TEXT)
	HudDraw.text(b, n_text, Vector2(c4 + 10.0, 60), 24, UI.BAD.lightened(0.25) if full else UI.TEXT, 1, 0, "number")
	if bool(c.get("pw", false)):
		draw_lock(b, Vector2(c4 + 52, 26), Color(1, 1, 1, 0.75))
	# JOIN
	var jr := Rect2(sz.x - PAID_JOIN_W + 6.0, 22, PAID_JOIN_W - 22.0, h - 44)
	var jp := PackedVector2Array([jr.position, Vector2(jr.end.x, jr.position.y), Vector2(jr.end.x, jr.end.y - 10), Vector2(jr.end.x - 10, jr.end.y), Vector2(jr.position.x, jr.end.y)])
	if full:
		b.draw_colored_polygon(jp, Color(0.25, 0.22, 0.2, 0.9))
		HudDraw.text(b, "FULL", jr.get_center(), 22, UI.TEXT_DIM, 1, 0, "heavy")
	else:
		b.draw_colored_polygon(jp, UI.ACCENT.darkened(0.15) if b.is_pressed() else UI.ACCENT)
		b.draw_rect(Rect2(jr.position.x, jr.end.y - 3, jr.size.x - 10, 3), UI.ACCENT_EDGE)
		HudDraw.text(b, "JOIN", jr.get_center(), 26, UI.INK, 1, 0, "heavy")
	if b.is_pressed() and not full:
		b.draw_colored_polygon(pts, Color(1, 1, 1, 0.08))
