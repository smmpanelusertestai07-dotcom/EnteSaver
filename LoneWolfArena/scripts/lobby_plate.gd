class_name LobbyPlate
extends Control
## A small name plate under a character in the lobby. It is a 2D control on the lobby's UI layer,
## placed every frame where the character's feet are on screen (`anchor`: the model, unprojected by
## the lobby's camera; Lobby._place_plates lifts a plate that would overlap another or the mode
## card), as wide as its name needs, so it stays small and sharp at every screen size and never
## floats over the skyline. Two looks:
##  - ALONE (the hero on the hexagonal podium): a dark chamfered box with the level square, a yellow
##    flag for a group's leader, the name (18 px heavy) and, in a group, a leave glyph at its right
##    end. Since 1.14 the hero's own plate is not shown alone (`place`): nothing sits on the hero in
##    the solo view (the owner's concept; the TEAM panel keeps EXIT / DISBAND, a room's page LEAVE).
##  - THE LINE-UP (`lineup`, set by the lobby while the group's row stands): the plate sits on the
##    front rim of its character's round platform (LINEUP_FRONT of the way from the feet to the rim)
##    and reads, as the owner's concept: a status box (a gold CROWN for the group's leader, a white
##    TICK for every other member: in the group, ready for the leader's START), a divider, the name
##    (the player's own in yellow, a little larger), and at the right end the player's leave glyph
##    or a member's MIC (lit yellow while that member speaks, slashed red while muted here: NetVoice),
##    with a thin underline in the platform's ring colour (`ring`). The player's own plate leaves
##    room on its right for the voice pill, which the lobby puts beside it (Lobby.pill_place).
## On this player's own plate in a group the leave glyph asks EXIT GROUP / DISBAND GROUP (LobbyTeam's
## own confirm). Hidden while the wardrobe, PROFILE, SETTINGS or a popup is open (not the team-size
## box), and while its character is off screen. Node names: HeroPlate, MemberPlate_<n>; the leave
## glyph's rect is `leave_rect()`.

const SIZE := Vector2(172, 30)
const LIFT := 0.12                 # the point unprojected: this high over the anchor (model units)
const HERO_RISE := 22.0 + 4.0 + 15.0   # the hero's plate: half the voice pill + a gap + half a plate higher
const LEAVE_W := 30.0
## The line-up's plates: height and widest width (a member's; the player's own a little larger),
## the mic's end, where between the feet (0) and the platform's front rim (1) the plate's middle sits,
## and the gap to the voice pill beside the player's own.
const ROW := Vector2(206, 32)
const ROW_HERO := Vector2(232, 36)
const MIC_W := 30.0
const LINEUP_FRONT := 0.55
const PILL_GAP := 6.0
const CROWN := Color(1.0, 0.78, 0.16)

var lobby: Node                    # the Lobby (camera, wardrobe, dialogs, profile_ui, team)
var anchor: Node3D                 # the character the plate follows
var hero := false                  # this player's own plate (above the voice pill)
var player_name := ""
var level := 0
var leader := false
var can_leave := false             # this player's plate in a group: the leave glyph
var lineup := false:               # the line-up's look and place (set by the lobby every frame)
	set(v):
		if v != lineup:
			lineup = v
			_fit()
			queue_redraw()
var member_id := ""                # a member's id in the line-up: its mic state (NetVoice)
var ring := Color.WHITE            # the line-up: its platform's ring colour (the underline)
var platform_r := 0.5              # the line-up: its platform's radius (the plate sits on its rim)
var _speaking := false
var _muted := false


static func make(l: Node, follow: Node3D, own: bool) -> LobbyPlate:
	var p := LobbyPlate.new()
	p.lobby = l
	p.anchor = follow
	p.hero = own
	p.size = SIZE
	p.mouse_filter = Control.MOUSE_FILTER_IGNORE
	return p


## What the plate shows; redrawn only when something changed.
func show_member(n: String, lv: int, is_leader: bool, leave: bool) -> void:
	if n == player_name and lv == level and is_leader == leader and leave == can_leave:
		return
	player_name = n
	level = lv
	leader = is_leader
	can_leave = leave
	mouse_filter = Control.MOUSE_FILTER_STOP if leave else Control.MOUSE_FILTER_IGNORE
	_fit()
	queue_redraw()


## The leave glyph's place on the plate (local coordinates).
func leave_rect() -> Rect2:
	return Rect2(size.x - LEAVE_W, 0.0, LEAVE_W, size.y)


## Whether the lobby has a window open over the podium (the plates step aside).
static func covered(l: Node) -> bool:
	if l == null:
		return true
	if l.get("wardrobe") != null:
		return true
	var prof: Variant = l.get("profile_ui")
	if prof != null and (prof as Object).get("layer") != null:
		return true
	var dialogs: Variant = l.get("dialogs")
	if dialogs != null and (dialogs as Object).get("modal") != null:
		return true                  # (the small team-size box leaves them, as the reference does)
	return l.call("_find_settings") != null


## The line-up: where a plate of size `sz` goes for a character standing at `feet` on a platform
## of radius `r` (its top-left on screen): centred under the feet, LINEUP_FRONT of the way to the
## platform's front rim; the player's own (`own`) half the voice pill and its gap further left, so
## the two sit side by side under the hero.
static func lineup_at(cam: Camera3D, feet: Vector3, r: float, sz: Vector2, own: bool) -> Vector2:
	var a := cam.unproject_position(feet)
	var b := cam.unproject_position(feet + Vector3(0.0, 0.0, r))
	var c := Vector2(a.x, lerpf(a.y, b.y, LINEUP_FRONT))
	if own:
		c.x -= (VoiceButtons.PILL.x + PILL_GAP) * 0.5
	return c - sz * 0.5


## Where the plate wants to be this frame (Lobby._place_plates moves plates that would overlap
## another plate or the mode card); false when it is hidden (the hero's own outside the line-up).
## A member's mic is polled here (a redraw only when it changed).
func place() -> bool:
	var cam := lobby.get("camera") as Camera3D if lobby else null
	var on := cam != null and anchor != null and is_instance_valid(anchor) and anchor.is_visible_in_tree() \
		and player_name != "" and not covered(lobby) and (lineup or not hero)
	if on:
		var p := anchor.global_position + Vector3(0, LIFT, 0)
		if cam.is_position_behind(p):
			on = false
		else:
			var at: Vector2
			if lineup:
				at = lineup_at(cam, anchor.global_position, platform_r, size, hero)
			else:
				at = cam.unproject_position(p) - size * 0.5
				if hero:
					at.y -= HERO_RISE
			var vs := get_viewport_rect().size
			on = at.x > -size.x * 0.5 and at.x < vs.x - size.x * 0.5
			at.x = clampf(at.x, 8.0, vs.x - size.x - 8.0)
			# (alone the voice pill goes under the plate; in the line-up it stands beside it)
			at.y = clampf(at.y, 80.0, vs.y - 92.0 - size.y - (0.0 if lineup else 50.0))
			global_position = at.round()
	visible = on
	if on and lineup and member_id != "":
		var talking := NetVoice.speaking(member_id)
		var muted := NetVoice.is_muted(member_id)
		if talking != _speaking or muted != _muted:
			_speaking = talking
			_muted = muted
			queue_redraw()
	return on


## The plate's size for its name: alone the level square, the flag, the name and the glyph; in
## the line-up the status box, the name and the glyph or the mic.
func _fit() -> void:
	size = fit_size(lineup)


## The plate's size in a look (`row`: the line-up's), whatever it shows now.
func fit_size(row: bool) -> Vector2:
	if row:
		var box := ROW_HERO if hero else ROW
		var w := 3.0 + (box.y - 6.0) + 9.0 + HudDraw.text_width(player_name, 20 if hero else 18, "heavy") + 8.0 \
			+ (LEAVE_W if can_leave else (MIC_W if member_id != "" else 4.0)) + 4.0
		return Vector2(clampf(ceilf(w), 120.0, box.x), box.y)
	var w2 := 3.0 + (SIZE.y - 6.0) + 6.0 + (20.0 if leader else 0.0) + HudDraw.text_width(player_name, 18, "heavy") \
		+ (LEAVE_W if can_leave else 8.0) + 6.0
	return Vector2(clampf(ceilf(w2), 96.0, SIZE.x), SIZE.y)


func _name_px() -> int:
	return 20 if hero and lineup else 18


func _draw() -> void:
	if lineup:
		_draw_row()
		return
	var r := Rect2(Vector2.ZERO, size)
	draw_colored_polygon(UI.chamfer_points(r, 7.0, ["tl", "br"]), Color(0.03, 0.03, 0.035, 0.78))
	# the level square
	var sq := Rect2(3, 3, SIZE.y - 6.0, SIZE.y - 6.0)
	draw_rect(sq, Color(0.13, 0.12, 0.15))
	draw_rect(sq, Color(UI.ACCENT, 0.55), false, 1.0)
	HudDraw.text(self, str(level) if level > 0 else "-", sq.get_center(), 14, UI.ACCENT, 1, 0, "heavy")
	var x := sq.end.x + 6.0
	if leader:
		LobbyTeam.draw_flag(self, Vector2(x + 8.0, SIZE.y * 0.5), 16.0, UI.ACCENT)
		x += 20.0
	_draw_name(x, size.x - x - (LEAVE_W if can_leave else 8.0) - 2.0, 18, UI.ACCENT if hero else UI.TEXT)
	if can_leave:
		_draw_leave(leave_rect())


## The line-up's plate: the status box (crown / tick), a divider, the name, the leave glyph or the
## mic, the ring colour's underline.
func _draw_row() -> void:
	var r := Rect2(Vector2.ZERO, size)
	var pts := UI.chamfer_points(r, 8.0, ["tl", "br"])
	draw_colored_polygon(pts, Color(0.025, 0.025, 0.035, 0.82))
	var edge := pts.duplicate()
	edge.append(pts[0])
	draw_polyline(edge, Color(1, 1, 1, 0.16), 1.0, true)
	draw_line(Vector2(10.0, size.y - 1.5), Vector2(size.x - 10.0, size.y - 1.5), Color(ring, 0.95), 2.0)
	var box := Rect2(3, 3, size.y - 6.0, size.y - 6.0)
	draw_rect(box, Color(0.1, 0.095, 0.12, 0.95))
	if leader:
		draw_crown(self, box.get_center() + Vector2(0, 1), box.size.x * 0.66, CROWN)
	else:
		draw_tick(self, box.get_center(), box.size.x * 0.56, UI.TEXT)
	draw_line(Vector2(box.end.x + 4.0, 7.0), Vector2(box.end.x + 4.0, size.y - 7.0), Color(1, 1, 1, 0.28), 1.0)
	var x := box.end.x + 9.0
	var right := LEAVE_W if can_leave else (MIC_W if member_id != "" else 4.0)
	_draw_name(x, size.x - x - right - 4.0, _name_px(), UI.ACCENT if hero else UI.TEXT)
	if can_leave:
		_draw_leave(leave_rect())
	elif member_id != "":
		var c := Vector2(size.x - MIC_W * 0.5 - 2.0, size.y * 0.5)
		VoiceButtons.draw_mic(self, c, 17.0, UI.ACCENT if _speaking and not _muted else Color(UI.TEXT, 0.88), _muted)


## The name from `x`, cut with an ellipsis to `room` px.
func _draw_name(x: float, room: float, px: int, col: Color) -> void:
	var t := player_name
	while t.length() > 1 and HudDraw.text_width(t, px, "heavy") > room:
		t = t.left(t.length() - 1)
	if t != player_name:
		t = t.left(maxi(t.length() - 1, 1)) + "…"
	HudDraw.text(self, t, Vector2(x, size.y * 0.5), px, col, 0, 0, "heavy")


## A crown (the group leader's mark on the line-up's plate): three points with a ball on each over
## a band, `s` px wide, centred on `c`.
static func draw_crown(ci: CanvasItem, c: Vector2, s: float, col: Color) -> void:
	var h := s * 0.78
	var x0 := c.x - s * 0.5
	var y0 := c.y - h * 0.5
	var tips := [Vector2(x0 + s * 0.04, y0 + h * 0.3), Vector2(c.x, y0 + h * 0.08), Vector2(x0 + s * 0.96, y0 + h * 0.3)]
	ci.draw_colored_polygon(PackedVector2Array([Vector2(x0 + s * 0.1, y0 + h * 0.8), tips[0], Vector2(x0 + s * 0.3, y0 + h * 0.52),
		tips[1], Vector2(x0 + s * 0.7, y0 + h * 0.52), tips[2], Vector2(x0 + s * 0.9, y0 + h * 0.8)]), col)
	ci.draw_rect(Rect2(x0 + s * 0.1, y0 + h * 0.86, s * 0.8, h * 0.14), col)
	for t: Vector2 in tips:
		ci.draw_circle(t, maxf(1.6, s * 0.09), col, true, -1.0, true)


## A tick (a member ready in the group), `s` px wide, centred on `c`.
static func draw_tick(ci: CanvasItem, c: Vector2, s: float, col: Color) -> void:
	ci.draw_polyline(PackedVector2Array([c + Vector2(-s * 0.48, s * 0.02), c + Vector2(-s * 0.14, s * 0.34),
		c + Vector2(s * 0.5, -s * 0.34)]), col, maxf(2.5, s * 0.16), true)


## The leave glyph: an open door frame and an arrow going out to the right.
func _draw_leave(r: Rect2) -> void:
	var c := r.get_center()
	var col := Color(UI.TEXT, 0.92)
	var h := 16.0
	var left := c.x - 8.0
	draw_polyline(PackedVector2Array([Vector2(left + 8.0, c.y - h * 0.5), Vector2(left, c.y - h * 0.5),
		Vector2(left, c.y + h * 0.5), Vector2(left + 8.0, c.y + h * 0.5)]), col, 2.0)
	draw_line(Vector2(left + 4.0, c.y), Vector2(c.x + 8.0, c.y), col, 2.0)
	draw_colored_polygon(PackedVector2Array([Vector2(c.x + 10.0, c.y), Vector2(c.x + 4.0, c.y - 5.0),
		Vector2(c.x + 4.0, c.y + 5.0)]), col)


func _gui_input(event: InputEvent) -> void:
	if not can_leave or not (event is InputEventMouseButton):
		return
	var mb := event as InputEventMouseButton
	if mb.pressed and mb.button_index == MOUSE_BUTTON_LEFT and leave_rect().grow(6.0).has_point(mb.position):
		accept_event()
		Audio.play("ui_click", -4.0)
		var team: Variant = lobby.get("team")
		if team != null:
			(team as Object).call("ask_leave")
