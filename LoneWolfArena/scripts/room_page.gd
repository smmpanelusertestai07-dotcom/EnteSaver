class_name RoomPage
extends RefCounted
## The inside of a CUSTOM ROOM (LobbyFriends' "room" page while this phone hosts a room or sits in
## one), laid out by the reference's room page with our own art and words (design/STYLE_SPEC.txt,
## the room page):
##  * TOP BAR (RoomHead): this phone's PlayerBanner strip at the left (RoomMe: its banner art behind
##    its picture with the level badge, the name and a thin XP line); the page's title is the ROOM'S
##    NAME in white caps at the right (PageTitle); X at the far right (RoomLeave) leaves, asked first
##    (ask_leave: the host CLOSE THIS ROOM?, a player LEAVE THIS ROOM?).
##  * INFO column at the left (RoomInfo, INFO_W of the width): "ID nnnnnn" (RoomId) with the COPY
##    icon right after it (RoomCopyId); the arena's picture as a wide banner with its name on a dark
##    strip (RoomArena); the MODE line in yellow caps, LONE WOLF + the team type + CLASSIC or CUSTOM,
##    with a padlock at its right end when the room has a password (RoomMode); PUBLIC / PRIVATE
##    (RoomClass; the host also reads its password there); the RULE TABLE (RoomRuleTable: label in
##    grey caps, value white and right-aligned, a value off CLASSIC in yellow; folded four values,
##    the chevron RoomRulesMore unfolds all of RoomRules.table over the chat box and folds it again).
##  * CHAT box under it (RoomChatBox): the room chat's last lines (the host's marked [HOST] in
##    orange, names yellow, text white) and TAP TO REPLY (RoomChat), which opens the ROOM chat.
##  * PLAYERS panel at the right (RoomPlayers): a people mark, n/max (RoomCount) and ONE grey line
##    (RoomStatus) from status(), the rule that also enables START, so the two never disagree; a
##    passing note under it (RoomNote: LobbyFriends._net_status); the seats (SlotPanel, seats: a
##    numbered bar per place, a column per side; a taken place is the player's PlayerBanner).
##    A tap on an empty place asks CHANGE PLACE?; on another player opens their card (card(): the
##    banner, PROFILE, ADD FRIEND, MUTE and, for the host, KICK); on your own does nothing.
##  * ACTION row: the voice glyphs speaker | mic with a thin divider (RoomSpeaker, RoomMic: a tap
##    opens our OFF / ALL / GROUP popup; a slash is off); INVITE (RoomInvite, light grey with its
##    icon) directly above START (RoomStart, big and yellow in the bottom-right corner, dimmed while
##    status() says it cannot go; a tap on it dimmed shows the same reason: RoomStartWhy). A player
##    who is not the host sees the status in START's place (RoomWait). No READY step.
##  * A PAID CUSTOM room (its challenge on the game's server, ServerApi): the top bar's ENTRY chip
##    between this phone's strip and the title (RoomPaid: our gem and "PRIZE 80" (diamonds), our coin
##    and "ENTRY 20" (coins), and PAID,
##    or TAP TO PAY for a player in it whose fee is not paid: the fee asked and paid, LobbyFriends.
##    pay_in_room); the host's INVITE ALL ONLINE left of INVITE (RoomInviteAll: once, then INVITED;
##    every player online with PAID CHALLENGE INVITES on gets the room's popup); left of the host's
##    START, when its own fee is taken (RoomFeeWhen: RoomCreate.HOST_FEE_LINE); the host's START
##    sends the seated players and their sides first (ServerApi.start_challenge with roster_from)
##    and starts the match only when the server took them ("unpaid": who has not paid, by name).

const INFO_W := 0.35                     # the INFO column's share of the page's width
const TOP := 72.0                        # the panels start under the top bar
const INFO_BOTTOM := 502.0               # the INFO panel's foot; the chat box below it
const PLAYERS_BOTTOM := 562.0            # the PLAYERS panel's foot; INVITE and START below it
const PIC_H := 176.0                     # the arena's picture (the list rows' thumbnail, larger)
const SEAT_H := 56.0                     # a seat's bar: a touch target
const CHAT_LINES := 6
const HOST_ORANGE := Color(0.96, 0.52, 0.2)
const DIM_START := Color(0.44, 0.34, 0.03)   # START dimmed: dark yellow
const PANEL_BG := Color(0.07, 0.06, 0.075, 0.86)


## The page's title: the room's name (a player's: its host's roster), or CUSTOM ROOM.
static func title(cloud: Cloud) -> String:
	var rules: Dictionary = cloud.room_rules if cloud.room_code != "" else cloud.joined_rules
	var n := String(rules.get("name", ""))
	return n if n != "" else "CUSTOM ROOM"


## Whether the room can START now and the one line its players panel says about it: START is
## enabled by the same answer, so the two can never disagree. It follows Cloud.room_start's own
## order (a match already starting, offline, then SOLO: the player who joined with the password;
## DUO / SQUAD: NetGroup.plan's "match", a player on each side). {"ok": bool, "text": String}; a
## player who is not the host is never "ok" (only the host starts). Uneven sides may start.
static func status(cloud: Cloud) -> Dictionary:
	if not cloud.in_room():
		return {"ok": false, "text": "OPENING THE ROOM..."}
	var host := String(cloud.group.get("leader", "")) == cloud.my_id
	var size := int(cloud.group.get("size", 1))
	var members: Array = cloud.group.get("members", [])
	if cloud.in_session or cloud.session_multi or not cloud._outgoing.is_empty() or String(cloud.group.get("status", "")) == "in_match":
		return {"ok": false, "text": "STARTING..."}
	if cloud.status != "online":
		return {"ok": false, "text": "OFFLINE: RECONNECTING..."}
	var sides := [0, 0]
	for m: Dictionary in members:
		sides[clampi(int(m.get("team", 0)), 0, 1)] += 1
	var why := ""
	if size <= 1 and host:
		if cloud.room_guest.is_empty():      # (SOLO starts the 1 vs 1 with the player who joined: Cloud.start_room_match)
			why = "NOT ENOUGH PLAYERS (%d/2)" % members.size() if members.size() < 2 else "A PLAYER IS JOINING..."
	elif members.size() < 2:
		why = "NOT ENOUGH PLAYERS (%d/2)" % members.size()
	elif size > 1:
		var plan := NetGroup.plan(members, size)
		if plan != "match":
			why = "EACH SIDE NEEDS A PLAYER" if plan == "search" else plan
	if why != "":
		return {"ok": false, "text": why}
	if not host:
		return {"ok": false, "text": "WAITING FOR THE HOST TO START"}
	if size > 1 and sides[0] != sides[1]:
		return {"ok": true, "text": "THE SIDES ARE UNEVEN (%d VS %d): START WHEN READY" % [sides[0], sides[1]]}
	return {"ok": true, "text": "READY: TAP START"}


## The MODE line: LONE WOLF, the team type and CLASSIC or CUSTOM.
static func mode_line(rules: Dictionary, size: int) -> String:
	return "LONE WOLF  ·  %s  ·  %s" % [String(RoomList.SIZE_WORD.get(size, "SOLO")),
		"CLASSIC" if RoomRules.is_classic(rules, size > 1) else "CUSTOM"]


## Builds the page into `page` (LobbyDialogs.open_page without side tabs). Returns the controls
## LobbyFriends keeps: {"note": the passing note's Label, "lines": the chat lines (its list), "scroll"}.
static func build(lf: LobbyFriends, page: Dictionary, cloud: Cloud) -> Dictionary:
	var host := cloud.room_code != ""
	var size := int(cloud.group.get("size", 1)) if cloud.in_room() else 1
	var rules: Dictionary = cloud.room_rules if host else cloud.joined_rules
	var body := page.body as Control
	var inner := body.get_parent() as Control
	body.visible = false
	var root := Control.new()
	root.name = "RoomPage"
	UI.full_rect(root)
	root.mouse_filter = Control.MOUSE_FILTER_IGNORE
	inner.add_child(root)
	inner.move_child(root, body.get_index() + 1)     # (under the X and the title, which stay on top)
	var t := page.title as Label
	t.text = title(cloud).to_upper()
	t.offset_left = -600
	UI.ellipsis(t)
	var close := inner.find_child("Close", false, false) as Button
	if close:
		close.name = "RoomLeave"
	# the top bar: this phone's banner strip
	own_strip(root, "RoomHead", "RoomMe")
	_info_panel(lf, root, cloud, host, size, rules)
	var lines := _chat_box(lf, root, cloud)
	var note := _players_panel(lf, root, cloud, size)
	_action_row(lf, root, cloud, host)
	_paid_parts(lf, root, cloud, host)
	# the status line and START follow the room between rebuilds (the relay back, a match starting)
	var live := Timer.new()
	live.name = "RoomLive"
	live.wait_time = 0.5
	live.autostart = true
	live.timeout.connect(follow_status.bind(root))
	root.add_child(live)
	return {"note": note, "lines": lines[1], "scroll": lines[0]}


## The page's status line, START (dimmed or not, its reason under a tap) and a player's line in
## START's place, from status() again: the room page is rebuilt when its players change, this
## follows what changes without them (the relay lost or back, a match starting or not).
static func follow_status(root: Control) -> void:
	if not is_instance_valid(root) or not root.is_inside_tree():
		return
	var st := status(Game.cloud_service())
	var said := root.find_child("RoomStatus", true, false) as Label
	if said and said.text != String(st.text):
		said.text = String(st.text)
	var wait := root.find_child("RoomWait", false, false) as Label
	if wait and wait.text != String(st.text):
		wait.text = String(st.text)
	var chip := root.find_child("RoomPaid", false, false) as Button
	if chip:
		var ps := paid_state(Game.cloud_service())
		if String(chip.get_meta("state", "")) != str(ps):
			chip.set_meta("state", str(ps))
			chip.visible = not ps.is_empty()
			chip.queue_redraw()
		var all := root.find_child("RoomInviteAll", false, false) as Button
		if all:
			all.visible = not ps.is_empty() and bool(ps.host) and Game.cloud_service().room_public
	var start := root.find_child("RoomStart", false, false) as Button
	if start and start.disabled == bool(st.ok):
		start.disabled = not bool(st.ok)
		if bool(st.ok):
			UI.set_caption(start, "START")     # (a start that did not go: START again)
		var why_b := start.find_child("RoomStartWhy", false, false) as Control
		if why_b:
			why_b.visible = start.disabled


## This phone's banner strip in a CUSTOM ROOM page's top bar, at its left (the room's page, and
## the list and create pages: LobbyFriends.open). head_name / me_name: its holder and the strip.
static func own_strip(parent: Control, head_name: String, me_name: String) -> Control:
	var head := Control.new()
	head.name = head_name
	head.position = Vector2(8, 6)
	head.size = Vector2(340, 60)
	head.mouse_filter = Control.MOUSE_FILTER_IGNORE
	parent.add_child(head)
	var me := PlayerBanner.make(PlayerBanner.mine(), 340.0, 60.0)
	me.name = me_name
	head.add_child(me)
	return head


static func _panel(name: String) -> Panel:
	var p := Panel.new()
	p.name = name
	p.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var st := UI.box(PANEL_BG, 0, 1, Color(1, 1, 1, 0.08), 0.0)
	p.add_theme_stylebox_override("panel", st)
	p.draw.connect(func() -> void: p.draw_rect(Rect2(0, 0, 56, 3), UI.ACCENT))     # a short yellow bar on its top edge
	return p


## The INFO column: ID + COPY, the arena, the mode line, PUBLIC / PRIVATE and the rule table.
static func _info_panel(lf: LobbyFriends, root: Control, cloud: Cloud, host: bool, size: int, rules: Dictionary) -> void:
	var p := _panel("RoomInfo")
	p.anchor_right = INFO_W
	p.offset_left = 8
	p.offset_right = -6
	p.offset_top = TOP
	p.offset_bottom = INFO_BOTTOM
	root.add_child(p)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 4)
	v.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	v.offset_left = 14
	v.offset_right = -14
	v.offset_top = 6
	v.offset_bottom = -6
	p.add_child(v)
	var code := cloud.room_code if host else String(cloud.group.get("room", cloud.joining_code()))
	var idrow := HBoxContainer.new()
	idrow.add_theme_constant_override("separation", 2)
	v.add_child(idrow)
	var id := UI.label("ID  %s" % code, 25, UI.TEXT, "heavy")
	id.name = "RoomId"
	id.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	idrow.add_child(id)
	var copy := _glyph_button("RoomCopyId", "copy")
	copy.pressed.connect(func() -> void:
		DisplayServer.clipboard_set(LobbyFriends.room_share_text(Game.cloud_service()))
		lf.note("COPIED: SEND IT TO YOUR FRIENDS"))
	idrow.add_child(copy)
	# the arena, as a wide banner with its name on a dark strip
	var pic := Control.new()
	pic.name = "RoomArena"
	pic.custom_minimum_size = Vector2(0, PIC_H)
	pic.clip_contents = true
	pic.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var map := UI.texture("mode_lonewolf.jpg")
	pic.draw.connect(func() -> void:
		var r := Rect2(Vector2.ZERO, pic.size)
		if map:
			LobbyProfile.draw_cover(pic, map, r)
		else:
			pic.draw_rect(r, Color(0.1, 0.1, 0.12))
		pic.draw_rect(Rect2(0, r.size.y - 30, r.size.x, 30), Color(0, 0, 0, 0.62))
		HudDraw.text(pic, RoomList.MAP_NAME, Vector2(r.size.x * 0.5, r.size.y - 15), 18, UI.TEXT, 1, 0, "heavy")
		pic.draw_rect(r, Color(0, 0, 0, 0.6), false, 1.0))
	v.add_child(pic)
	# the mode line, with a padlock at its right end when the room has a password
	var mode := Control.new()
	mode.name = "RoomMode"
	mode.custom_minimum_size = Vector2(0, 32)
	mode.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var line := mode_line(rules, size)
	var locked := cloud.room_locked()
	mode.set_meta("text", line)
	mode.set_meta("locked", locked)
	mode.draw.connect(func() -> void:
		var w := mode.size.x - (30.0 if locked else 0.0)
		HudDraw.text(mode, RoomList.fit(line, w, 19, "heavy"), Vector2(0, mode.size.y * 0.5), 19, UI.ACCENT, 0, 0, "heavy")
		if locked:
			RoomList.draw_lock(mode, Vector2(mode.size.x - 11.0, mode.size.y * 0.5 - 2.0), UI.TEXT_DIM))
	v.add_child(mode)
	var listed := cloud.room_listed()
	var cls := "PUBLIC" if listed == 1 else ("PRIVATE" if listed == 0 else "")
	if host and cloud.room_pin != "":
		cls += "  ·  PASSWORD %s" % cloud.room_pin
	var cl := UI.label(cls, 19, UI.TEXT, "bold")
	cl.name = "RoomClass"
	UI.ellipsis(cl)
	v.add_child(cl)
	# the rule table: four values folded; the chevron unfolds all of them over the chat box
	var table := rule_grid(rules, size > 1, 4)
	table.name = "RoomRuleTable"
	v.add_child(table)
	var more := _glyph_button("RoomRulesMore", "chevron")
	more.custom_minimum_size = Vector2(0, UI.TOUCH_MIN)
	more.size_flags_horizontal = Control.SIZE_FILL
	more.pressed.connect(func() -> void: _toggle_rules(root, rules, size > 1, more))
	v.add_child(more)


## The rule table: two columns of label (grey caps) and value (white, right-aligned; yellow when it
## differs from CLASSIC), the first `rows` rows of RoomRules.table (all when rows < 0).
static func rule_grid(rules: Dictionary, team: bool, rows := -1, from := 0) -> GridContainer:
	var g := GridContainer.new()
	g.columns = 4
	g.add_theme_constant_override("h_separation", 10)
	g.add_theme_constant_override("v_separation", 2)
	var list := RoomRules.table(rules, team).slice(from)
	if rows >= 0:
		list = list.slice(0, rows)
	for i in list.size():
		var r: Array = list[i]
		var k := UI.label(String(r[1]), 16, UI.TEXT_DIM, "bold")
		k.name = "RuleKey_%s" % String(r[0])
		k.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		UI.ellipsis(k)
		g.add_child(k)
		var val := UI.label(String(r[2]), 17, UI.ACCENT if bool(r[3]) else UI.TEXT, "heavy")
		val.name = "RuleValue_%s" % String(r[0])
		val.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
		g.add_child(val)
	return g


## The chevron: the whole rule table over the chat box (RoomRulesAll), or folded again.
static func _toggle_rules(root: Control, rules: Dictionary, team: bool, more: Button) -> void:
	var open := root.find_child("RoomRulesAll", false, false)
	more.set_meta("open", open == null)
	more.queue_redraw()
	if open:
		open.queue_free()
		root.remove_child(open)
		return
	var p := _panel("RoomRulesAll")
	p.add_theme_stylebox_override("panel", UI.box(Color(0.06, 0.05, 0.065, 0.99), 0, 1, Color(1, 1, 1, 0.08), 0.0))
	p.mouse_filter = Control.MOUSE_FILTER_STOP
	p.anchor_right = INFO_W
	p.offset_left = 8
	p.offset_right = -6
	p.offset_top = INFO_BOTTOM - 6.0
	p.offset_bottom = 712
	root.add_child(p)
	var g := rule_grid(rules, team, -1, 4)     # (the rows after the four the folded table shows: one table, read on)
	g.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	g.offset_left = 14
	g.offset_right = -14
	g.offset_top = 12
	p.add_child(g)


## The chat box: the room chat's last lines and TAP TO REPLY. [its ScrollContainer, its lines].
static func _chat_box(lf: LobbyFriends, root: Control, cloud: Cloud) -> Array:
	var p := _panel("RoomChatBox")
	p.anchor_right = INFO_W
	p.offset_left = 8
	p.offset_right = -6
	p.offset_top = INFO_BOTTOM + 8.0
	p.offset_bottom = 712
	root.add_child(p)
	var sc := ScrollContainer.new()
	sc.name = "RoomChatScroll"
	sc.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	sc.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	sc.offset_left = 12
	sc.offset_right = -8
	sc.offset_top = 8
	sc.offset_bottom = -60
	UI.style_scroll(sc)
	p.add_child(sc)
	var lines := VBoxContainer.new()
	lines.name = "RoomChatLines"
	lines.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	lines.add_theme_constant_override("separation", 2)
	sc.add_child(lines)
	fill_chat(lines, cloud)
	var reply := Button.new()
	reply.name = "RoomChat"
	reply.focus_mode = Control.FOCUS_NONE
	reply.anchor_top = 1.0
	reply.anchor_right = 1.0
	reply.anchor_bottom = 1.0
	reply.offset_top = -56
	for s in ["normal", "hover", "pressed", "hover_pressed", "focus", "disabled"]:
		reply.add_theme_stylebox_override(s, StyleBoxEmpty.new())
	reply.disabled = not cloud.in_room()
	reply.draw.connect(func() -> void:
		var s := reply.size
		reply.draw_rect(Rect2(0, 0, s.x, 1), Color(1, 1, 1, 0.1))
		if reply.is_pressed():
			reply.draw_rect(Rect2(Vector2.ZERO, s), Color(1, 1, 1, 0.08))
		_draw_bubble(reply, Vector2(30, s.y * 0.5), UI.TEXT)
		reply.draw_rect(Rect2(56, s.y * 0.5 - 12, 3, 24), UI.ACCENT)
		HudDraw.text(reply, "TAP TO REPLY", Vector2((s.x + 60.0) * 0.5, s.y * 0.5), 17, UI.TEXT_DIM, 1, 0, "bold"))
	for sig in ["button_down", "button_up"]:
		reply.connect(sig, reply.queue_redraw)
	reply.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		LobbyNet.open_group(lf.lobby)
		if lf.lobby.dialogs.modal and is_instance_valid(lf.lobby.dialogs.modal):
			lf.lobby.dialogs.modal.set_meta("on_back", lf.open.bind("room")))
	p.add_child(reply)
	var feed := ChatFeed.new()
	feed.name = "RoomChatFeed"
	feed.lines = lines
	feed.cloud = cloud
	p.add_child(feed)
	cloud.group_chat_changed.connect(feed.refill)
	return [sc, lines]


## The chat box's live lines: the room chat's signal (Cloud.group_chat_changed) refills them. Its
## target is this node in the chat box, so the engine drops the connection with the page, and a
## page built again (a player joins, back from TAP TO REPLY) connects its own box. (Not a bound
## static callable: Godot takes two of them for equal whatever they bind, so the new box was never
## connected and the old one's call failed on its freed lines at every line.)
class ChatFeed extends Node:
	var lines: VBoxContainer
	var cloud: Cloud

	func refill() -> void:
		if is_instance_valid(lines) and lines.is_inside_tree() and is_instance_valid(cloud):
			RoomPage.fill_chat(lines, cloud)


## The chat box's lines: the last CHAT_LINES of the room chat, "[HOST]" (orange) before the host's
## lines (by the sender's id: a player who takes the host's name is not tagged), the name in yellow,
## the text in white.
static func fill_chat(lines: VBoxContainer, cloud: Cloud) -> void:
	for c in lines.get_children():
		lines.remove_child(c)
		c.queue_free()
	var gid := String(cloud._grp.get("gid", "")) if cloud.in_room() else ""
	var host_id := String(cloud.group.get("leader", ""))
	var msgs := NetChat.group_messages(gid)
	for e: Array in msgs.slice(maxi(msgs.size() - CHAT_LINES, 0)):
		var who := String(e[2])
		var rt := RichTextLabel.new()
		rt.bbcode_enabled = true
		rt.fit_content = true
		rt.scroll_active = false
		rt.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		rt.mouse_filter = Control.MOUSE_FILTER_IGNORE
		rt.add_theme_font_override("normal_font", UI.font("bold"))
		rt.add_theme_font_size_override("normal_font_size", 16)
		var tag := "[color=#%s][HOST][/color]" % HOST_ORANGE.to_html(false) if host_id != "" and e.size() > 4 and String(e[4]) == host_id else ""
		rt.text = "%s[color=#%s]%s:[/color] [color=#%s]%s[/color]" % [tag, UI.ACCENT.to_html(false), _bb(who), UI.TEXT.to_html(false), _bb(String(e[3]))]
		lines.add_child(rt)
	if msgs.is_empty():
		var none := UI.label("NO MESSAGES YET", 15, Color(1, 1, 1, 0.35), "bold")
		none.name = "RoomChatNone"
		lines.add_child(none)


## Text for a RichTextLabel as it is, never as markup (a player's line).
static func _bb(t: String) -> String:
	return t.replace("[", "[lb]")


## The PLAYERS panel: the head (people mark, n/max, the status line), the note and the seats.
## Returns the note's Label.
static func _players_panel(lf: LobbyFriends, root: Control, cloud: Cloud, size: int) -> Label:
	var p := _panel("RoomPlayers")
	p.anchor_left = INFO_W
	p.anchor_right = 1.0
	p.offset_left = 10
	p.offset_right = -8
	p.offset_top = TOP
	p.offset_bottom = PLAYERS_BOTTOM
	root.add_child(p)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 8)
	v.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	v.offset_left = 16
	v.offset_right = -16
	v.offset_top = 8
	v.offset_bottom = -10
	p.add_child(v)
	var hrow := HBoxContainer.new()
	hrow.add_theme_constant_override("separation", 10)
	hrow.custom_minimum_size = Vector2(0, 40)
	v.add_child(hrow)
	var people := TextureRect.new()
	people.texture = UI.icon_texture("v_player")
	people.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	people.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	people.custom_minimum_size = Vector2(26, 26)
	people.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	hrow.add_child(people)
	var members := cloud.group_members()
	var count := UI.label("%d/%d" % [members.size(), NetGroup.cap(size, true)], 21, UI.TEXT, "heavy")
	count.name = "RoomCount"
	count.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	hrow.add_child(count)
	var st := status(cloud)
	var said := UI.label(String(st.text), 18, UI.TEXT_DIM, "bold")
	said.name = "RoomStatus"
	said.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	said.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	UI.ellipsis(said)
	hrow.add_child(said)
	var rule := ColorRect.new()
	rule.color = Color(1, 1, 1, 0.12)
	rule.custom_minimum_size = Vector2(0, 1)
	rule.mouse_filter = Control.MOUSE_FILTER_IGNORE
	v.add_child(rule)
	var note := UI.label("", 17, UI.ACCENT, "bold")
	note.name = "RoomNote"
	note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	v.add_child(note)
	if not cloud.in_room():
		return note
	var panel := SlotPanel.new()
	panel.seats = true
	panel.take_empty = true
	panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	panel.slot_tapped.connect(func(t: int, i: int) -> void: ask_place(lf, t, i))
	panel.player_tapped.connect(func(id: String) -> void: card(lf, id))
	v.add_child(panel)
	panel.show_slots(NetGroup.places(size, true), LobbyFriends.room_entries(members, size))
	return note


## An empty place: CHANGE PLACE? CANCEL | CONFIRM, then this player moves there (Cloud.room_take).
static func ask_place(lf: LobbyFriends, t: int, i: int) -> void:
	var cloud := Game.cloud_service()
	var size := int(cloud.group.get("size", 1))
	var n := t * NetGroup.places(size, true) + i + 1
	ask(lf, "CHANGE PLACE?", "Move to place %d (%s)?" % [n, String(SlotPanel.TEAM_NAMES[t])], "CONFIRM", func() -> void:
		var ok := Game.cloud_service().room_take(t, i)
		lf.open("room")
		if not ok:
			lf.note("THAT PLACE IS TAKEN"))


## Another player's place: their card (RoomPlayerCard): their banner, PROFILE, ADD FRIEND (or that
## a request went: REQUEST SENT only once it did, TRY AGAIN when it could not go), MUTE / UNMUTE and,
## for the host, KICK (asked first). Back: the room's page.
static func card(lf: LobbyFriends, id: String) -> void:
	var cloud := Game.cloud_service()
	var m := {}
	for e: Dictionary in cloud.group_members():
		if String(e.id) == id:
			m = e
	if m.is_empty() or bool(m.get("me", false)):
		return
	var who := String(m.get("name", "PLAYER"))
	var v := over(lf, "PLAYER", 700.0)
	var info := PlayerBanner.from_member(m)
	info.style = "strip"
	var ban := PlayerBanner.make(info, 640.0, 72.0)
	ban.name = "RoomPlayerCard"
	v.add_child(ban)
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 10)
	v.add_child(row)
	var prof := UI.button("PROFILE", 18, "dark", Vector2(150, UI.TOUCH_MIN))
	prof.name = "CardProfile"
	prof.pressed.connect(func() -> void:
		shut(lf, false)
		lf.lobby.profile_ui.open_player(id, "room"))
	row.add_child(prof)
	if not Game.is_friend(id):
		var asked := cloud.friend_asked(id)
		var add := UI.button("REQUEST SENT" if asked else "ADD FRIEND", 18, "dark" if asked else "light", Vector2(200, UI.TOUCH_MIN))
		add.name = "CardAddFriend"
		add.disabled = asked
		add.pressed.connect(func() -> void:
			if not lf.add_friend(id, func() -> void: lf.open("room")):
				return                   # (IS IT YOUR FRIEND? asked first: nothing went yet)
			var sent := Game.cloud_service().friend_asked(id)
			add.disabled = sent
			UI.set_caption(add, "REQUEST SENT" if sent else "TRY AGAIN"))
		row.add_child(add)
	var mute := UI.button("UNMUTE" if NetVoice.is_muted(id) else "MUTE", 18, "dark", Vector2(140, UI.TOUCH_MIN))
	mute.name = "CardMute"
	mute.pressed.connect(func() -> void:
		NetVoice.set_muted(id, not NetVoice.is_muted(id))
		UI.set_caption(mute, "UNMUTE" if NetVoice.is_muted(id) else "MUTE"))
	row.add_child(mute)
	if cloud.room_code != "" and String(cloud.group.get("leader", "")) == cloud.my_id:
		var kick := UI.button("KICK", 18, "danger", Vector2(130, UI.TOUCH_MIN))
		kick.name = "CardKick"
		kick.pressed.connect(func() -> void:
			ask(lf, "KICK PLAYER?", "Put %s out of the room? They cannot come back into it." % who, "KICK", func() -> void:
				Game.cloud_service().kick_from_group(id)
				lf.open("room"), true))
		row.add_child(kick)


## X (and Android back) on the room's page: asked first. The host CLOSE THIS ROOM? (everyone in it
## goes back to the lobby), a player LEAVE THIS ROOM?; OK leaves, CANCEL stays.
static func ask_leave(lf: LobbyFriends) -> void:
	var cloud := Game.cloud_service()
	var host := cloud.room_code != ""
	var title_text := "CLOSE THIS ROOM?" if host else "LEAVE THIS ROOM?"
	var text := "The room closes for everyone in it: they go back to the lobby." if host else "You leave the room. You can join it again while it is open."
	ask(lf, title_text, text, "OK", func() -> void:
		var c := Game.cloud_service()
		if c.room_code != "":
			c.close_room()
		else:
			c.leave_join()
		lf.open("rooms"))


## A small popup OVER the room's page, as the reference asks its questions over the room (the room
## dimmed behind, not gone): the game's popup look (UI.popup_header with its X, UI.popup_body) on a
## shade inside the page's own modal. Its X, CANCEL and Android back close it (shut) and give the
## page its own back again; while it is open the page is not built again (LobbyFriends.
## _on_room_changed), and it is built afresh when it closes. One at a time. Returns its column.
## Node names: RoomAsk (the layer), RoomAskFrame.
static func over(lf: LobbyFriends, head_text: String, width := 680.0) -> VBoxContainer:
	var modal := lf.lobby.dialogs.modal
	var back_was: Variant = modal.get_meta("on_back") if modal.has_meta("on_back") else null
	var old := modal.get_node_or_null("RoomAsk")
	if old:
		back_was = old.get_meta("page_back", null)
		_drop(old)
	var m := Control.new()
	m.name = "RoomAsk"
	UI.full_rect(m)
	m.mouse_filter = Control.MOUSE_FILTER_STOP
	m.set_meta("page_back", back_was)
	modal.add_child(m)
	var shade := UI.blur_shade(0.6)
	UI.full_rect(shade)
	m.add_child(shade)
	var frame := VBoxContainer.new()
	frame.name = "RoomAskFrame"
	frame.add_theme_constant_override("separation", 0)
	frame.anchor_left = 0.5
	frame.anchor_right = 0.5
	frame.anchor_top = 0.5
	frame.anchor_bottom = 0.5
	frame.offset_left = -width * 0.5
	frame.offset_right = width * 0.5
	frame.grow_vertical = Control.GROW_DIRECTION_BOTH
	m.add_child(frame)
	var head := UI.popup_header(head_text, 26, 56.0)
	(head.get_node("Close") as Button).pressed.connect(shut.bind(lf))
	frame.add_child(head)
	var panel := UI.popup_body()
	frame.add_child(panel)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 12)
	panel.add_child(v)
	modal.set_meta("on_back", shut.bind(lf))
	m.modulate.a = 0.0
	m.create_tween().tween_property(m, "modulate:a", 1.0, 0.12)
	return v


## Closes the popup over the room's page (over). rebuild: the page is built afresh (what changed
## while the popup was open shows); false when what comes next builds it (OK's action, PROFILE).
static func shut(lf: LobbyFriends, rebuild := true) -> void:
	var modal := lf.lobby.dialogs.modal
	if modal == null or not is_instance_valid(modal):
		return
	var m := modal.get_node_or_null("RoomAsk")
	if m == null:
		return
	var was: Variant = m.get_meta("page_back", null)
	if was is Callable and (was as Callable).is_valid():
		modal.set_meta("on_back", was)
	else:
		modal.remove_meta("on_back")
	_drop(m)
	if rebuild:
		lf.open("room")


## (out of the tree at once, freed after: a popup may close from one of its own buttons)
static func _drop(n: Node) -> void:
	n.name = "RoomAskGone"
	n.get_parent().remove_child(n)
	n.queue_free()


## Whether a popup is open over the room's page (the page is then not built again under it).
static func asking(lf: LobbyFriends) -> bool:
	var modal := lf.lobby.dialogs.modal if lf.lobby and lf.lobby.dialogs else null
	return modal != null and is_instance_valid(modal) and modal.get_node_or_null("RoomAsk") != null


## A yes / no question over the room's page (over): CANCEL, X and back close it; OK closes it,
## then on_ok. Node names: ConfirmCancel, ConfirmOk (as the game's other questions).
static func ask(lf: LobbyFriends, head_text: String, text: String, ok_text: String, on_ok: Callable, danger := false) -> void:
	var v := over(lf, head_text)
	var t := UI.label(text, 20, UI.TEXT, "semi")
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(600, 0)
	v.add_child(t)
	v.add_child(UI.spacer(4))
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 12)
	v.add_child(row)
	var cancel := UI.button("CANCEL", 20, "light", Vector2(190, 56))
	cancel.name = "ConfirmCancel"
	cancel.pressed.connect(shut.bind(lf))
	row.add_child(cancel)
	var ok := UI.button(ok_text, 22, "danger" if danger else "primary", Vector2(210, 56))
	ok.name = "ConfirmOk"
	ok.pressed.connect(func() -> void:
		shut(lf, false)
		on_ok.call())
	row.add_child(ok)


## A message with one OK over the room's page (over). Node names: NoticeText, NoticeOk.
static func tell(lf: LobbyFriends, head_text: String, text: String) -> void:
	var v := over(lf, head_text)
	var t := UI.label(text, 21, UI.TEXT, "semi")
	t.name = "NoticeText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(600, 0)
	v.add_child(t)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	v.add_child(row)
	var ok := UI.button("OK", 22, "primary", Vector2(190, 56))
	ok.name = "NoticeOk"
	ok.pressed.connect(shut.bind(lf))
	row.add_child(ok)


## The action row: voice (speaker | mic), INVITE above START (or, for a player, the status there).
static func _action_row(lf: LobbyFriends, root: Control, cloud: Cloud, host: bool) -> void:
	var voice := HBoxContainer.new()
	voice.name = "RoomVoice"
	voice.add_theme_constant_override("separation", 6)
	voice.anchor_left = INFO_W
	voice.anchor_right = INFO_W
	voice.offset_left = 26
	voice.offset_right = 26 + 56 * 2 + 14
	voice.offset_top = 610
	voice.offset_bottom = 666
	root.add_child(voice)
	voice.add_child(_voice_glyph(lf, "speaker"))
	var div := ColorRect.new()
	div.color = Color(1, 1, 1, 0.3)
	div.custom_minimum_size = Vector2(1, 28)
	div.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	div.mouse_filter = Control.MOUSE_FILTER_IGNORE
	voice.add_child(div)
	voice.add_child(_voice_glyph(lf, "mic"))
	var inv := UI.button("INVITE", 18, "light", Vector2(210, UI.TOUCH_MIN))
	inv.name = "RoomInvite"
	inv.icon = UI.icon_texture("v_friend_add")
	inv.add_theme_constant_override("icon_max_width", 26)
	inv.add_theme_color_override("icon_normal_color", UI.INK)
	inv.add_theme_color_override("icon_pressed_color", UI.INK)
	inv.add_theme_color_override("icon_hover_color", UI.INK)
	inv.anchor_left = 1.0
	inv.anchor_right = 1.0
	inv.offset_left = -218
	inv.offset_right = -8
	inv.offset_top = PLAYERS_BOTTOM + 8.0
	inv.offset_bottom = PLAYERS_BOTTOM + 8.0 + UI.TOUCH_MIN
	inv.disabled = not cloud.in_room()
	inv.pressed.connect(lf.room_invite)
	root.add_child(inv)
	var st := status(cloud)
	if not host:
		var wait := Label.new()
		wait.name = "RoomWait"
		wait.text = String(st.text)
		wait.add_theme_font_override("font", UI.font("heavy"))
		wait.add_theme_font_size_override("font_size", 18)
		wait.add_theme_color_override("font_color", UI.ACCENT)
		wait.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		wait.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		wait.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		wait.add_theme_stylebox_override("normal", UI.chamfer(Color(0.05, 0.045, 0.055, 0.9), 10, 1, Color(UI.ACCENT, 0.5), 10.0, ["br"]))
		_corner(wait, 300.0, 78.0)
		root.add_child(wait)
		return
	var start := UI.button("START", 34, "primary", Vector2(300, 78))
	start.name = "RoomStart"
	var dim := UI.chamfer(DIM_START, 11, 0, Color.TRANSPARENT, 12.0, ["br"])
	dim.border_width_bottom = 3
	dim.border_color = DIM_START.darkened(0.3)
	start.add_theme_stylebox_override("disabled", dim)
	start.add_theme_color_override("font_disabled_color", Color(0, 0, 0, 0.55))
	start.disabled = not bool(st.ok)
	_corner(start, 300.0, 78.0)
	var go := func() -> void:
		var why := Game.cloud_service().room_start()
		if why != "":
			start_back(start, Game.cloud_service())     # (START again once the room is ready: G1)
			tell(lf, "CANNOT START", why)
			return
		start.disabled = true
		UI.set_caption(start, "STARTING")
		var said := root.find_child("RoomStatus", true, false) as Label
		if said:
			said.text = "STARTING..."
	start.pressed.connect(func() -> void:
		if paid_start_first(Game.cloud_service()):
			start_paid(lf, start, go)       # (a PAID room: the server takes its players and sides first)
		else:
			go.call())
	root.add_child(start)
	if not Server.room_paid(Game.cloud_service()).is_empty() and bool(paid_state(Game.cloud_service()).get("host", false)):
		var fee_note := UI.label(RoomCreate.HOST_FEE_LINE.replace(". ", ".\n"), 14, UI.ACCENT, "bold")   # (a sentence a line)
		fee_note.name = "RoomFeeWhen"
		fee_note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		fee_note.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
		fee_note.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		# between the voice glyphs and START, on START's middle: INVITE's row above stays clear
		_corner(fee_note, 0.0, 78.0)
		fee_note.anchor_left = INFO_W
		fee_note.offset_left = 26.0 + 56.0 * 2.0 + 14.0 + 16.0      # (RoomVoice's right end, a gap)
		fee_note.offset_right = -8.0 - 300.0 - 14.0                 # (START's left end, a gap)
		fee_note.mouse_filter = Control.MOUSE_FILTER_IGNORE
		root.add_child(fee_note)
	# dimmed, a tap says why (the same line as the players panel's head)
	var why_b := Button.new()
	why_b.name = "RoomStartWhy"
	why_b.flat = true
	why_b.focus_mode = Control.FOCUS_NONE
	why_b.visible = start.disabled
	UI.full_rect(why_b)
	for s in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		why_b.add_theme_stylebox_override(s, StyleBoxEmpty.new())
	why_b.pressed.connect(func() -> void:
		Audio.play("ui_click", -6.0)
		tell(lf, "NOT YET", String(status(Game.cloud_service()).text)))
	start.add_child(why_b)


## The room's PAID CUSTOM challenge as this phone knows it: {} for a free room, else {"fee", "size",
## "host" (this phone hosts it), "paid" (this phone's fee is paid), "card" (the server's CARD of the
## room, for a player whose fee is not paid: ServerApi.card_for by the room's ID and its host)}.
static func paid_state(cloud: Cloud) -> Dictionary:
	var p := Server.room_paid(cloud)
	if not p.is_empty():
		return {"fee": int(p.fee), "size": int(p.size), "host": String(p.role) == "host", "paid": true, "card": {}}
	if cloud.room_code != "" or not cloud.in_room():
		return {}
	var code := String(cloud.group.get("room", cloud.joining_code()))
	var c := Server.card_for(code, String(cloud.group.get("leader", "")))
	if c.is_empty():
		return {}
	return {"fee": int(c.fee), "size": int(c.size), "host": false, "paid": false, "card": c}


## The PAID parts: the PRIZE (diamonds) and ENTRY (coins) chip in the top bar (RoomPaid; shown while
## the room is a paid one, follow_status) and the host's INVITE ALL ONLINE (RoomInviteAll).
static func _paid_parts(lf: LobbyFriends, root: Control, cloud: Cloud, host: bool) -> void:
	var chip := Button.new()
	chip.name = "RoomPaid"
	chip.focus_mode = Control.FOCUS_NONE
	chip.position = Vector2(360, 6)
	chip.size = Vector2(300, 60)
	chip.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS     # (the prize's gem)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		chip.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	var ps := paid_state(cloud)
	chip.set_meta("state", str(ps))
	chip.visible = not ps.is_empty()
	chip.draw.connect(func() -> void:
		var now := paid_state(Game.cloud_service())
		if now.is_empty():
			return
		var sz := chip.size
		var pts := UI.chamfer_points(Rect2(Vector2.ZERO, sz), 10.0, ["br"])
		chip.draw_colored_polygon(pts, Color(0.06, 0.045, 0.02, 0.9))
		pts.append(pts[0])
		chip.draw_polyline(pts, Color(UI.ACCENT, 0.85), 1.5)
		PrizeBanner.draw_paid_icon(chip, Vector2(28, sz.y * 0.5 + 1.0), 38.0, PrizeBanner.glint_at(Time.get_ticks_msec(), PrizeBanner.GLINT_S))
		var fee := int(now.fee)
		LobbyCoins.draw_gem(chip, Vector2(61, 20), 7.5)
		HudDraw.text(chip, "PRIZE UP TO %d" % ServerApi.pool(fee, int(now.size)), Vector2(73, 20), 19, LobbyCoins.GEM_BLUE, 0, 0, "heavy")     # (before START: every place's fee at most)
		LobbyCoins.draw_coin(chip, Vector2(61, 43), 7.0)
		HudDraw.text(chip, "ENTRY %d" % fee, Vector2(73, 43), 16, UI.TEXT, 0, 0, "bold")
		if bool(now.paid):
			HudDraw.text(chip, "PAID", Vector2(sz.x - 14, sz.y * 0.5), 15, Color(0.6, 0.9, 0.55), 2, 0, "heavy")
		else:
			HudDraw.text(chip, "TAP TO PAY", Vector2(sz.x - 14, sz.y * 0.5), 15, UI.BAD.lightened(0.2), 2, 0, "heavy"))
	chip.pressed.connect(func() -> void:
		var now := paid_state(Game.cloud_service())
		if now.is_empty():
			return
		Audio.play("ui_click", -4.0)
		if not bool(now.paid):
			lf.pay_in_room(now.card as Dictionary)
		else:
			tell(lf, "PAID CHALLENGE", LobbyCoins.fee_text(int(now.fee))))
	PrizeBanner.glint_on(chip)
	root.add_child(chip)
	if not host:
		return
	var p := Server.room_paid(cloud)
	var done := bool(p.get("invited", false))
	var all := UI.button("INVITED" if done else "INVITE ALL ONLINE", 16, "dark", Vector2(250, UI.TOUCH_MIN))
	all.name = "RoomInviteAll"
	all.disabled = done
	all.anchor_left = 1.0
	all.anchor_right = 1.0
	all.offset_left = -218 - 12 - 250
	all.offset_right = -218 - 12
	all.offset_top = PLAYERS_BOTTOM + 8.0
	all.offset_bottom = PLAYERS_BOTTOM + 8.0 + UI.TOUCH_MIN
	all.visible = not ps.is_empty() and cloud.room_public
	all.pressed.connect(func() -> void:
		all.disabled = true
		UI.set_caption(all, "INVITING...")
		Server.invite_all(func(ok: bool, _data: Dictionary, err: String) -> void:
			if not is_instance_valid(all):
				return
			if ok or err == "invited":
				UI.set_caption(all, "INVITED")
				lf.note("EVERY PLAYER ONLINE GETS YOUR INVITE" if ok else ServerApi.err_text(err))
			else:
				all.disabled = false
				UI.set_caption(all, "INVITE ALL ONLINE")
				if err in ["maintenance", "off"]:
					tell(lf, ServerApi.CLOSED_TEXT, Server.refused_why(err, "paid"))     # (and why: the server's text)
				else:
					lf.note(ServerApi.err_text(err))))
	root.add_child(all)


## Whether the host's START in this room sends the PAID challenge's START to the server first
## (start_paid): before its first START (ServerApi.room_paid), and again when that START went but the
## match did not start (G1, ServerApi.room_paid_again: the server answers the same players again).
static func paid_start_first(cloud: Cloud) -> bool:
	return not Server.room_paid(cloud).is_empty() or not Server.room_paid_again(cloud).is_empty()


## A START that did not go (Cloud.room_start refused it): START as status() says now, its caption
## START again, so the host can tap it once the room is ready (G1: a PAID room's too).
static func start_back(start: Button, cloud: Cloud) -> void:
	start.disabled = not bool(status(cloud).ok)
	UI.set_caption(start, "START")
	var why_b := start.find_child("RoomStartWhy", false, false) as Control
	if why_b:
		why_b.visible = start.disabled


## The host's START in a PAID room (paid_state: its fee paid, the challenge not started): the room's
## seated players and their sides go to the game's server first (ServerApi.start_challenge); `go`
## (the match's start) runs only when it took them. Anything else says why over the page ("unpaid":
## the players who must pay or leave, by name; a maintenance or paid rooms switched off: NOT
## AVAILABLE RIGHT NOW and why).
static func start_paid(lf: LobbyFriends, start: Button, go: Callable) -> void:
	var cloud := Game.cloud_service()
	var members := cloud.group_members()
	start.disabled = true
	UI.set_caption(start, "STARTING")
	Server.start_challenge(ServerApi.roster_from(members, int(cloud.group.get("size", 1))), func(ok: bool, data: Dictionary, err: String) -> void:
		if not is_instance_valid(start):
			return
		if ok:
			go.call()
			return
		start.disabled = false
		UI.set_caption(start, "START")
		var why := Server.err_why(err, "paid")       # (a maintenance, paid rooms switched off: and why)
		if err == "coins":
			why = start_coins_text(int(Server.paid.get("fee", 0)))
		if err == "unpaid":
			why = "%s: %s. THEY PAY THE ENTRY FEE (THE ENTRY CHIP AT THE TOP OF THEIR ROOM) OR LEAVE THE ROOM." % [why,
				ServerApi.unpaid_names(data.get("ids", []), members)]
		if err == "state" and bool(Server.paid.get("started", false)):
			why = ServerApi.PAID_AGAIN_TEXT   # (G1: START again, and the players changed or its time is over)
		tell(lf, "CANNOT START", why))


## What START says when the host no longer has its own fee (402 "coins": the room stays open).
static func start_coins_text(fee: int) -> String:
	return "YOU NEED %d COINS TO START THIS MATCH: ADD COINS ON THE COINS PAGE, THEN START. THE ROOM STAYS OPEN." % fee


## Puts c in the page's bottom-right corner, w x h.
static func _corner(c: Control, w: float, h: float) -> void:
	c.anchor_left = 1.0
	c.anchor_right = 1.0
	c.anchor_top = 1.0
	c.anchor_bottom = 1.0
	c.offset_left = -w - 8.0
	c.offset_right = -8.0
	c.offset_top = -h - 8.0
	c.offset_bottom = -8.0


## A voice glyph (RoomSpeaker / RoomMic): a 56 px touch area; a tap opens our popup (OFF / ALL /
## GROUP); a slash through it = off; yellow while this phone talks (the mic).
static func _voice_glyph(lf: LobbyFriends, kind: String) -> Button:
	var b := Button.new()
	b.name = "RoomSpeaker" if kind == "speaker" else "RoomMic"
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(56, 56)
	for s in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(s, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var c := b.size * 0.5
		if kind == "speaker":
			var spk := NetVoice.speaker_mode()
			VoiceButtons.draw_speaker(b, c, 19.0, UI.TEXT, spk == NetVoice.OFF, spk == NetVoice.GROUP)
		else:
			var mic := NetVoice.mic_mode()
			VoiceButtons.draw_mic(b, c, 19.0, UI.ACCENT if NetVoice.speaking(NetVoice.ME) else UI.TEXT, mic == NetVoice.OFF, mic == NetVoice.GROUP))
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -6.0)
		var host := lf.lobby.dialogs.modal as Control
		if host == null or b.has_meta("popup"):
			return
		var pop := VoiceButtons.open_popup(host, kind, b.global_position + Vector2(b.size.x * 0.5, -10.0), false)
		b.set_meta("popup", true)
		pop.tree_exited.connect(func() -> void:
			if is_instance_valid(b):
				b.remove_meta("popup")))
	NetVoice.hub().changed.connect(b.queue_redraw)
	return b


## A square glyph button of ours (56 px touch area): "copy" (two sheets) or "chevron" (folds and
## unfolds, by its meta "open").
static func _glyph_button(n: String, kind: String) -> Button:
	var b := Button.new()
	b.name = n
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(UI.TOUCH_MIN, UI.TOUCH_MIN)
	for s in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(s, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var c := b.size * 0.5
		var ink := UI.ACCENT if b.is_pressed() else UI.TEXT
		if kind == "copy":
			b.draw_rect(Rect2(c + Vector2(-9, -12), Vector2(15, 19)), ink, false, 2.0)
			b.draw_rect(Rect2(c + Vector2(-4, -6), Vector2(15, 19)), Color(0.07, 0.06, 0.075))
			b.draw_rect(Rect2(c + Vector2(-4, -6), Vector2(15, 19)), ink, false, 2.0)
		else:
			var up := bool(b.get_meta("open", false))
			var d := -1.0 if up else 1.0
			b.draw_polyline(PackedVector2Array([c + Vector2(-11, -4 * d), c + Vector2(0, 5 * d), c + Vector2(11, -4 * d)]), UI.ACCENT, 3.0, true))
	for sig in ["button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	b.pressed.connect(func() -> void: Audio.play("ui_click", -6.0))
	return b


## A small speech bubble (the chat box's mark), ours.
static func _draw_bubble(ci: CanvasItem, c: Vector2, col: Color) -> void:
	ci.draw_rect(Rect2(c + Vector2(-13, -10), Vector2(26, 17)), col, false, 2.0)
	ci.draw_colored_polygon(PackedVector2Array([c + Vector2(-6, 7), c + Vector2(2, 7), c + Vector2(-8, 13)]), col)
	for i in 3:
		ci.draw_rect(Rect2(c + Vector2(-7 + i * 6, -3), Vector2(3, 3)), col)
