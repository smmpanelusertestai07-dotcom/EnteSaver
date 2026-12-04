class_name SlotPanel
extends HBoxContainer
## Two team columns, BLUE and ORANGE, of slot boxes: the one control the GROUP's TEAMS popup and the
## CUSTOM ROOM share (design/GROUPS.txt). show_slots(per_team, entries) draws per_team places a team
## (SOLO 1, DUO 2, SQUAD 4) and the players in theirs: entries [{"id", "name", "team" 0 | 1, "slot",
## "host", "me"}]. An empty place stays empty (no bots). The host / leader carries a tag (HostTag,
## `host_word`: "LEADER" in a group, "HOST" in a room).
## editable (the group's leader): tap a player, then a place: moved(id, team, slot); uneven teams
## (1 VS 2) are fine. take_empty (a room's player): a tap on an empty place = slot_tapped(team, slot).
## kick (the room's host): SlotKick_<n> on every other player = kick_tapped(id).
## seats (a CUSTOM ROOM's page, RoomPage): the reference's seats instead, one numbered bar per place
## (a square number box SeatNo_<n> + the bar), a column per side with its name in its colour above;
## an empty place is a plain dark bar, a taken one the player's PlayerBanner (their banner art, their
## picture, the name centred, the level, the talking / muted mark; the host's yellow corner HostTag).
## A tap: an empty place = slot_tapped(team, slot), another player's = player_tapped(id), your own
## nothing. No KICK on the panel (the player's card has it).
## Node names: SlotPanel, SlotTeam_<0|1>, Slot_<team>_<i>, SlotKick_<n> (n = team * per_team + i),
## HostTag.

signal moved(id: String, team: int, slot: int)
signal slot_tapped(team: int, slot: int)
signal kick_tapped(id: String)
signal player_tapped(id: String)

const TEAM_NAMES := ["BLUE", "ORANGE"]
const TEAM_COLORS := [Color(0.106, 0.569, 0.851), Color(0.95, 0.47, 0.13)]
const SLOT_W := 300.0

var editable := false
var take_empty := false
var kick := false
var host_word := "LEADER"
var seats := false
var picked := ""                         # the player the leader tapped (moves with the next tap)
var _per := 1
var _entries: Array = []


func _init() -> void:
	name = "SlotPanel"
	add_theme_constant_override("separation", 18)
	alignment = BoxContainer.ALIGNMENT_CENTER


## Who sits where: {"<team>_<slot>": entry}.
static func seat_map(entries: Array) -> Dictionary:
	var out := {}
	for e: Dictionary in entries:
		out["%d_%d" % [int(e.get("team", 0)), int(e.get("slot", 0))]] = e
	return out


## The players a team for a team size: SOLO 1, DUO 2, SQUAD 4 (a 2-, 4- or 8-place panel).
static func places_for(team_size: int) -> int:
	return 4 if team_size >= 4 else (2 if team_size == 2 else 1)


func show_slots(per_team: int, entries: Array) -> void:
	_per = maxi(per_team, 1)
	_entries = entries
	if picked != "" and not entries.any(func(e: Dictionary) -> bool: return String(e.get("id", "")) == picked):
		picked = ""
	for c in get_children():
		remove_child(c)
		c.queue_free()
	var taken := seat_map(entries)
	for t in 2:
		var col := VBoxContainer.new()
		col.name = "SlotTeam_%d" % t
		col.add_theme_constant_override("separation", 8 if seats else 6)
		if seats:
			col.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		add_child(col)
		var head := UI.label(String(TEAM_NAMES[t]), 17 if seats else 18, TEAM_COLORS[t], "heavy")
		col.add_child(head)
		for i in _per:
			var e: Dictionary = taken.get("%d_%d" % [t, i], {})
			col.add_child(_seat_row(t, i, e) if seats else _slot_row(t, i, e))


func _slot_row(t: int, i: int, e: Dictionary) -> HBoxContainer:
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 6)
	var b := Button.new()
	b.name = "Slot_%d_%d" % [t, i]
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(SLOT_W, UI.TOUCH_MIN)
	b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var filled := not e.is_empty()
	var id := String(e.get("id", ""))
	var lit := filled and id == picked
	var edge: Color = UI.ACCENT if lit else Color(TEAM_COLORS[t], 0.7 if filled else 0.3)
	var bg := Color(TEAM_COLORS[t], 0.22) if filled else Color(0, 0, 0, 0.4)
	var st := UI.chamfer(bg, 8, 3 if lit else 1, edge, 8.0, ["br"])
	for s in ["normal", "focus", "hover", "pressed", "hover_pressed", "disabled"]:
		b.add_theme_stylebox_override(s, st)
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 8)
	h.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	h.offset_left = 12
	h.offset_right = -8
	h.mouse_filter = Control.MOUSE_FILTER_IGNORE
	b.add_child(h)
	var who := String(e.get("name", "PLAYER")) + ("  (YOU)" if bool(e.get("me", false)) else "") if filled else "EMPTY"
	var l := UI.ellipsis(UI.label(who, 19, UI.TEXT if filled else UI.TEXT_DIM, "heavy" if filled else "bold"))
	l.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	l.mouse_filter = Control.MOUSE_FILTER_IGNORE
	h.add_child(l)
	if filled and bool(e.get("host", false)):
		var tag := UI.label(host_word, 12, UI.INK, "heavy")
		tag.name = "HostTag"
		tag.add_theme_stylebox_override("normal", UI.chamfer(UI.ACCENT, 4, 0, Color.TRANSPARENT, 4.0, ["br"]))
		tag.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		tag.mouse_filter = Control.MOUSE_FILTER_IGNORE
		h.add_child(tag)
	b.pressed.connect(_on_slot.bind(t, i))
	row.add_child(b)
	if kick and filled and not bool(e.get("me", false)) and not bool(e.get("host", false)):
		var k := UI.button("KICK", 15, "danger", Vector2(84, UI.TOUCH_MIN))
		k.name = "SlotKick_%d" % (t * _per + i)
		k.pressed.connect(func() -> void: kick_tapped.emit(id))
		row.add_child(k)
	return row


## A room's seat (seats): the number box and the bar; a taken bar shows the player's banner.
func _seat_row(t: int, i: int, e: Dictionary) -> HBoxContainer:
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 4)
	var n := t * _per + i + 1
	var no := UI.label(str(n), 22, UI.TEXT, "number")
	no.name = "SeatNo_%d" % n
	no.custom_minimum_size = Vector2(RoomPage.SEAT_H, RoomPage.SEAT_H)
	no.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	no.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	no.add_theme_stylebox_override("normal", UI.box(Color(0.03, 0.03, 0.035, 0.92), 0, 1, Color(1, 1, 1, 0.12), 0.0))
	row.add_child(no)
	var b := Button.new()
	b.name = "Slot_%d_%d" % [t, i]
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(0, RoomPage.SEAT_H)
	b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	b.clip_contents = true
	var filled := not e.is_empty()
	var empty_st: StyleBox = UI.box(Color(0.03, 0.03, 0.035, 0.7), 0, 1, Color(1, 1, 1, 0.1), 0.0)
	var press_st: StyleBox = UI.box(Color(1, 1, 1, 0.1), 0, 1, Color(UI.ACCENT, 0.6), 0.0)
	if filled:
		empty_st = StyleBoxEmpty.new()
		press_st = empty_st
	for s in ["normal", "focus", "hover", "disabled"]:
		b.add_theme_stylebox_override(s, empty_st)
	for s in ["pressed", "hover_pressed"]:
		b.add_theme_stylebox_override(s, press_st)
	if filled:
		var ban := PlayerBanner.make(PlayerBanner.from_member({"id": e.get("id", ""), "name": e.get("name", ""), "me": e.get("me", false),
			"leader": e.get("host", false), "lk": e.get("lk", [])}), 0.0, RoomPage.SEAT_H)
		ban.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
		b.add_child(ban)
		b.draw.connect(func() -> void:
			if b.is_pressed():
				b.draw_rect(Rect2(Vector2.ZERO, b.size), Color(1, 1, 1, 0.12)))
		for sig in ["button_down", "button_up"]:
			b.connect(sig, b.queue_redraw)
	b.pressed.connect(_on_slot.bind(t, i))
	row.add_child(b)
	return row


## The room's rules for its lobby: the room's name and a strip of tags (FIRST TO 5, HP 100, ONE GUN...:
## RoomRules.summary), node "RoomRules" with "RoomName" and "RuleTag_<n>".
static func rules_strip(rules: Dictionary, team: bool) -> Control:
	var box := HFlowContainer.new()
	box.name = "RoomRules"
	box.add_theme_constant_override("h_separation", 8)
	box.add_theme_constant_override("v_separation", 6)
	var s := RoomRules.sanitize(rules)
	if String(s.name) != "":
		var nm := UI.label(String(s.name), 19, UI.TEXT, "heavy")
		nm.name = "RoomName"
		box.add_child(nm)
	var n := 0
	for t: String in RoomRules.summary(s, team):
		var tag := UI.label(t, 17, UI.INK if n == 0 else UI.TEXT, "heavy")      # (readable on a phone: 17 px, roomy)
		tag.name = "RuleTag_%d" % n
		var ts := UI.chamfer(UI.ACCENT if n == 0 else Color(1, 1, 1, 0.12), 5, 0, Color.TRANSPARENT, 12.0, ["br"])
		ts.content_margin_top = 5
		ts.content_margin_bottom = 5
		tag.add_theme_stylebox_override("normal", ts)
		tag.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		box.add_child(tag)
		n += 1
	return box


## A tap on a place: the leader picks a player, then the place they go to; a room's player takes an
## empty place.
func _on_slot(t: int, i: int) -> void:
	Audio.play("ui_click", -4.0)
	var e: Dictionary = seat_map(_entries).get("%d_%d" % [t, i], {})
	if editable:
		if picked != "":
			var mine: Dictionary = {}
			for x: Dictionary in _entries:
				if String(x.get("id", "")) == picked:
					mine = x
			var id := picked
			picked = ""
			if int(mine.get("team", -1)) != t or int(mine.get("slot", -1)) != i:
				moved.emit(id, t, i)
			show_slots(_per, _entries)
		elif not e.is_empty():
			picked = String(e.get("id", ""))
			show_slots(_per, _entries)
		return
	if take_empty and e.is_empty():
		slot_tapped.emit(t, i)
	elif seats and not e.is_empty() and not bool(e.get("me", false)):
		player_tapped.emit(String(e.get("id", "")))
