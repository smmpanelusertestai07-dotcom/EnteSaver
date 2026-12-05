class_name LobbyDialogs
extends RefCounted
## The lobby's popups: the popup frame they share (open_modal / close_modal, one at a time, in
## `modal`; back() is the header X and Android back: a popup's own way back, else close), the
## full pages' frame (open_page: FRIENDS, SELECT MODE, HOW TO PLAY from it), SELECT MODE (the mode
## page: the modes as picture cards and the other ways to play; the "?" on each card opens that
## mode's picture help, mode_help: scripts/mode_help.gd), the mode card's TEAM box (the team type:
## SOLO / DUO / SQUAD / DUEL, TRAINING GROUND's bot level, the group's rows), the player name
## editor with the first-start name prompt, a confirmation (confirm()), a message with one OK
## (notice()) and the "Quit the game?" dialog. The lobby makes it (Lobby.dialogs) and its parts open
## popups through it; everything is built under the lobby's UI layer. (HOW TO PLAY is in SETTINGS,
## and on SELECT MODE's bottom row: scripts/how_to_play.gd.)
## Node names: Modal (or QuitDialog) with its Frame (a page: PageBg, PageTitle, PageTabs, PageFoot,
## PageBody), Close, ModeTabs / ModeTab, ModeCards, Mode_<lonewolf|training> (ModeTitle, ModeArena,
## Help_<m> the "?" opening ModeHelp, DuelTick on LONE WOLF's), ModeWays with
## ModeWay_<rooms|local|training|help> (RoomsOpen on rooms), SizeBox (the mode card's TEAM box:
## SizeBoxPanel with GroupCodeRow / GroupCodeSwitch / TeamFillTick in LONE WOLF, TypeTiles with
## SizeTile_<1|2|4|duel>, LevelTiles with LevelTile_<EASY|NORMAL|HARD> in TRAINING GROUND), NameEdit,
## NameRandom, NamePreview, NameOk, ConfirmCancel, ConfirmOk, NoticeText, NoticeOk, QuitCancel,
## QuitConfirm. Markers: "name prompt" and "ui name_ok" (the emulator test taps OK there).

## A popup closed (also when another one replaces it): a challenge that waited shows then.
signal modal_closed

var lobby: Lobby
## The open popup (node "Modal", or "QuitDialog"); null when none is open.
var modal: Control


func _init(owner_lobby: Lobby) -> void:
	lobby = owner_lobby


# ---------------------------------------------------------------- the popup frame

## A popup in the reference look: the light header strip (dark caps title, hazard line, X on a
## dark tile), then the near-black body with a yellow corner mark. Returns the body column.
## top: the frame sits at the top of the screen, clear of the on-screen keyboard (text entry).
func open_modal(title: String, width := 980.0, top := false) -> VBoxContainer:
	close_modal()
	modal = Control.new()
	modal.name = "Modal"
	UI.full_rect(modal)
	modal.mouse_filter = Control.MOUSE_FILTER_STOP
	lobby.ui.add_child(modal)
	var shade := UI.blur_shade(0.72)         # the lobby blurred and darkened behind (plain at LOW)
	UI.full_rect(shade)
	modal.add_child(shade)
	var frame := VBoxContainer.new()
	frame.name = "Frame"
	frame.add_theme_constant_override("separation", 0)
	frame.anchor_left = 0.5
	frame.anchor_right = 0.5
	frame.anchor_top = 0.0 if top else 0.5
	frame.anchor_bottom = 0.0 if top else 0.5
	frame.offset_left = -width * 0.5
	frame.offset_right = width * 0.5
	frame.offset_top = 18.0 if top else 0.0
	frame.grow_vertical = Control.GROW_DIRECTION_END if top else Control.GROW_DIRECTION_BOTH
	modal.add_child(frame)
	var head := UI.popup_header(title, 26, 56.0)
	(head.get_node("Close") as Button).pressed.connect(back)
	frame.add_child(head)
	var panel := UI.popup_body()
	frame.add_child(panel)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 12)
	panel.add_child(v)
	modal.modulate.a = 0.0
	modal.create_tween().tween_property(modal, "modulate:a", 1.0, 0.15)
	return v


## A full page in the reference look (FRIENDS): the lobby hidden under the page's dark ramp, the
## title in caps at the top right beside the X box in the corner ("Close": back()), a column of
## boxed side tabs on the left (the returned "tabs" VBox, PAGE_TAB_W wide), a foot strip under it
## ("foot": light buttons such as BLOCKED) and the content column on the right ("body", node
## "PageBody"). One page or popup at a time, in `modal` like a popup.
## side_tabs false (SELECT MODE, HOW TO PLAY): no side tabs or foot strip, the body spans the page;
## with no title the body starts at the top (the page puts its own tab bar there).
const PAGE_TAB_W := 0.16
func open_page(title: String, side_tabs := true) -> Dictionary:
	close_modal()
	modal = Control.new()
	modal.name = "Modal"
	modal.set_meta("page", true)
	UI.full_rect(modal)
	modal.mouse_filter = Control.MOUSE_FILTER_STOP
	lobby.ui.add_child(modal)
	var bg := Control.new()
	bg.name = "PageBg"
	UI.full_rect(bg)
	bg.mouse_filter = Control.MOUSE_FILTER_IGNORE
	bg.draw.connect(func() -> void: UI.draw_page_bg(bg, bg.size))
	modal.add_child(bg)
	var inner := Control.new()
	UI.full_rect(inner)
	inner.mouse_filter = Control.MOUSE_FILTER_IGNORE
	modal.add_child(inner)
	UI.keep_clear_of_cutout(inner)
	var corner := UI.page_corner(inner, title, back)      # the X box and the title beside it
	var close := corner[0] as Button
	var t := corner[1] as Label
	var tabs := VBoxContainer.new()
	tabs.name = "PageTabs"
	tabs.add_theme_constant_override("separation", 6)
	tabs.anchor_right = PAGE_TAB_W
	tabs.offset_left = 8
	tabs.offset_top = 92
	tabs.offset_right = -6
	inner.add_child(tabs)
	var foot := VBoxContainer.new()
	foot.name = "PageFoot"
	foot.add_theme_constant_override("separation", 8)
	foot.anchor_top = 1.0
	foot.anchor_bottom = 1.0
	foot.anchor_right = PAGE_TAB_W
	foot.offset_left = 8
	foot.offset_right = -6
	foot.offset_bottom = -14
	foot.grow_vertical = Control.GROW_DIRECTION_BEGIN
	inner.add_child(foot)
	var body := VBoxContainer.new()
	body.name = "PageBody"
	body.add_theme_constant_override("separation", 10)
	body.anchor_left = PAGE_TAB_W
	body.anchor_right = 1.0
	body.anchor_bottom = 1.0
	body.offset_left = 18
	body.offset_right = -22
	body.offset_top = 76
	body.offset_bottom = -14
	inner.add_child(body)
	if not side_tabs:
		tabs.visible = false
		foot.visible = false
		body.anchor_left = 0.0
		body.offset_left = 22
		if title == "":
			body.offset_top = 4
	# the X last, so it is hit-tested before a body that reaches up beside it (no title)
	inner.move_child(close, -1)
	modal.modulate.a = 0.0
	modal.create_tween().tween_property(modal, "modulate:a", 1.0, 0.12)
	return {"tabs": tabs, "foot": foot, "body": body, "title": t}


func close_modal() -> void:
	if modal:
		modal.queue_free()
		modal = null
		DisplayServer.virtual_keyboard_hide()     # a text field in it may have opened the keyboard
		modal_closed.emit()


## The popup's X and Android back: its own way back when it set one (meta "on_back", a Callable:
## a player card goes back to the list it came from, a confirmation to what asked), else close.
func back() -> void:
	if modal == null:
		return
	var to: Variant = modal.get_meta("on_back") if modal.has_meta("on_back") else null
	if to is Callable and (to as Callable).is_valid():
		(to as Callable).call()
	else:
		close_modal()


## A yes / no question in a popup: CANCEL (and X, back) calls on_cancel, else just closes; the
## OK button (yellow, or red when `danger`) calls on_ok after closing.
func confirm(title: String, text: String, ok_text: String, on_ok: Callable, on_cancel := Callable(), danger := false) -> void:
	var v := open_modal(title, 680.0)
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
	row.add_child(cancel)
	var ok := UI.button(ok_text, 22, "danger" if danger else "primary", Vector2(210, 56))
	ok.name = "ConfirmOk"
	row.add_child(ok)
	if on_cancel.is_valid():
		modal.set_meta("on_back", on_cancel)
	cancel.pressed.connect(back)
	ok.pressed.connect(func() -> void:
		close_modal()
		on_ok.call())


## A message with one OK (X and back close it too): an online match that was called off, a
## challenge that never got going.
func notice(title: String, text: String) -> void:
	var v := open_modal(title, 680.0)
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
	ok.pressed.connect(close_modal)
	row.add_child(ok)


# ---------------------------------------------------------------- select mode (the mode page)

## SELECT MODE (the lobby's mode card opens it), laid out like the reference's mode page: a full
## page (open_page without side tabs: the X box top right, Android back closes it), one tab MODES
## at the top centre (ModeTabs / ModeTab: yellow caps over a yellow underline), the modes as big
## picture cards (ModeCards: Mode_<m> in MODE_ORDER, LONE WOLF first) and a bottom right row of
## four dark buttons with an icon and a caps label (ModeWays: ModeWay_rooms CUSTOM ROOM with its
## live count of open rooms, ModeWay_local PLAY WITHOUT INTERNET, ModeWay_training TRAINING: the
## target dummy at once, Lobby.start_practice; ModeWay_help HOW TO PLAY: a page whose X and back
## come back here). A card: the mode's art filling it, the name in white caps at its lower left
## (ModeTitle) over a short yellow bar, under them a dark box with the arena's name (ModeArena: our
## one arena, so no swap glyph), a "?" square in its bottom right corner (Help_<m>: the mode's
## picture help), and on LONE WOLF a DUEL tick box in its top left corner (DuelTick: the setting
## duel, the same as the TEAM box's DUEL tile; a tap picks LONE WOLF too and the page stays open);
## no chips, no numbers (the team type and the bot's level are on the TEAM box, the numbers in
## PROFILE). The current mode's card is framed yellow.
## A tap on a card picks that mode (kept as the setting "mode") and goes back to the lobby, whose
## mode card shows it. A group member gets a notice instead (the leader picks).
const MODE_ORDER := ["lonewolf", "training"]
const MODE_WAYS := [["rooms", "CUSTOM ROOM", "v_friends"], ["local", "PLAY WITHOUT INTERNET", "v_online"],
	["training", "TRAINING", "v_crosshair"], ["help", "HOW TO PLAY", "v_info"]]
## The one arena (both modes), as the mode page's arena box and the lobby's mode card show it (in
## light words, not caps, as the reference's map line).
const ARENA := "Cargo Cage"
## The mode page's bottom row: each button at least this big (the reference's ~170 x 44, as tall
## as our smallest touch target, UI.TOUCH_MIN).
const WAY_SIZE := Vector2(170, UI.TOUCH_MIN)


func select_mode() -> void:
	if LobbyTeam.is_member():
		# In a group the leader picks (Cloud.group's mode / size, shown on the mode card).
		var who := LobbyTeam.leader_name(LobbyTeam.members())
		notice("SELECT MODE", "%s picks the mode while you are in their group: %s %s. EXIT GROUP to pick your own." % [
			who if who != "" else "The leader", Game.mode_name(), type_name(Game.team_type())])
		return
	var page := open_page("", false)
	modal.set_meta("mode_page", true)
	modal.set_meta("rooms_live", true)       # (the room cards are listened to: the count on CUSTOM ROOM)
	var v: VBoxContainer = page.body
	v.add_child(_mode_tabs())
	var row := HBoxContainer.new()
	row.name = "ModeCards"
	row.size_flags_vertical = Control.SIZE_EXPAND_FILL
	row.add_theme_constant_override("separation", 14)
	v.add_child(row)
	for m: String in MODE_ORDER:
		row.add_child(_mode_choice(m))
	v.add_child(UI.spacer(6))
	var ways := HBoxContainer.new()
	ways.name = "ModeWays"
	ways.alignment = BoxContainer.ALIGNMENT_END
	ways.add_theme_constant_override("separation", 8)
	v.add_child(ways)
	for w: Array in MODE_WAYS:
		ways.add_child(_mode_way(String(w[0]), String(w[1]), String(w[2])))
	v.add_child(UI.spacer(4))
	# CUSTOM ROOM's count from the room cards already heard, at once (LobbyFriends keeps it live after
	# this, twice a second, only when the count changes).
	set_rooms_count(modal, int(NetRooms.hub().count().open) if Game.cloud and Game.cloud.status == "online" else 0)


## The mode page's tab bar (ModeTabs): one tab, MODES (ModeTab), yellow caps over a 3 px yellow
## underline, on a thin line across the top centre (the reference's tab bar, our one tab).
func _mode_tabs() -> Control:
	var bar := Control.new()
	bar.name = "ModeTabs"
	bar.custom_minimum_size = Vector2(0, 60)
	bar.mouse_filter = Control.MOUSE_FILTER_IGNORE
	bar.draw.connect(func() -> void:
		var s := bar.size
		var y := s.y - 1.0
		bar.draw_line(Vector2(s.x * 0.28, y), Vector2(s.x * 0.72, y), Color(1, 1, 1, 0.16), 1.0))
	var tab := UI.label("MODES", 28, UI.ACCENT, "heavy")
	tab.name = "ModeTab"
	tab.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	tab.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	tab.anchor_left = 0.5
	tab.anchor_right = 0.5
	tab.anchor_bottom = 1.0
	tab.offset_left = -130
	tab.offset_right = 130
	tab.offset_bottom = -4
	tab.draw.connect(func() -> void:
		var w := UI.font("heavy").get_string_size(tab.text, HORIZONTAL_ALIGNMENT_LEFT, -1, 28).x + 48.0
		tab.draw_rect(Rect2((tab.size.x - w) * 0.5, tab.size.y, w, 3), UI.ACCENT))
	bar.add_child(tab)
	return bar


## A button of the mode page's bottom row (ModeWay_<kind>): dark, an icon and a caps label, at
## least WAY_SIZE (wider when its words need it).
func _mode_way(kind: String, text: String, icon_name: String) -> Button:
	var b := UI.button(text, 17, "dark", WAY_SIZE)
	b.name = "ModeWay_" + kind
	b.icon = UI.icon_texture(icon_name)
	b.add_theme_constant_override("icon_max_width", 26)
	b.add_theme_constant_override("h_separation", 10)
	b.custom_minimum_size.x = maxf(WAY_SIZE.x, UI.font("bold").get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, 17).x + 76.0)
	b.pressed.connect(_on_way.bind(kind))
	return b


func _on_way(kind: String) -> void:
	if kind == "help":
		how_to_play()
	elif kind == "training":
		lobby.start_practice()
	else:
		lobby.friends.open(kind)


## The number of rooms with a free place on SELECT MODE's CUSTOM ROOM button (ModeWay_rooms): a
## yellow tag over its top right corner (RoomsOpen: "<n> OPEN"), none at 0. LobbyFriends keeps it
## live while the page is open.
static func set_rooms_count(page: Control, n: int) -> void:
	var b := page.find_child("ModeWay_rooms", true, false) as Button
	if b == null:
		return
	var tag := b.get_node_or_null(^"RoomsOpen") as Label
	if tag == null:
		tag = UI.label("", 14, UI.INK, "heavy")
		tag.name = "RoomsOpen"
		tag.mouse_filter = Control.MOUSE_FILTER_IGNORE
		tag.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		tag.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		tag.add_theme_stylebox_override("normal", UI.chamfer(UI.ACCENT, 6, 0, Color.TRANSPARENT, 8.0))
		tag.set_anchors_and_offsets_preset(Control.PRESET_TOP_RIGHT)
		tag.grow_horizontal = Control.GROW_DIRECTION_BEGIN
		tag.offset_top = -11
		tag.offset_bottom = 13
		tag.offset_right = -6
		tag.offset_left = -6
		b.add_child(tag)
	tag.text = "%d OPEN" % mini(n, 99) if n > 0 else ""
	tag.visible = n > 0
	if n > 0:
		tag.reset_size()


## HOW TO PLAY from the mode page: the help (HowToPlay.page()) as a full page; its X and Android
## back come back to SELECT MODE.
func how_to_play() -> void:
	var page := open_page("HOW TO PLAY", false)
	(page.body as VBoxContainer).add_child(HowToPlay.page())
	modal.set_meta("on_back", select_mode)


## One mode's card on the mode page (node Mode_<m>), in the reference's recipe: the art filling
## it, darkened towards its foot; the name (ModeTitle) at the lower left over a short yellow bar;
## the arena box (ModeArena) under them; the "?" square bottom right (Help_<m>); LONE WOLF's DUEL
## tick top left (DuelTick); a 3 px yellow frame on the current mode.
func _mode_choice(m: String) -> Button:
	var card := Button.new()
	card.name = "Mode_" + m
	card.focus_mode = Control.FOCUS_NONE
	card.custom_minimum_size = Vector2(360, 300)
	card.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	card.size_flags_vertical = Control.SIZE_EXPAND_FILL
	card.clip_contents = true
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		card.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	var title := UI.shadowed(UI.label(Game.mode_name(m), 42, UI.TEXT, "heavy"), Vector2(0, 3), Color(0, 0, 0, 0.7))
	title.name = "ModeTitle"
	title.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_LEFT)
	title.offset_left = 18
	title.offset_top = -112
	title.offset_bottom = -62
	title.mouse_filter = Control.MOUSE_FILTER_IGNORE
	card.add_child(title)
	var arena := UI.label(ARENA, 19, Color(0.9, 0.89, 0.92), "semi")
	arena.name = "ModeArena"
	arena.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_LEFT)
	arena.offset_left = 18
	arena.offset_top = -46
	arena.offset_bottom = -14
	arena.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	arena.mouse_filter = Control.MOUSE_FILTER_IGNORE
	card.add_child(arena)
	card.draw.connect(func() -> void:
		var s := card.size
		Lobby.draw_mode_art(card, m, Rect2(Vector2.ZERO, s))
		# the foot darkened under the words (the art stays bright above)
		var y0 := s.y * 0.45
		var clear := Color(0.03, 0.025, 0.04, 0.0)
		var dark := Color(0.03, 0.025, 0.04, 0.82)
		card.draw_polygon(PackedVector2Array([Vector2(0, y0), Vector2(s.x, y0), Vector2(s.x, s.y), Vector2(0, s.y)]),
			PackedColorArray([clear, clear, dark, dark]))
		# the short yellow bar under the name, the dark box behind the arena's name
		card.draw_rect(Rect2(20, s.y - 60, 34, 4), UI.ACCENT)
		var aw := UI.font("semi").get_string_size(ARENA, HORIZONTAL_ALIGNMENT_LEFT, -1, 19).x
		card.draw_rect(Rect2(0, s.y - 48, 18 + aw + 22, 36), Color(0.04, 0.035, 0.05, 0.78))
		if card.is_pressed():
			card.draw_rect(Rect2(Vector2.ZERO, s), Color(0, 0, 0, 0.15))
		if Game.mode == m:
			card.draw_rect(Rect2(Vector2(1.5, 1.5), s - Vector2(3, 3)), UI.ACCENT, false, 3.0)
		elif card.is_hovered() or card.is_pressed():
			card.draw_rect(Rect2(Vector2(1, 1), s - Vector2(2, 2)), Color(1, 1, 1, 0.6), false, 2.0)
		else:
			card.draw_rect(Rect2(Vector2(0.5, 0.5), s - Vector2(1, 1)), Color(1, 1, 1, 0.16), false, 1.0))
	for sig in ["mouse_entered", "mouse_exited", "button_down", "button_up"]:
		card.connect(sig, card.queue_redraw)
	card.add_child(_help_button(m))
	if m == "lonewolf":
		card.add_child(_duel_tick(card))
	card.pressed.connect(func() -> void:
		Audio.play("ui_select", -6.0)
		_pick(m))
	return card


## The "?" square in a mode card's bottom right corner (node Help_<m>): a dark square with a white
## "?" on a 56 px touch area; a tap opens the mode's picture help instead of picking it.
func _help_button(m: String) -> Button:
	var b := Button.new()
	b.name = "Help_" + m
	b.focus_mode = Control.FOCUS_NONE
	b.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_RIGHT)
	b.offset_left = -UI.TOUCH_MIN - 2.0
	b.offset_right = -2.0
	b.offset_top = -UI.TOUCH_MIN - 2.0
	b.offset_bottom = -2.0
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var hot := b.is_hovered() or b.is_pressed()
		var sq := Rect2(b.size - Vector2(44, 44), Vector2(34, 34))
		b.draw_rect(sq, Color(0.16, 0.15, 0.17, 0.92) if not hot else Color(UI.ACCENT, 0.9))
		b.draw_rect(sq, Color(1, 1, 1, 0.3), false, 1.0)
		HudDraw.text(b, "?", sq.get_center() + Vector2(0, 1), 24, UI.INK if hot else UI.TEXT, 1, 0, "heavy"))
	for sig in ["mouse_entered", "mouse_exited", "button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		mode_help(m))
	return b


## LONE WOLF's DUEL tick in its card's top left corner (DuelTick, a 56 px touch area): a tick box
## and the word DUEL on a dark strip; ticked = LONE WOLF's team type DUEL (the setting duel, as the
## TEAM box's DUEL tile; unticked = SOLO). A tap ticks or unticks it, picks LONE WOLF too (saved, the
## yellow frame moves to its card, the lobby's mode card and a group follow: from TRAINING GROUND
## SQUAD a tick is LONE WOLF DUEL, never TRAINING GROUND played 1 vs 1) and keeps the page open; a
## group member's tap does what a tap on the card does (_pick: the leader's choice stands).
func _duel_tick(card: Control) -> Button:
	var b := Button.new()
	b.name = "DuelTick"
	b.focus_mode = Control.FOCUS_NONE
	b.position = Vector2(0, 0)
	b.size = Vector2(150, UI.TOUCH_MIN)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var on := Game.duel and Game.team_size == 1
		b.draw_rect(Rect2(0, 6, 134, 40), Color(0.03, 0.025, 0.04, 0.72))
		var bx := Rect2(12, 15, 22, 22)
		if on:
			b.draw_rect(bx, UI.ACCENT)
			b.draw_polyline(PackedVector2Array([bx.position + Vector2(4, 11), bx.position + Vector2(9, 17), bx.position + Vector2(18, 5)]),
				UI.INK, 3.0, true)
		else:
			b.draw_rect(bx, Color(0, 0, 0, 0.4))
			b.draw_rect(bx, Color(1, 1, 1, 0.85 if b.is_pressed() else 0.65), false, 2.0)
		HudDraw.text(b, "DUEL", Vector2(44, 26), 19, UI.TEXT, 0, 0, "heavy"))
	b.button_down.connect(b.queue_redraw)
	b.button_up.connect(b.queue_redraw)
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		if LobbyTeam.is_member():
			_pick("lonewolf")
			return
		var to := not (Game.duel and Game.team_size == 1)
		Game.mode = "lonewolf"
		Game.set_team_type("duel" if to else "solo")
		Game.save_settings()
		lobby._refresh_mode()
		if LobbyTeam.in_group():
			Game.cloud_service().set_group_mode(Game.mode, Game.team_size, Game.duel)
		b.queue_redraw()
		for c: Node in card.get_parent().get_children():     # (the frame leaves the other card)
			(c as CanvasItem).queue_redraw())
	return b


## A mode's picture help (ModeHelp: its pages with dots, arrows and swipe) in a popup; its X and
## Android back go back to the mode page (SELECT MODE).
func mode_help(m: String) -> ModeHelp:
	var v := open_modal("%s · HOW IT PLAYS" % Game.mode_name(m), 980.0)
	var help := ModeHelp.new(m)
	v.add_child(help)
	modal.set_meta("on_back", select_mode)
	return help


## A mode picked on the mode page (a card) or with the TEAM box (a tile): kept (the setting "mode",
## saved with the team type and the bot's level), the mode page closes and the lobby's mode card
## follows; in a group the members' cards follow too.
func _pick(m: String) -> void:
	if LobbyTeam.is_member():
		close_modal()                   # (the leader's choice stands: Lobby.on_group_changed)
		lobby.on_group_changed()
		return
	Game.mode = m
	Game.save_settings()
	close_modal()
	lobby._refresh_mode()
	if LobbyTeam.in_group():
		Game.cloud_service().set_group_mode(Game.mode, Game.team_size, Game.duel)   # the members' cards follow


# ---------------------------------------------------------------- the TEAM box (the mode card's)

## The mode card's TEAM box, as the reference's (node SizeBox, open while not null; the panel
## SizeBoxPanel): the team-type icon at the card's right end (Lobby: SizeBoxButton) opens it just
## above the card and as wide as it. In LONE WOLF with online teams (the group's place,
## LobbyTeam.bar_shown) and not in a room, first the group's rows: the GROUP CODE row
## (LobbyTeam.code_row: the code and COPY; a member's only while the leader's JOIN BY CODE is on,
## else THE LEADER SHARES THE GROUP CODE), the tick JOIN BY CODE (GroupCodeSwitch: Cloud.set_code_join,
## the leader's or a solo's; a member sees the leader's read-only) and the tick FILL EMPTY PLACES
## (TeamFillTick, the leader's or a solo's: the setting team_fill, on by default; off, a DUO / SQUAD
## START never puts other players in the group's own team, so only a whole team starts, still
## searching for opponents: Lobby.fill_needed; the reference's auto-match). Then square tiles, our
## own figure icon over a caps label (SizeTile_<1|2|4|duel>): LONE WOLF SOLO | DUO | SQUAD | DUEL;
## TRAINING GROUND SOLO | DUO | SQUAD and under them the bot's level EASY | NORMAL | HARD
## (LevelTile_<EASY|NORMAL|HARD>); the chosen ones framed yellow with the tick corner. A tile picks
## at once (pick_type, pick_level: kept, the mode card and a group follow) and the box stays open
## on the new choice; a tap anywhere outside it, or Android back, closes it. A group member's box
## shows the leader's choice, greyed, and does nothing. Not during a search (the lobby hides the
## icon then and closes an open box: size_box_allowed).
var size_box: Control
const TILE_H := 88.0
const LEVEL_TILE_H := 58.0


## Whether the TEAM box may open now: not while searching (a member sees it read-only).
static func size_box_allowed(_member: bool, searching: bool) -> bool:
	return not searching


## The team types a mode's TEAM box offers, in its order (DUEL is LONE WOLF's only).
static func box_types(m: String) -> Array:
	return ["solo", "duo", "squad", "duel"] if m == "lonewolf" else ["solo", "duo", "squad"]


## A team type's word on its tile and in notices: SOLO, DUO, SQUAD, DUEL.
static func type_name(t: String) -> String:
	return String(Game.TEAM_TYPE_NAMES.get(t, "SOLO"))


## A tile's node name: SizeTile_<1|2|4> for the sizes, SizeTile_duel.
static func tile_node(t: String) -> String:
	for n: int in Game.SIZE_TYPES:
		if Game.SIZE_TYPES[n] == t:
			return "SizeTile_%d" % n
	return "SizeTile_" + t


## Whether the TEAM box shows the group's rows (code, JOIN BY CODE, FILL EMPTY PLACES): where the
## group lives (LONE WOLF with online teams, or already in a group), never in a custom room.
static func team_rows_shown(m: String, grouped: bool, in_room: bool, teams_online := Game.TEAMS_ONLINE) -> bool:
	return LobbyTeam.bar_shown(m, grouped, teams_online) and not in_room


func open_size_box(fade := true) -> void:
	close_size_box()
	if not size_box_allowed(LobbyTeam.is_member(), lobby.search_kind() != ""):
		return
	var card := lobby.mode_card
	var member := LobbyTeam.is_member()
	var cloud := Game.cloud_service()
	size_box = Control.new()
	size_box.name = "SizeBox"
	UI.full_rect(size_box)
	size_box.mouse_filter = Control.MOUSE_FILTER_STOP
	size_box.gui_input.connect(func(e: InputEvent) -> void:
		if (e is InputEventMouseButton and (e as InputEventMouseButton).pressed) \
				or (e is InputEventScreenTouch and (e as InputEventScreenTouch).pressed):
			close_size_box())
	lobby.ui.add_child(size_box)
	var panel := PanelContainer.new()
	panel.name = "SizeBoxPanel"
	var ps := UI.chamfer(Color(0.045, 0.04, 0.05, 0.95), 10, 1, Color(1, 1, 1, 0.12), 10.0, ["tl"])
	panel.add_theme_stylebox_override("panel", ps)
	panel.mouse_filter = Control.MOUSE_FILTER_STOP
	size_box.add_child(panel)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 4)
	panel.add_child(v)
	var m := Game.mode
	if team_rows_shown(m, LobbyTeam.in_group(), cloud.in_room()):
		var code := cloud.group_code()
		if code != "" and (not member or cloud.code_open()):
			v.add_child(lobby.team.code_row(code, not member))
		elif member:
			v.add_child(lobby.team.code_note())
		var join := _tick_row("JOIN BY CODE", cloud.code_open(), not member, func() -> void:
			cloud.set_code_join(not cloud.code_join))
		join.name = "GroupCodeSwitch"
		v.add_child(join)
		if not member:
			var fill := _tick_row("FILL EMPTY PLACES", bool(Game.settings.get("team_fill", true)), true, func() -> void:
				Game.settings.team_fill = not bool(Game.settings.get("team_fill", true))
				Game.save_settings())
			fill.name = "TeamFillTick"
			v.add_child(fill)
		v.add_child(UI.spacer(2))
	var row := HBoxContainer.new()
	row.name = "TypeTiles"
	row.add_theme_constant_override("separation", 6)
	v.add_child(row)
	var current := Game.team_type(m)
	for t: String in box_types(m):
		row.add_child(_type_tile(m, t, t == current, not member))
	if m == "training":
		var lv := HBoxContainer.new()
		lv.name = "LevelTiles"
		lv.add_theme_constant_override("separation", 6)
		v.add_child(lv)
		for i in Game.DIFFICULTY_NAMES.size():
			lv.add_child(_level_tile(i, not member))
	# Just above the mode card and as wide as it, its right edge on the card's.
	var r := card.get_global_rect()
	var w := r.size.x
	panel.size = Vector2(w, 0)
	panel.reset_size()
	panel.custom_minimum_size.x = w
	var h := panel.get_combined_minimum_size().y
	panel.position = Vector2(r.end.x - w, r.position.y - 6.0 - h)
	if fade:
		panel.modulate.a = 0.0
		panel.create_tween().tween_property(panel, "modulate:a", 1.0, 0.12)


func close_size_box() -> void:
	if size_box:
		size_box.queue_free()
		size_box = null
		if lobby.mode_card:
			var fig := lobby.mode_card.get_node_or_null(^"SizeBoxButton") as Control
			if fig:
				fig.queue_redraw()


## The open TEAM box follows the group (a member sees the leader's choice; the code's switch) and
## a tile's pick (it stays open on the new choice).
func refresh_size_box() -> void:
	if size_box != null and is_instance_valid(size_box):
		open_size_box(false)


## A tick row of the TEAM box: a yellow box with a tick when on, the words beside it; `on_tap`
## then the box redraws. Read-only (`may` false): greyed, a tap does nothing.
func _tick_row(text: String, on: bool, may: bool, on_tap: Callable) -> Button:
	var b := Button.new()
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(0, UI.TOUCH_MIN)
	b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	b.disabled = not may
	b.set_meta("on", on)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus", "disabled"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var sz := b.size
		var a := 1.0 if may else 0.5
		if b.is_pressed():
			b.draw_rect(Rect2(Vector2.ZERO, sz), Color(1, 1, 1, 0.08))
		var bx := Rect2(Vector2(8, sz.y * 0.5 - 12.0), Vector2(24, 24))
		if on:
			b.draw_rect(bx, Color(UI.ACCENT, a))
			b.draw_polyline(PackedVector2Array([bx.position + Vector2(5, 12), bx.position + Vector2(10, 18), bx.position + Vector2(19, 6)]),
				Color(UI.INK, a), 3.0, true)
		else:
			b.draw_rect(bx, Color(0, 0, 0, 0.5))
			b.draw_rect(bx, Color(1, 1, 1, 0.5 * a), false, 2.0)
		HudDraw.text(b, text, Vector2(44, sz.y * 0.5), 17, Color(UI.TEXT, a), 0, 0, "bold"))
	for sig in ["button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		on_tap.call()
		refresh_size_box())
	return b


## The look the TEAM box's tiles share: a dark square, the chosen one framed yellow with the tick
## corner; `a` dims a member's read-only tiles.
static func _draw_tile(b: Button, lit: bool, a: float) -> void:
	var sz := b.size
	b.draw_rect(Rect2(Vector2.ZERO, sz), Color(1, 1, 1, 0.12 * a) if b.is_pressed() else Color(0.09, 0.085, 0.1, 0.9 * a))
	if lit:
		b.draw_rect(Rect2(Vector2(1.5, 1.5), sz - Vector2(3, 3)), Color(UI.ACCENT, a), false, 3.0)
		UI.draw_tick_corner(b, sz, 24.0)
	else:
		b.draw_rect(Rect2(Vector2(0.5, 0.5), sz - Vector2(1, 1)), Color(1, 1, 1, 0.16 * a), false, 1.0)


## One team-type tile of the TEAM box (SizeTile_<1|2|4|duel>): its figure icon (v_team_<t>) over
## its caps word, the chosen one framed yellow. `may` false (a group member): shown only.
func _type_tile(m: String, t: String, lit: bool, may := true) -> Button:
	var b := Button.new()
	b.name = tile_node(t)
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(0, TILE_H)
	b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	b.disabled = not may
	b.set_meta("on", lit)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus", "disabled"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var a := 1.0 if may else 0.5
		_draw_tile(b, lit, a)
		var sz := b.size
		HudDraw.icon(b, HudDraw.tex("v_team_" + t), Vector2(sz.x * 0.5, sz.y * 0.38), Vector2(44, 44), Color(1, 1, 1, 0.95 * a))
		HudDraw.text(b, type_name(t), Vector2(sz.x * 0.5, sz.y * 0.8), 17, Color(UI.TEXT, a), 1, 0, "heavy"))
	for sig in ["mouse_entered", "mouse_exited", "button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	b.pressed.connect(func() -> void:
		Audio.play("ui_select", -6.0)
		pick_type(m, t)
		refresh_size_box())
	return b


## One bot-level tile of TRAINING GROUND's TEAM box (LevelTile_<EASY|NORMAL|HARD>): the word over
## one to three pips, the chosen level framed yellow.
func _level_tile(idx: int, may := true) -> Button:
	var word := String(Game.DIFFICULTY_NAMES[idx])
	var lit := idx == clampi(int(Game.settings.difficulty), 0, Game.DIFFICULTY_NAMES.size() - 1)
	var b := Button.new()
	b.name = "LevelTile_" + word
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(0, LEVEL_TILE_H)
	b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	b.disabled = not may
	b.set_meta("on", lit)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus", "disabled"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var a := 1.0 if may else 0.5
		_draw_tile(b, lit, a)
		var sz := b.size
		HudDraw.text(b, word, Vector2(sz.x * 0.5, sz.y * 0.4), 17, Color(UI.TEXT, a), 1, 0, "heavy")
		for i in 3:
			var c := Vector2(sz.x * 0.5 + (i - 1) * 14.0, sz.y * 0.74)
			var pip := PackedVector2Array([c + Vector2(0, -5), c + Vector2(5, 0), c + Vector2(0, 5), c + Vector2(-5, 0)])
			b.draw_colored_polygon(pip, Color(UI.ACCENT, a) if i <= idx else Color(1, 1, 1, 0.22 * a)))
	for sig in ["mouse_entered", "mouse_exited", "button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	b.pressed.connect(func() -> void:
		Audio.play("ui_select", -6.0)
		pick_level(idx)
		refresh_size_box())
	return b


## A team type picked with a mode (the TEAM box's tiles; pick_size for a size): the type (Game.
## set_team_type: its size, DUEL's flag), then the mode as a tap on its card (_pick: kept, the
## lobby's card and a group follow). DUEL is LONE WOLF's only.
func pick_type(m: String, t: String) -> void:
	if not t in box_types(m):
		return
	if LobbyTeam.is_member():
		return
	Game.set_team_type(t)
	_pick(m)


## A team size picked with a mode (SOLO 1, DUO 2, SQUAD 4): pick_type with its type.
func pick_size(m: String, n: int) -> void:
	if n in Game.TEAM_SIZES:
		pick_type(m, String(Game.SIZE_TYPES[n]))


## TRAINING GROUND's bot level picked on its TEAM box (the setting difficulty): kept, the mode card
## follows.
func pick_level(idx: int) -> void:
	if LobbyTeam.is_member() or idx < 0 or idx >= Game.DIFFICULTY_NAMES.size():
		return
	Game.settings.difficulty = idx
	_pick("training")


# ---------------------------------------------------------------- player name

## The name editor. first: asked once at start (new installs and ones from before this prompt):
## type a name or roll a random one; closing it keeps the current name.
func edit_name(first := false) -> void:
	var v := open_modal("CHOOSE YOUR NAME" if first else "PLAYER NAME", 640.0, true)
	v.add_child(UI.label("Type a name or tap RANDOM. Up to 14 letters or digits; shown in matches.", 16, UI.TEXT_DIM, "semi"))
	var line := HBoxContainer.new()
	line.add_theme_constant_override("separation", 10)
	var le := LineEdit.new()
	le.name = "NameEdit"
	le.text = String(Game.profile.name)
	le.max_length = 14
	le.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	le.custom_minimum_size = Vector2(0, 56)
	le.virtual_keyboard_enabled = true
	le.virtual_keyboard_show_on_focus = true
	le.virtual_keyboard_type = LineEdit.KEYBOARD_TYPE_DEFAULT
	le.select_all_on_focus = first
	le.add_theme_font_override("font", UI.font("bold"))
	le.add_theme_font_size_override("font_size", 26)
	le.add_theme_stylebox_override("normal", UI.chamfer(Color(0, 0, 0, 0.5), 8, 1, Color(1, 1, 1, 0.25), 14.0, ["br"]))
	le.add_theme_stylebox_override("focus", UI.chamfer(Color(0, 0, 0, 0.5), 8, 2, UI.ACCENT, 14.0, ["br"]))
	le.add_theme_color_override("font_color", UI.TEXT)
	le.add_theme_color_override("caret_color", UI.ACCENT)
	line.add_child(le)
	var dice := UI.button("RANDOM", 20, "light", Vector2(150, 56))
	dice.name = "NameRandom"
	dice.pressed.connect(func() -> void:
		le.text = Game.random_name()
		le.caret_column = le.text.length()
		Audio.play("ui_click", -4.0))
	line.add_child(dice)
	v.add_child(line)
	# What other players will see, as it is typed (accents become plain letters, other scripts
	# and symbols are left out, Game.clean_name).
	var preview := UI.label("", 18, UI.TEXT_DIM, "bold")
	preview.name = "NamePreview"
	v.add_child(preview)
	var show_preview := func(t: String) -> void:
		var shown := Game.clean_name(t)
		preview.text = "SHOWN AS:  " + shown if shown != "" else "USE LETTERS A-Z OR DIGITS: NOTHING HERE CAN BE SHOWN"
		preview.add_theme_color_override("font_color", UI.TEXT_DIM if shown != "" else UI.BAD)
	le.text_changed.connect(show_preview)
	show_preview.call(le.text)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 12)
	var cancel := UI.button("KEEP" if first else "CANCEL", 20, "light", Vector2(170, 56))
	var keep := func() -> void:
		if first:
			Game.profile.name_set = true
			Game.save_profile()
		close_modal()
	cancel.pressed.connect(keep)
	var ok := UI.button("OK", 22, "primary", Vector2(170, 56))
	ok.name = "NameOk"
	var apply := func() -> void:
		var n := Game.clean_name(le.text)
		if n == "":
			show_preview.call(le.text)     # nothing that can be shown: the editor stays open and says so
			return
		Game.profile.name = n
		lobby._name_label.text = n
		Game.profile.name_set = true
		Game.save_profile()
		close_modal()
	ok.pressed.connect(apply)
	le.text_submitted.connect(func(_t: String) -> void: apply.call())
	row.add_child(cancel)
	row.add_child(ok)
	v.add_child(row)
	# The two calls below come after this frame / 0.2 s, when the lobby may be gone already (a
	# test or a quick START leaves it at once): they carry the controls' ids, not the controls,
	# and are dropped with this object.
	if first:
		var x := modal.find_child("Close", true, false) as Button
		if x:
			x.pressed.connect(keep)
		lobby.get_tree().process_frame.connect(_mark_name_prompt.bind(ok.get_instance_id()), CONNECT_ONE_SHOT | CONNECT_DEFERRED)
	# Focus once the dialog is up: the keyboard then opens under it, with the field in view.
	lobby.get_tree().create_timer(0.2).timeout.connect(_focus_name_field.bind(le.get_instance_id()))


## Where the first-start prompt's OK is, once it is laid out (the emulator test taps it).
func _mark_name_prompt(ok_id: int) -> void:
	var ok := instance_from_id(ok_id) as Control
	if ok and ok.is_inside_tree():
		Game.mark("name prompt")
		Game.mark_ui("name_ok", ok, ok.size / 2.0)


func _focus_name_field(field_id: int) -> void:
	var le := instance_from_id(field_id) as LineEdit
	if le and le.is_inside_tree():
		le.grab_focus()
		le.caret_column = le.text.length()


# ---------------------------------------------------------------- quit

## "QUIT THE GAME?" in the normal popup frame, as every other question (quit_popup). QUIT first
## calls off a PAID CUSTOM room not started yet (ServerApi.leave_then: every fee back).
func confirm_quit() -> void:
	close_modal()
	modal = quit_popup(lobby.ui, close_modal, func() -> void:
		var tree := lobby.get_tree()
		quit_steps(Game.cloud, func() -> void: tree.quit()),
		"Your name, outfits, settings and progress stay saved on this phone.")


## What QUIT does: the lobby's signed "bye" first (Cloud.say_goodbye: the others take this phone off
## their lists at once, not PEER_TIMEOUT_MS later), the paid challenge left (ServerApi.leave_then),
## then `quit`.
static func quit_steps(cloud: Cloud, quit: Callable) -> void:
	if cloud != null:
		cloud.say_goodbye()
	Server.leave_then(quit)


## The quit question as the normal popup (the light header with its X, the dark body, CANCEL and
## QUIT), on `parent`; the lobby's and the login's. Node names: QuitDialog, QuitCancel, QuitConfirm.
static func quit_popup(parent: Node, on_cancel: Callable, on_quit: Callable, text: String) -> Control:
	var m := Control.new()
	m.name = "QuitDialog"
	UI.full_rect(m)
	m.mouse_filter = Control.MOUSE_FILTER_STOP
	parent.add_child(m)
	var shade := UI.blur_shade(0.72)
	UI.full_rect(shade)
	m.add_child(shade)
	var frame := VBoxContainer.new()
	frame.name = "Frame"
	frame.add_theme_constant_override("separation", 0)
	frame.anchor_left = 0.5
	frame.anchor_right = 0.5
	frame.anchor_top = 0.5
	frame.anchor_bottom = 0.5
	frame.offset_left = -340
	frame.offset_right = 340
	frame.grow_vertical = Control.GROW_DIRECTION_BOTH
	m.add_child(frame)
	var head := UI.popup_header("QUIT THE GAME?", 26, 56.0)
	(head.get_node("Close") as Button).pressed.connect(on_cancel)
	frame.add_child(head)
	var panel := UI.popup_body()
	frame.add_child(panel)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 12)
	panel.add_child(v)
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
	cancel.name = "QuitCancel"
	cancel.pressed.connect(on_cancel)
	row.add_child(cancel)
	var quit := UI.button("QUIT", 22, "primary", Vector2(210, 56))
	quit.name = "QuitConfirm"
	quit.pressed.connect(on_quit)
	row.add_child(quit)
	m.modulate.a = 0.0
	m.create_tween().tween_property(m, "modulate:a", 1.0, 0.12)
	return m
