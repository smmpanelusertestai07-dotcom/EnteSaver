class_name PlayerBanner
extends Control
## A player's BANNER: their name card's art (Game.BANNERS, LobbyProfile.banner_texture) filling the
## strip, darkened enough for white text, their profile picture (the DP: Login.avatar_texture) in a
## square at the left, their name and level. One component for every place a player shows as a
## banner on the CUSTOM ROOM pages (the room's top bar, its seats, the list and create pages' own
## strip); the lobby's own card is LobbyProfile's.
## make(info, w, h): info {"name", "avatar", "banner", "level" or "xp"} plus, optional:
##   "style"  "strip" (default: the DP, the name over a thin XP line, the level in a badge on the DP)
##            or "seat" (a room's place: the DP, the name centred, the level at the right end);
##   "me"     the name in yellow (this phone's player);
##   "host"   a small solid yellow triangle in the bottom-left corner (the room's host);
##   "id"     the player's id (SpeakingMark: the talking / muted mark at the right, seats only).
## A missing or unknown banner or picture shows the defaults (look()); a level of 0 or none (a card
## from before levels, an older phone's roster) shows no level.
## Node names: PlayerBanner (or the name the caller gives), PlayerBannerName (the name's Label),
## HostTag (the host's corner).

const DIM := Color(0, 0, 0, 0.5)          # over the whole art: white text reads on any banner
const SIDE_DIM := Color(0, 0, 0, 0.82)    # the left part, under the picture and the name, darker still

var info: Dictionary = {}
var _art: Texture2D


## The look of a player's info as the banner draws it: a known banner and picture (else the
## defaults), the name cleaned, the level 0 (unknown) or 1..Cloud.CARD_LEVEL_MAX, and the progress
## to the next level (0..1; -1 when no xp was given).
static func look(i: Dictionary) -> Dictionary:
	var banner := String(i.get("banner", "")) if typeof(i.get("banner")) == TYPE_STRING else ""
	var avatar := String(i.get("avatar", "")) if typeof(i.get("avatar")) == TYPE_STRING else ""
	var level := 0
	var progress := -1.0
	var xp: Variant = i.get("xp")
	if xp is int or xp is float:
		level = 1 + int(xp) / Game.XP_PER_LEVEL
		progress = float(int(xp) % Game.XP_PER_LEVEL) / float(Game.XP_PER_LEVEL)
	var lv: Variant = i.get("level")
	if lv is int or lv is float:
		level = int(lv)
	var who := Game.clean_name(String(i.get("name", ""))) if typeof(i.get("name")) == TYPE_STRING else ""
	return {"name": who if who != "" else "PLAYER",
		"banner": banner if banner in Game.BANNERS else String(Game.DEFAULT_PROFILE.banner),
		"avatar": avatar if avatar in Game.avatar_ids() else String(Game.DEFAULT_PROFILE.avatar),
		"level": clampi(level, 0, Cloud.CARD_LEVEL_MAX), "progress": progress}


## This phone's own player as banner info (the profile's name, picture, banner and xp).
static func mine() -> Dictionary:
	var p: Dictionary = Game.profile
	return {"name": String(p.get("name", "")), "avatar": String(p.get("avatar", "")), "banner": String(p.get("banner", "")),
		"xp": int(p.get("xp", 0)), "me": true}


## A room's player (Cloud.group_members: "lk" [picture, banner, level] as their phone said it,
## Cloud.look_from; [] from a phone before 1.12) as banner info for their seat.
static func from_member(m: Dictionary) -> Dictionary:
	var lk: Array = m.get("lk", []) if m.get("lk") is Array else []
	var i := {"name": String(m.get("name", "")), "id": String(m.get("id", "")), "me": bool(m.get("me", false)),
		"host": bool(m.get("leader", false)), "style": "seat"}
	if lk.size() == 3:
		i.avatar = lk[0]
		i.banner = lk[1]
		i.level = lk[2]
	return i


static func make(i: Dictionary, w: float, h: float) -> PlayerBanner:
	var b := PlayerBanner.new()
	b.name = "PlayerBanner"
	b.info = i
	b.custom_minimum_size = Vector2(w, h)
	b.size = Vector2(w, h)
	b.clip_contents = true
	b.mouse_filter = Control.MOUSE_FILTER_IGNORE
	b.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	b._build()
	return b


func _build() -> void:
	var lk := look(info)
	_art = LobbyProfile.banner_texture(String(lk.banner))
	var seat := String(info.get("style", "strip")) == "seat"
	var h := custom_minimum_size.y
	var pad := 4.0 if seat else 5.0
	var dp := h - pad * 2.0
	var nm := UI.label(String(lk.name), 20 if seat else 19, UI.ACCENT if bool(info.get("me", false)) else UI.TEXT, "heavy")
	nm.name = "PlayerBannerName"
	UI.outlined(nm, 3, Color(0, 0, 0, 0.55))
	UI.ellipsis(nm)
	nm.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	nm.mouse_filter = Control.MOUSE_FILTER_IGNORE
	if seat:
		# a room's place: the name centred between the picture and the level
		nm.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		nm.anchor_right = 1.0
		nm.anchor_bottom = 1.0
		nm.offset_left = pad + dp + 10.0
		nm.offset_right = -(64.0 if int(lk.level) > 0 else 30.0)
	else:
		nm.anchor_right = 1.0
		nm.offset_left = pad + dp + 12.0
		nm.offset_right = -10.0
		nm.offset_top = 2.0
		nm.offset_bottom = h - 14.0
	add_child(nm)
	if seat and String(info.get("id", "")) != "" and not NetVoice.is_muted(String(info.id)):
		var mark := VoiceButtons.SpeakingMark.new()      # (talking, as the voice channel's rows show it)
		mark.id = String(info.id)
		mark.custom_minimum_size = Vector2(18, 30)
		mark.size = Vector2(18, 30)
		mark.anchor_left = 1.0
		mark.anchor_right = 1.0
		mark.offset_left = -(84.0 if int(lk.level) > 0 else 26.0)
		mark.offset_right = mark.offset_left + 18.0
		mark.offset_top = (h - 30.0) * 0.5
		mark.offset_bottom = mark.offset_top + 30.0
		mark.mouse_filter = Control.MOUSE_FILTER_IGNORE
		add_child(mark)
	if bool(info.get("host", false)):
		add_child(host_corner(minf(h * 0.42, 22.0)))
	draw.connect(_paint.bind(lk, seat, pad, dp))


## The room's host mark (HostTag): a small solid yellow triangle filling the bottom-left corner of
## its parent, s px on a side; no word (the reference's seats carry no HOST badge).
static func host_corner(s: float) -> Control:
	var tag := Control.new()
	tag.name = "HostTag"
	tag.mouse_filter = Control.MOUSE_FILTER_IGNORE
	tag.anchor_top = 1.0
	tag.anchor_bottom = 1.0
	tag.offset_top = -s
	tag.offset_right = s
	tag.draw.connect(func() -> void:
		tag.draw_colored_polygon(PackedVector2Array([Vector2.ZERO, Vector2(s, s), Vector2(0, s)]), UI.ACCENT))
	return tag


func _paint(lk: Dictionary, seat: bool, pad: float, dp: float) -> void:
	var sz := size
	LobbyProfile.draw_cover(self, _art, Rect2(Vector2.ZERO, sz))
	draw_rect(Rect2(Vector2.ZERO, sz), DIM)
	var x1 := pad + dp + sz.x * 0.35
	draw_polygon(PackedVector2Array([Vector2.ZERO, Vector2(x1, 0), Vector2(x1, sz.y), Vector2(0, sz.y)]),
		PackedColorArray([SIDE_DIM, Color(0, 0, 0, 0.0), Color(0, 0, 0, 0.0), SIDE_DIM]))
	# the picture, framed
	var r := Rect2(pad, pad, dp, dp)
	draw_rect(r, Color(0.07, 0.07, 0.08, 0.95))
	LobbyProfile.draw_avatar(self, String(lk.avatar), r.grow(-2.0))
	draw_rect(r, Color(1, 1, 1, 0.5), false, 1.5)
	var level := int(lk.level)
	if seat:
		var id := String(info.get("id", ""))
		if id != "" and NetVoice.is_muted(id):
			# muted here: the speaker with its slash where the talking mark would be
			VoiceButtons.draw_speaker(self, Vector2(sz.x - (75.0 if level > 0 else 17.0), sz.y * 0.5), 11.0, Color(1, 1, 1, 0.75), true)
		if level > 0:
			HudDraw.text(self, str(level), Vector2(sz.x - 34.0, sz.y * 0.5 + 6.0), 15, UI.TEXT, 1, 0, "number")
			HudDraw.text(self, "LV", Vector2(sz.x - 34.0, sz.y * 0.5 - 10.0), 11, Color(1, 1, 1, 0.7), 1, 0, "bold")
	else:
		if level > 0:
			# the level in a small badge on the picture's foot
			var t := str(level)
			var tw := HudDraw.text_width(t, 13, "number") + 10.0
			var badge := Rect2(r.position.x + (r.size.x - tw) * 0.5, r.end.y - 15.0, tw, 15.0)
			draw_rect(badge, Color(0, 0, 0, 0.8))
			HudDraw.text(self, t, badge.get_center() + Vector2(0, 1), 13, UI.ACCENT, 1, 0, "number")
		var p := float(lk.progress)
		if p >= 0.0:
			var bx := pad + dp + 12.0
			var bar := Rect2(bx, sz.y - 12.0, maxf(sz.x - bx - 14.0, 10.0), 4.0)
			draw_rect(bar, Color(1, 1, 1, 0.2))
			draw_rect(Rect2(bar.position, Vector2(bar.size.x * clampf(p, 0.0, 1.0), bar.size.y)), UI.ACCENT)
