extends Node
## Banners and profile pictures, screenshot tour:
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_banners.gd
## PROFILE's NAME CARD with the longest name (14 W) on each banner after the first six (NEW_BANNERS)
## and a drawn picture: b_<banner>.png; then every banner as the rooms draw it (seats, strips, the
## room's player card; the longest name, the host's mark, a level) and every profile picture at the
## lists' 44 px: banner_seats.png. Checks: every banner and picture has its art and its name; the
## longest name shows whole on PROFILE's card and the room's player card, and inside its banner on
## every seat and strip (the narrow ones end it with an ellipsis). The online service is pointed at
## a local port nobody listens on (capture.sh). Returns the number of failed checks.

const LONGEST := "WWWWWWWWWWWWWW"
const NEW_BANNERS := ["night_alpha", "blood_moon", "thunderhead", "aurora", "overdrive", "champion"]

var _fails := 0
var _at: Node


func run(at: Node) -> int:
	_at = at
	if DisplayServer.get_name() == "headless":
		get_tree().root.size = Vector2i(1560, 720)
	var saved: Dictionary = Game.profile.duplicate(true)
	var lobby := await _wait_scene("Lobby", 30.0) as Lobby
	if lobby == null:
		_check(false, "the lobby opens")
		return _fails
	await _settle(1.0)
	_check(LONGEST.length() == Game.NAME_MAX, "the longest name is NAME_MAX letters")
	Game.profile.name = LONGEST
	Game.profile.xp = Game.XP_PER_LEVEL * 41 + Game.XP_PER_LEVEL / 3
	Game.profile.signature = "ALWAYS ONE MORE ROUND"
	var pics := Game.AVATAR_ART
	for i in NEW_BANNERS.size():
		var b := String(NEW_BANNERS[i])
		_check(b in Game.BANNERS and Login.banner_texture(b) != null and LobbyProfile.BANNER_NAMES.has(b), "the banner %s has its art and name" % b)
		Game.profile.banner = b
		Game.profile.avatar = String(pics[i % pics.size()])
		lobby.profile_ui.close()
		await _settle(0.3)
		lobby.profile_ui.open("namecard")
		await _settle(0.8)
		var layer := lobby.find_child("Profile", true, false) as Control
		var nm := layer.find_child("CardName", true, false) as Label if layer else null
		_check(nm != null and nm.text == LONGEST and _whole(nm), "%s: the card shows the longest name whole" % b)
		await _at.shot("b_%s" % b)
	lobby.profile_ui.close()
	await _settle(0.4)
	await _sheet(lobby)
	Game.profile = saved
	return _fails


## Every banner as the rooms draw it, the longest name on each: a room's seat (SlotPanel.SLOT_W x
## RoomPage.SEAT_H), the room page's own strip (340 x 60) and, for the new ones, the room's player
## card (640 x 72); every profile picture at the lists' 44 px. Over the lobby.
func _sheet(lobby: Lobby) -> void:
	var panel := ColorRect.new()
	panel.name = "BannerSheet"
	panel.color = Color(0.06, 0.06, 0.07)
	UI.full_rect(panel)
	lobby.ui.add_child(panel)
	var box := VBoxContainer.new()
	box.position = Vector2(20, 16)
	box.add_theme_constant_override("separation", 14)
	panel.add_child(box)
	var top := HBoxContainer.new()
	top.add_theme_constant_override("separation", 14)
	box.add_child(top)
	var ids := Game.avatar_ids()
	var n := Game.BANNERS.size()
	var half := ceili(n / 2.0)
	var rows: Array[PlayerBanner] = []
	for style: String in ["seat", "strip"]:
		for part in 2:
			var col := VBoxContainer.new()
			col.add_theme_constant_override("separation", 8)
			top.add_child(col)
			for i in range(part * half, mini(n, (part + 1) * half)):
				var info := _info(i, String(ids[i % ids.size()]), style)
				var row := PlayerBanner.make(info, SlotPanel.SLOT_W, RoomPage.SEAT_H) if style == "seat" \
					else PlayerBanner.make(info, 340.0, 60.0)
				col.add_child(row)
				rows.append(row)
	var grid := GridContainer.new()
	grid.columns = 3
	grid.add_theme_constant_override("h_separation", 8)
	grid.add_theme_constant_override("v_separation", 4)
	top.add_child(grid)
	for a: String in ids:
		var cell := VBoxContainer.new()
		cell.add_theme_constant_override("separation", 1)
		var av := Control.new()
		av.custom_minimum_size = Vector2(44, 44)
		av.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
		av.draw.connect(func() -> void:
			LobbyProfile.draw_avatar(av, a, Rect2(Vector2.ZERO, av.size))
			av.draw_rect(Rect2(Vector2.ZERO, av.size), Color(1, 1, 1, 0.7), false, 1.5))
		cell.add_child(av)
		cell.add_child(UI.label(LobbyProfile.avatar_name(a), 11, UI.TEXT_DIM, "bold"))
		grid.add_child(cell)
		_check(Login.avatar_texture(a) != null and LobbyProfile.avatar_name(a) != "", "the picture %s has its art and name" % a)
	var cards := GridContainer.new()
	cards.columns = 2
	cards.add_theme_constant_override("h_separation", 14)
	cards.add_theme_constant_override("v_separation", 8)
	box.add_child(cards)
	var wide: Array[PlayerBanner] = []
	for b: String in NEW_BANNERS:
		var i := Game.BANNERS.find(b)
		var card := PlayerBanner.make(_info(i, String(ids[i % ids.size()]), "strip"), 640.0, 72.0)
		cards.add_child(card)
		wide.append(card)
	await _settle(0.6)
	var named := true
	for row: PlayerBanner in rows + wide:
		var l := row.find_child("PlayerBannerName", true, false) as Label
		named = named and l != null and l.text == LONGEST and row.get_global_rect().encloses(l.get_global_rect())
	_check(named, "every seat and strip shows the name inside its banner")
	var whole := true
	for card: PlayerBanner in wide:
		whole = whole and _whole(card.find_child("PlayerBannerName", true, false) as Label)
	_check(whole, "the room's player card shows the longest name whole")
	await _at.shot("banner_seats")
	panel.queue_free()
	await _settle(0.2)


## A seat's or strip's info for banner i: the longest name, a picture, a level; the first is the
## host's, the second the player's own (the accent name) on a strip.
func _info(i: int, avatar: String, style: String) -> Dictionary:
	return {"id": ("tour-seat-%d" % i).sha256_text().left(32), "name": LONGEST, "avatar": avatar,
		"banner": String(Game.BANNERS[i]), "level": 37 + i, "host": i == 0, "style": style, "me": style == "strip" and i == 1}


## The label's text fits its width at its font size (nothing cut by the ellipsis).
func _whole(l: Label) -> bool:
	var fs := l.get_theme_font_size("font_size")
	return l.get_theme_font("font").get_string_size(l.text, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x <= l.size.x + 0.5


func _wait_scene(scene_name: String, timeout: float) -> Node:
	var t := 0.0
	while t < timeout:
		var s := get_tree().current_scene
		if s and s.name == scene_name:
			return s
		await _at.wait(0.2)
		t += 0.2
	return null


func _settle(sec: float) -> void:
	await _at.wait(sec)


func _check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
	_at.log_line(("ok   " if ok else "FAIL ") + what)
