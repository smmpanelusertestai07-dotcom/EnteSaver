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
## with a plus). A full room is dimmed, reads FULL and sorts last. A tap joins (the password asked
## first when it has one).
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
	var title := UI.section("PUBLIC ROOMS", 21)
	title.add_child(UI.help_button(help_text))
	title.mouse_filter = Control.MOUSE_FILTER_PASS
	head.add_child(title)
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
		Game.cloud_service().refresh_rooms()
		lf.note("LIST REFRESHED"))
	bar.add_child(again)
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
	var quick := UI.button("QUICK JOIN", 19, "light", Vector2(200, UI.TOUCH_MIN))
	quick.name = "RoomsQuick"
	quick.pressed.connect(lf.quick_join)
	bar.add_child(quick)
	var make := UI.button("CREATE", 22, "primary", Vector2(210, UI.TOUCH_MIN))
	make.name = "RoomsCreate"
	make.pressed.connect(lf.open.bind("room"))
	bar.add_child(make)
	v.add_child(bar)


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
	b.draw.connect(func() -> void:
		var c := b.size * 0.5
		var ink := UI.ACCENT if b.is_pressed() else UI.TEXT
		if kind == "refresh":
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
		parts.append(NetRooms.shown(e))
	return "|".join(parts)


## The list page's rows, the tabs' numbers and the count, from the live list. A row is made once per
## room (its host) and kept while the room is listed: it is drawn again when what it shows changed,
## taken out when the room went, and never made again for another room's sake.
static func fill(lf: LobbyFriends, cloud: Cloud, list: VBoxContainer, page: Control) -> void:
	var hub := NetRooms.hub()
	var online := cloud.status == "online"
	var ticks := Time.get_ticks_msec()
	var all: Array = hub.list(ticks) if online else []
	var rooms: Array = hub.list(ticks, lf.rooms_size, lf.rooms_open_only) if online else []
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
			var open_n := all.filter(func(e: Dictionary) -> bool: return not NetRooms.is_full(e)).size()
			count.text = "" if all.is_empty() else "%d OPEN" % open_n if open_n == all.size() else "%d OPEN  ·  %d FULL" % [open_n, all.size() - open_n]
	var sig := signature(rooms, more, cloud.status, lf, hidden)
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
			if NetRooms.shown(had) != NetRooms.shown(e):
				if String(had.code) != String(e.code):
					moved = true         # (this host's next room in the same row: a finger aimed at the one before)
				b.name = "PublicRoom_" + String(e.code)
				b.queue_redraw()
			b.set_meta("room", e)
			b.set_meta("full", NetRooms.is_full(e))
		list.move_child(b, at)
		at += 1
	for rid: String in have:
		var gone := have[rid] as Control
		list.remove_child(gone)
		gone.queue_free()
	if moved:
		hub.moved_ms = ticks
	if rooms.is_empty():
		list.add_child(empty(lf, online, not all.is_empty()))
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


## Nothing to list: why, and a big CREATE ROOM (no rooms at all), or what the filter hides.
static func empty(lf: LobbyFriends, online: bool, filtered: bool) -> Control:
	var word := "ROOMS" if lf.rooms_size == 0 else "%s ROOMS" % String(SIZE_WORD.get(lf.rooms_size, ""))
	var text := "CONNECTING..." if not online else ("NO %s%s RIGHT NOW" % ["OPEN " if lf.rooms_open_only or not filtered else "", word])
	var box := UI.empty_state(text)
	box.name = "RoomsEmpty"
	box.custom_minimum_size.y = 300
	if not online:
		return box
	var sub := UI.label("SEE ALL ROOMS, OR CREATE YOURS" if filtered else "CREATE ONE: IT IS LISTED HERE FOR EVERY PLAYER ONLINE", 17, UI.TEXT_DIM, "semi")
	sub.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	box.add_child(sub)
	var make := UI.hero_button("CREATE ROOM", 30, Vector2(340, 72))
	make.name = "RoomsEmptyCreate"
	make.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	make.pressed.connect(lf.open.bind("room"))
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
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	var map := UI.texture("mode_lonewolf.jpg")
	var people := UI.icon_texture("v_player")
	b.set_meta("room", e)
	b.set_meta("full", NetRooms.is_full(e))
	b.draw.connect(func() -> void: draw_row(b, b.get_meta("room") as Dictionary, map, people))
	for s in ["button_down", "button_up"]:
		b.connect(s, b.queue_redraw)
	b.pressed.connect(func() -> void: lf.room_tapped(b.get_meta("room") as Dictionary))
	return b


static func draw_row(b: Button, e: Dictionary, map: Texture2D, people: Texture2D) -> void:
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
	HudDraw.text(b, MAP_NAME, Vector2(pic.get_center().x, pic.end.y - 11), 14, UI.TEXT, 1, 0, "heavy")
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
	if full or old:
		HudDraw.text(b, "FULL" if full else "UPDATE", Vector2(jx, h * 0.5 - 2.0), 17 if full else 13, UI.TEXT, 1, 0, "heavy")
		b.draw_colored_polygon(PackedVector2Array([Vector2(0, 0), Vector2(sz.x, 0), Vector2(sz.x, h - cut), Vector2(sz.x - cut, h), Vector2(0, h)]),
			Color(0.04, 0.03, 0.05, 0.5))
	else:
		# the join mark: a flag with a plus, ours
		var jc := Vector2(jx, h * 0.5 - 3.0)
		LobbyTeam.draw_flag(b, jc + Vector2(-4, 0), 30.0, UI.TEXT)
		b.draw_rect(Rect2(jc.x + 7, jc.y + 7, 14, 4), UI.TEXT)
		b.draw_rect(Rect2(jc.x + 12, jc.y + 2, 4, 14), UI.TEXT)
	if b.is_pressed() and not full and not old:
		b.draw_colored_polygon(PackedVector2Array([Vector2(0, 0), Vector2(sz.x, 0), Vector2(sz.x, h - cut), Vector2(sz.x - cut, h), Vector2(0, h)]),
			Color(1, 1, 1, 0.12))


## A small padlock (a room with a password), ours.
static func draw_lock(ci: CanvasItem, c: Vector2, col: Color) -> void:
	ci.draw_arc(c + Vector2(0, -4), 7.0, PI, TAU, 12, col, 3.0, true)
	ci.draw_rect(Rect2(c + Vector2(-10, -4), Vector2(20, 15)), col)
	ci.draw_rect(Rect2(c + Vector2(-1.5, 1), Vector2(3, 6)), Color(0.2, 0.13, 0.02))
