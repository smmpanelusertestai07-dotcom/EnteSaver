class_name RoomCreate
extends RefCounted
## The CUSTOM ROOM create page (CUSTOM ROOM > CREATE, LobbyFriends "room" with no room open), laid
## out as the reference's: the page's side tabs ROOM and GAME (build_tabs), the options in rows
## (build), CREATE ROOM under them in the page's bottom bar (build_foot).
## ROOM: ROOM TYPE PUBLIC (listed for every player online, the default) / PRIVATE with the plain
## line that says what that shows, room name, password, ENTRY FEE (only for a PAID CUSTOM room,
## CREATE on that tab: 5 .. 50 coins, no FREE, always PUBLIC; the line under it says the pool and what
## happens to the fees; a free room has no fee row), the mode (LONE WOLF), the map, TEAM MODE SOLO (1 VS 1) / DUO (2 VS 2) / SQUAD (4 VS 4)
## and the players it holds. GAME: presets CLASSIC
## (today's rules) / CUSTOM and every rule RoomRules plays: ROUNDS, HP, MOVEMENT SPEED, JUMP HEIGHT
## as dark dropdown fields (a tap steps to the next choice), the GUN rule, and YES / NO rows with
## small notched radio tags and a "?" help.
## The draft lives in LobbyFriends (`room_draft`), so a tap that redraws the page keeps it.
## Node names: RoomPage_<room|game>, RoomPublic_<yes|no>, RoomTypeLine, RoomName, RoomPin,
## RoomFee_<5|10|20|30|40|50>, RoomFeeLine, RoomGameMode, RoomMap, RoomMode_<1|2|4>, RoomPlayers, RoomPreset_<classic|custom>,
## Rule_<rounds|hp|speed|jump|gun_id> (fields), Rule_gun_<pick|fixed|random>, Rule_<key>_<yes|no>
## (ammo, throw, walls, frags, zone, aim), RoomHelp_<key>, RoomCreate.

const LABEL_W := 170.0
const FIELD_W := 190.0
const WIDE_W := 520.0              # the ROOM page's fields (name, password, mode, players)
const ROW_H := 48.0
const PUBLIC_LINE := "LISTED FOR EVERY PLAYER ONLINE: THEY SEE THE ROOM'S NAME AND YOUR NAME"
const PRIVATE_LINE := "NOT LISTED: ONLY PLAYERS WHO HAVE ITS ID AND PASSWORD JOIN"
const FREE_LINE := "FREE ROOM: NO COINS"
## When the host's own fee is taken (the server takes it at START, not at CREATE).
const HOST_FEE_LINE := "Entry fee is taken from you only when the match starts. Cancel any time before that for free."
const YES_NO := [["ammo", "UNLIMITED AMMO", "Reserve ammo never runs out."],
	["throw", "WALLS AND FRAGS", "NO: nobody has shield walls or frags in this room."],
	["walls", "UNLIMITED WALLS", "Shield walls come back as they are used (up to 30 a round)."],
	["frags", "UNLIMITED FRAGS", "Frags come back as they are thrown (up to 30 a round)."],
	["zone", "SAFE ZONE", "NO: the safe zone never closes; a round that runs out of time goes to the higher health."],
	["aim", "AIM ASSIST", "NO: manual aim for everyone, whatever their own setting says."]]


## The page's side tabs: ROOM and GAME (RoomPage_<room|game>).
static func build_tabs(lf: LobbyFriends, tabs: VBoxContainer) -> void:
	var d: Dictionary = lf.room_draft
	for t: Array in [["room", "ROOM"], ["game", "GAME"]]:
		var key := String(t[0])
		var b := UI.side_tab(String(t[1]), String(d.page) == key, 19, Vector2(0, 64))
		b.name = "RoomPage_" + key
		b.pressed.connect(func() -> void:
			if String(d.page) != key:
				d.page = key
				lf.redraw_room())
		tabs.add_child(b)


## The options of the open tab: `lf` holds the draft (room_draft: {page, name, pin, pin_auto, size,
## rules, public, fee}) and redraws on a change.
static func build(lf: LobbyFriends) -> Control:
	var d: Dictionary = lf.room_draft
	var body := VBoxContainer.new()
	body.name = "RoomCreatePage"
	body.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	body.add_theme_constant_override("separation", 8)
	if String(d.page) == "game":
		_game(lf, body, d)
	else:
		_room(lf, body, d)
	return body


## The page's bottom bar: CREATE ROOM (RoomCreate), yellow, centred; CREATE PAID ROOM for a paid one
## (create_caption: nothing is paid on it, the host's fee is taken at START).
static func build_foot(lf: LobbyFriends, v: VBoxContainer) -> void:
	var bar := HBoxContainer.new()
	bar.name = "RoomCreateBar"
	bar.alignment = BoxContainer.ALIGNMENT_CENTER
	var make := UI.button(create_caption(int(lf.room_draft.get("fee", 0)) if bool(lf.room_draft.get("paid", false)) else 0), 22, "primary", Vector2(300, 60))
	make.name = "RoomCreate"
	make.pressed.connect(lf.create_room)
	bar.add_child(make)
	v.add_child(bar)


## CREATE ROOM's caption: with an ENTRY FEE, what the host pays on it.
static func create_caption(fee: int) -> String:
	return "CREATE ROOM" if fee <= 0 else "CREATE PAID ROOM"


## The line under ENTRY FEE: FREE_LINE, or the fee everybody pays, the pool of a full room
## (ServerApi.pool) and when the host's own fee is taken (HOST_FEE_LINE).
static func fee_line(fee: int, size: int) -> String:
	if fee <= 0:
		return FREE_LINE
	return "EVERY PLAYER PAYS %d COINS: THE WINNERS SHARE UP TO %d DIAMONDS. ALWAYS PUBLIC. %s" % [
		fee, ServerApi.pool(fee, size), HOST_FEE_LINE.to_upper()]


static func _room(lf: LobbyFriends, body: VBoxContainer, d: Dictionary) -> void:
	# ROOM TYPE (PUBLIC by default): listed for every player online, or joined by its ID only
	var public := bool(d.get("public", true))
	var fee := int(d.get("fee", 0)) if bool(d.get("paid", false)) else 0
	var pub := HBoxContainer.new()
	pub.add_theme_constant_override("separation", 26)
	for o: Array in [[true, "PUBLIC"], [false, "PRIVATE"]]:
		var on := bool(o[0])
		var r := radio(String(o[1]), public == on)
		r.name = "RoomPublic_%s" % ("yes" if on else "no")
		r.pressed.connect(func() -> void:
			if not on and bool(d.get("paid", false)):
				lf.room_help("ROOM TYPE", "A PAID ROOM IS ALWAYS PUBLIC: FREE ROOMS ARE ON THE CUSTOM ROOM TAB")
				return
			d.public = on
			if on and bool(d.get("pin_auto", false)):
				d.pin = ""                       # a public room has no password unless the player types one
				d.pin_auto = false
			lf.redraw_room())
		pub.add_child(r)
	body.add_child(_row("ROOM TYPE", pub, help(lf, "public", "ROOM TYPE",
		"PUBLIC: every player online sees the room's name, your name and its ID in CUSTOM ROOM while it is open (a password stays yours; with one, they need it to join). PRIVATE: it is not listed; only players you give the ID and password join.")))
	var line := UI.label(PUBLIC_LINE if public else PRIVATE_LINE, 14, UI.ACCENT if public else UI.TEXT_DIM, "semi")
	line.name = "RoomTypeLine"
	line.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	var line_row := HBoxContainer.new()
	line_row.add_theme_constant_override("separation", 12)
	line_row.add_child(UI.spacer(0.0))
	(line_row.get_child(0) as Control).custom_minimum_size = Vector2(LABEL_W, 0)
	line.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	line_row.add_child(line)
	body.add_child(line_row)
	var nm := LineEdit.new()
	nm.name = "RoomName"
	nm.max_length = RoomRules.NAME_MAX
	nm.placeholder_text = "%s'S ROOM" % String(Game.profile.name)
	nm.text = String(d.name)
	_style_edit(nm)
	nm.text_changed.connect(func(s: String) -> void: d.name = s)
	body.add_child(_row("ROOM NAME", nm))
	var pin := LineEdit.new()
	pin.name = "RoomPin"
	pin.max_length = 6
	pin.placeholder_text = "OPTIONAL" if public else "4-6 DIGITS"
	pin.virtual_keyboard_type = LineEdit.KEYBOARD_TYPE_NUMBER
	pin.text = String(d.pin)
	_style_edit(pin)
	pin.text_changed.connect(func(s: String) -> void:
		var only := ""
		for ch in s:
			if ch >= "0" and ch <= "9":
				only += ch
		if only != s:
			pin.text = only
			pin.caret_column = only.length()
		d.pin = only
		d.pin_auto = false)                 # (a password the player typed is kept)
	body.add_child(_row("PASSWORD", pin))
	# ENTRY FEE (a PAID CUSTOM room only: CREATE on the PAID CUSTOM tab): coins every player pays,
	# the server's fees (Server.fees(): 5 .. 50 by default), no FREE; the room is always PUBLIC. A
	# free room (the CUSTOM ROOM tab) has no fee row.
	if bool(d.get("paid", false)):
		var fees := HBoxContainer.new()
		fees.add_theme_constant_override("separation", 14)
		for n: int in Server.create_fees(true):
			var r := radio(str(n), fee == n)
			r.name = "RoomFee_%d" % n
			r.pressed.connect(func() -> void:
				d.fee = n
				d.public = true
				if bool(d.get("pin_auto", false)):
					d.pin = ""
					d.pin_auto = false
				lf.redraw_room())
			fees.add_child(r)
		var mark := Control.new()
		mark.name = "RoomFeeMark"
		mark.custom_minimum_size = Vector2(40, UI.TOUCH_MIN)
		mark.mouse_filter = Control.MOUSE_FILTER_IGNORE
		mark.draw.connect(func() -> void: PrizeBanner.draw_paid_icon(mark, mark.size * 0.5, 32.0))
		fees.add_child(mark)
		body.add_child(_row("ENTRY FEE", fees, help(lf, "fee", "ENTRY FEE",
			"Coins every player pays to play, you too: the winners share the pool as diamonds, which can be withdrawn; every fee comes back if the match does not start or no result is agreed. Add coins on the COINS page.")))
		var fl := UI.label(fee_line(fee, int(d.size)), 14, UI.ACCENT, "semi")
		fl.name = "RoomFeeLine"
		fl.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		fl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		var fl_row := HBoxContainer.new()
		fl_row.add_theme_constant_override("separation", 12)
		var fl_gap := UI.spacer(0.0)
		fl_gap.custom_minimum_size = Vector2(LABEL_W, 0)
		fl_row.add_child(fl_gap)
		fl_row.add_child(fl)
		body.add_child(fl_row)
	var mode := field("LONE WOLF", false)
	mode.name = "RoomGameMode"
	mode.custom_minimum_size.x = WIDE_W
	body.add_child(_row("GAME MODE", mode, help(lf, "mode", "GAME MODE", "Custom rooms play LONE WOLF on CARGO CAGE: rounds of one life each, the gun picked as the room's rules say.")))
	body.add_child(_row("MAP", _map_tile()))
	var radios := HBoxContainer.new()
	radios.add_theme_constant_override("separation", 26)
	for m: Array in [[1, "SOLO (1 VS 1)"], [2, "DUO (2 VS 2)"], [4, "SQUAD (4 VS 4)"]]:
		var n := int(m[0])
		var r := radio(String(m[1]), int(d.size) == n)
		r.name = "RoomMode_%d" % n
		r.pressed.connect(func() -> void:
			var r0: Dictionary = d.rules
			if RoomRules.is_classic(r0, int(d.size) > 1):
				d.rules = RoomRules.classic(n, String(r0.get("name", "")))     # (CLASSIC follows the mode's rounds)
			d.size = n
			lf.redraw_room())
		radios.add_child(r)
	body.add_child(_row("TEAM MODE", radios))
	var players := field("%d" % (2 * int(d.size)), false)
	players.name = "RoomPlayers"
	players.custom_minimum_size.x = WIDE_W
	body.add_child(_row("PLAYERS", players))


static func _game(lf: LobbyFriends, body: VBoxContainer, d: Dictionary) -> void:
	var team := int(d.size) > 1
	var r: Dictionary = d.rules
	var classic := RoomRules.is_classic(r, team)
	var presets := HBoxContainer.new()
	presets.add_theme_constant_override("separation", 12)
	for p: Array in [["classic", "CLASSIC"], ["custom", "CUSTOM"]]:
		var key := String(p[0])
		var on := classic == (key == "classic")
		var b := UI.button(String(p[1]), 17, "light" if on else "dark", Vector2(200, 48))
		b.name = "RoomPreset_" + key
		b.pressed.connect(func() -> void:
			if key == "classic":
				d.rules = RoomRules.classic(int(d.size), String(r.get("name", "")))
			d.page = "game"
			lf.redraw_room())
		presets.add_child(b)
	body.add_child(presets)
	var desc := UI.label("Today's rules: the gun pick, 200 HP, the closing zone." if classic
		else "Your own rules: every player in the room plays by them.", 15, UI.TEXT, "semi")
	body.add_child(desc)
	var grid := GridContainer.new()
	grid.columns = 4
	grid.add_theme_constant_override("h_separation", 12)
	grid.add_theme_constant_override("v_separation", 8)
	var steps := [["rounds", "ROUNDS", RoomRules.ROUNDS, "FIRST TO %d"], ["hp", "HP", RoomRules.HP, "%d"],
		["speed", "MOVEMENT SPEED", RoomRules.SPEED, "%d%%"], ["jump", "JUMP HEIGHT", RoomRules.JUMP, "%d%%"]]
	for s: Array in steps:
		var key := String(s[0])
		var choices: Array = s[2]
		var f := field(String(s[3]) % int(r[key]), true)
		f.name = "Rule_" + key
		f.pressed.connect(func() -> void:
			var i := choices.find(int(r[key]))
			r[key] = choices[(i + 1) % choices.size()]
			lf.redraw_room())
		grid.add_child(_cell_label(String(s[1])))
		grid.add_child(f)
	body.add_child(grid)
	var guns := HBoxContainer.new()
	guns.add_theme_constant_override("separation", 16)
	for g: Array in [["pick", "PICK"], ["fixed", "ONE GUN"], ["random", "RANDOM"]]:
		var key := String(g[0])
		var b := radio(String(g[1]), String(r.gun) == key)
		b.name = "Rule_gun_" + key
		b.pressed.connect(func() -> void:
			r.gun = key
			lf.redraw_room())
		guns.add_child(b)
	if String(r.gun) == "fixed":
		var gf := field(String(Weapons.DEFS[String(r.gun_id)].name), true)
		gf.name = "Rule_gun_id"
		gf.custom_minimum_size.x = 170
		gf.pressed.connect(func() -> void:
			var list: Array = Weapons.PICKABLE
			r.gun_id = list[(list.find(String(r.gun_id)) + 1) % list.size()]
			lf.redraw_room())
		guns.add_child(gf)
	body.add_child(_row("GUN", guns, help(lf, "gun", "GUN", "PICK: the pick panel as in every match (each side picks for two rounds). ONE GUN: everyone holds the chosen gun all match. RANDOM: a gun drawn for every two rounds, the same for everyone.")))
	var yn := GridContainer.new()
	yn.columns = 2
	yn.add_theme_constant_override("h_separation", 24)
	yn.add_theme_constant_override("v_separation", 6)
	for y: Array in YES_NO:
		yn.add_child(_yes_no(lf, r, String(y[0]), String(y[1]), String(y[2])))
	body.add_child(yn)


## One "LABEL ? (YES) (NO)" option.
static func _yes_no(lf: LobbyFriends, r: Dictionary, key: String, text: String, tip: String) -> HBoxContainer:
	var row := HBoxContainer.new()
	row.name = "Rule_" + key
	row.add_theme_constant_override("separation", 10)
	var l := _cell_label(text)
	row.add_child(l)
	row.add_child(help(lf, key, text, tip))
	for v: Array in [[true, "YES"], [false, "NO"]]:
		var want := bool(v[0])
		var b := radio(String(v[1]), bool(r[key]) == want)
		b.name = "Rule_%s_%s" % [key, "yes" if want else "no"]
		b.custom_minimum_size.x = 76
		b.pressed.connect(func() -> void:
			r[key] = want
			lf.redraw_room())
		row.add_child(b)
	return row


static func _cell_label(text: String) -> Label:
	var l := UI.label(text, 16, UI.TEXT, "bold")
	l.custom_minimum_size = Vector2(LABEL_W, ROW_H)
	l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	return l


static func _row(text: String, c: Control, extra: Control = null) -> HBoxContainer:
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 12)
	row.add_child(_cell_label(text))
	row.add_child(c)
	if extra != null:
		row.add_child(extra)
	return row


static func _style_edit(le: LineEdit) -> void:
	le.custom_minimum_size = Vector2(WIDE_W, 46)
	le.add_theme_font_override("font", UI.font("bold"))
	le.add_theme_font_size_override("font_size", 18)
	var st := UI.box(Color(0, 0, 0, 0.5), 0, 0, Color.TRANSPARENT, 12.0)
	le.add_theme_stylebox_override("normal", st)
	var fs := st.duplicate() as StyleBoxFlat
	fs.border_width_bottom = 2
	fs.border_color = UI.ACCENT
	le.add_theme_stylebox_override("focus", fs)


## A radio choice in the reference's style: a small notched tag (yellow filled when chosen, a grey
## outline otherwise) left of its word.
static func radio(text: String, on: bool) -> Button:
	var b := Button.new()
	b.text = text
	b.focus_mode = Control.FOCUS_NONE
	b.alignment = HORIZONTAL_ALIGNMENT_LEFT
	b.custom_minimum_size = Vector2(0, UI.TOUCH_MIN)         # (a full touch target; the tag drawn is small)
	b.add_theme_font_override("font", UI.font("bold"))
	b.add_theme_font_size_override("font_size", 16)
	for c: String in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color"]:
		b.add_theme_color_override(c, UI.TEXT if on else UI.TEXT_DIM)
	var st := StyleBoxEmpty.new()
	st.content_margin_left = 26
	st.content_margin_right = 4
	for s: String in ["normal", "hover", "pressed", "hover_pressed", "focus", "disabled"]:
		b.add_theme_stylebox_override(s, st)
	b.set_meta("on", on)
	b.draw.connect(func() -> void:
		var cy := b.size.y * 0.5
		var pts := PackedVector2Array([Vector2(2, cy - 6), Vector2(12, cy - 6), Vector2(17, cy), Vector2(12, cy + 6), Vector2(2, cy + 6)])
		if on:
			b.draw_colored_polygon(pts, UI.ACCENT)
		else:
			pts.append(pts[0])
			b.draw_polyline(pts, Color(0.7, 0.7, 0.72), 1.5))
	b.pressed.connect(func() -> void: Audio.play("ui_click", -4.0))
	return b


## A dark dropdown field with a light square and a dark caret at its right end (`live` false: a
## value that cannot change, the square greyed).
static func field(text: String, live: bool) -> Button:
	var b := Button.new()
	b.text = text
	b.focus_mode = Control.FOCUS_NONE
	b.alignment = HORIZONTAL_ALIGNMENT_LEFT
	b.custom_minimum_size = Vector2(FIELD_W, 44)
	b.disabled = not live
	b.add_theme_font_override("font", UI.font("bold"))
	b.add_theme_font_size_override("font_size", 17)
	for c: String in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_disabled_color"]:
		b.add_theme_color_override(c, UI.TEXT)
	var st := UI.box(Color(0, 0, 0, 0.5), 0, 0, Color.TRANSPARENT, 12.0)
	st.content_margin_right = 52
	var hv := st.duplicate() as StyleBoxFlat
	hv.bg_color = Color(0.1, 0.1, 0.1, 0.6)
	for s: String in ["normal", "pressed", "focus", "disabled"]:
		b.add_theme_stylebox_override(s, st)
	b.add_theme_stylebox_override("hover", hv)
	b.add_theme_stylebox_override("hover_pressed", hv)
	b.draw.connect(func() -> void:
		var sq := Rect2(b.size.x - 44, 0, 44, b.size.y)
		b.draw_rect(sq, Color(0.86, 0.86, 0.86) if live else Color(0.45, 0.45, 0.47))
		var c := sq.get_center()
		b.draw_colored_polygon(PackedVector2Array([c + Vector2(-8, -4), c + Vector2(8, -4), c + Vector2(0, 5)]), UI.INK))
	if live:
		b.pressed.connect(func() -> void: Audio.play("ui_click", -4.0))
	return b


## The small grey "?" square (30 px drawn in a 56 px touch area, as UI.help_button): its option's
## help in a notice.
static func help(lf: LobbyFriends, key: String, title: String, text: String) -> Button:
	var b := Button.new()
	b.name = "RoomHelp_" + key
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(UI.TOUCH_MIN, UI.TOUCH_MIN)
	b.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	for s: String in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(s, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var r := Rect2((b.size - Vector2(30, 30)) * 0.5, Vector2(30, 30))
		b.draw_rect(r, Color(0.78, 0.78, 0.8) if b.is_pressed() else Color(0.62, 0.62, 0.64))
		HudDraw.text(b, "?", r.get_center(), 16, UI.INK, 1, 0, "heavy"))
	b.button_down.connect(b.queue_redraw)
	b.button_up.connect(b.queue_redraw)
	b.pressed.connect(func() -> void: lf.room_help(title, text))
	return b


## The map: one picture tile (CARGO CAGE, the only map: selected, yellow frame), node RoomMap.
static func _map_tile() -> Control:
	var t := Control.new()
	t.name = "RoomMap"
	t.custom_minimum_size = Vector2(190, 96)
	t.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var pic := UI.texture("mode_lonewolf.jpg")
	t.draw.connect(func() -> void:
		var r := Rect2(Vector2.ZERO, t.size)
		if pic:
			t.draw_texture_rect(pic, r, false)
		t.draw_rect(Rect2(0, r.end.y - 24, r.size.x, 24), Color(0, 0, 0, 0.62))
		HudDraw.text(t, "CARGO CAGE", Vector2(r.get_center().x, r.end.y - 12), 15, UI.TEXT, 1, 0, "heavy")
		t.draw_rect(r.grow(-1.5), UI.ACCENT, false, 3.0)
		UI.draw_tick_corner(t, r.size, 26.0))
	return t
