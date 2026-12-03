class_name PrizeBanner
extends Control
## The PAID CUSTOM match's prize banner (the HUD's child, only while this phone's match is a paid
## challenge: ServerApi.result_due): top centre under the score bar, small, never under a finger
## (mouse ignored) and clear of the crosshair, the minimap and the kill feed. A gold trophy (drawn
## here: draw_trophy) that glints and pulses every GLINT_S, "PRIZE n" counting up from 0 when the
## match starts (COUNT_S), "ENTRY n" with the coin, and a soft shine across it every SHINE_S.
## A team game shows the share of each winner ("PRIZE 40 EACH"); a 1 vs 1 the whole pot. The prep
## countdown shows it too (the HUD draws it from the start of the match). Its numbers: numbers().
## draw_trophy is also the room page's ENTRY chip's and the results screen's outcome line's.

const W := 300.0
const H := 46.0
const TOP_GAP := 8.0                 # under the score bar
const COUNT_S := 1.6
const GLINT_S := 3.5
const SHINE_S := 5.0
const SHINE_LEN := 1.1
const GOLD_HI := Color(1.0, 0.86, 0.36)
const GOLD_LO := Color(0.78, 0.5, 0.05)

var hud: Control
var age := 0.0
var force := false                   # (tours and tests: shown without a paid challenge)
var info := {}                       # numbers() of the challenge shown


## Puts a banner on `hud` (it hides itself whenever the match is not a paid challenge's).
static func attach(on: Control) -> PrizeBanner:
	var b := PrizeBanner.new()
	b.name = "PrizeBanner"
	b.hud = on
	b.mouse_filter = Control.MOUSE_FILTER_IGNORE
	b.size = Vector2(W, H)
	on.add_child(b)
	return b


## The banner's numbers of a paid challenge (ServerApi.paid): {fee, pot: fee x the roster's players
## (2 x size when not known), share: each winner's (pot / the winners: half the roster, at least 1),
## team: a team game (size > 1)}.
static func numbers(p: Dictionary) -> Dictionary:
	var fee := int(p.get("fee", 0))
	var per_side := maxi(int(p.get("size", 1)), 1)
	var players := int(p.get("players", 0))
	if players < 2:
		players = 2 * per_side
	var pot := fee * players
	return {"fee": fee, "pot": pot, "share": pot / maxi(players / 2, 1), "team": per_side > 1}


## The prize text: "PRIZE 80", a team game's "PRIZE 40 EACH" (shown: the number so far).
static func prize_text(n: Dictionary, shown: int) -> String:
	return "PRIZE %d%s" % [shown, " EACH" if bool(n.get("team", false)) else ""]


## The number shown `t` seconds after the match started: 0 counting up to `to` over COUNT_S (eased).
static func counted(to: int, t: float) -> int:
	var k := clampf(t / COUNT_S, 0.0, 1.0)
	return roundi(to * (1.0 - pow(1.0 - k, 3.0)))


func _process(delta: float) -> void:
	var on := force or Server.result_due()
	if on and not force:
		info = numbers(Server.paid)
	visible = on and not info.is_empty() and int(info.get("fee", 0)) > 0
	if not visible:
		age = 0.0
		return
	age += delta
	var vs := hud.size if hud else get_viewport_rect().size
	var u := HudLayout.unit(vs)
	position = Vector2(roundf((vs.x - W) * 0.5), roundf(0.078 * u + TOP_GAP))
	size = Vector2(W, H)
	queue_redraw()


func _draw() -> void:
	var r := Rect2(Vector2.ZERO, size)
	var pts := UI.chamfer_points(r, 10.0, ["tl", "br"])
	draw_colored_polygon(pts, Color(0.05, 0.035, 0.015, 0.78))
	var edge := pts.duplicate()
	edge.append(pts[0])
	draw_polyline(edge, Color(UI.ACCENT, 0.75), 1.5, true)
	# the shine: a soft slanted band across, every SHINE_S
	var st := fmod(age, SHINE_S)
	if st < SHINE_LEN:
		var x := lerpf(-60.0, size.x + 60.0, st / SHINE_LEN)
		var band := PackedVector2Array([Vector2(x - 18, 0), Vector2(x + 6, 0), Vector2(x - 6, size.y), Vector2(x - 30, size.y)])
		var clip := Geometry2D.intersect_polygons(band, pts)
		for poly: PackedVector2Array in clip:
			draw_colored_polygon(poly, Color(1, 0.95, 0.75, 0.16))
	var gt := fmod(age, GLINT_S)
	draw_trophy(self, Vector2(28, size.y * 0.5 + 1.0), 32.0, gt)
	var prize := counted(int(info.get("share" if bool(info.get("team", false)) else "pot", 0)), age)
	HudDraw.text(self, prize_text(info, prize), Vector2(54, size.y * 0.5), 22, UI.ACCENT, 0, 2, "heavy")
	var fee := int(info.get("fee", 0))
	var ex := size.x - 12.0
	var ew := HudDraw.text_width("ENTRY %d" % fee, 15, "bold")
	HudDraw.text(self, "ENTRY %d" % fee, Vector2(ex, size.y * 0.5), 15, UI.TEXT, 2, 2, "bold")
	LobbyCoins.draw_coin(self, Vector2(ex - ew - 13.0, size.y * 0.5), 9.0)


## A gold trophy of height `h` centred at `c`: cup, handles, stem and base. glint: seconds into its
## GLINT_S cycle (its first 0.6 s: a pulse and a four-point glint; -1: none).
static func draw_trophy(ci: CanvasItem, c: Vector2, h: float, glint := -1.0) -> void:
	var pulse := 1.0
	if glint >= 0.0 and glint < 0.6:
		pulse = 1.0 + 0.12 * sin(glint / 0.6 * PI)
	var s := h / 32.0 * pulse
	var o := c + Vector2(0, -2.0 * s)
	var cup := PackedVector2Array([o + Vector2(-9, -12) * s, o + Vector2(9, -12) * s, o + Vector2(8, -4) * s,
		o + Vector2(5, 2) * s, o + Vector2(2, 4) * s, o + Vector2(-2, 4) * s, o + Vector2(-5, 2) * s, o + Vector2(-8, -4) * s])
	for side in [-1.0, 1.0]:
		ci.draw_arc(o + Vector2(9.0 * side, -6.5) * s, 4.2 * s, -PI * 0.5 if side > 0 else PI * 0.5, PI * 0.5 if side > 0 else PI * 1.5,
			10, GOLD_LO, 2.2 * s, true)
	ci.draw_colored_polygon(cup, GOLD_LO)
	var hi := PackedVector2Array([o + Vector2(-9, -12) * s, o + Vector2(1, -12) * s, o + Vector2(0, 4) * s, o + Vector2(-2, 4) * s,
		o + Vector2(-5, 2) * s, o + Vector2(-8, -4) * s])
	ci.draw_colored_polygon(hi, GOLD_HI)
	ci.draw_rect(Rect2(o + Vector2(-1.6, 4) * s, Vector2(3.2, 6) * s), GOLD_LO)
	ci.draw_colored_polygon(PackedVector2Array([o + Vector2(-7, 14) * s, o + Vector2(7, 14) * s, o + Vector2(5, 10) * s,
		o + Vector2(-5, 10) * s]), GOLD_HI)
	ci.draw_rect(Rect2(o + Vector2(-8, 14) * s, Vector2(16, 2.6) * s), GOLD_LO)
	ci.draw_line(o + Vector2(-6, -9.5) * s, o + Vector2(-4.5, -3) * s, Color(1, 1, 1, 0.55), 1.4 * s, true)
	if glint >= 0.0 and glint < 0.6:
		var k := sin(glint / 0.6 * PI)
		var g := o + Vector2(5, -9) * s
		var a := Color(1, 1, 0.92, 0.95 * k)
		ci.draw_line(g + Vector2(-6, 0) * s * k, g + Vector2(6, 0) * s * k, a, 1.6, true)
		ci.draw_line(g + Vector2(0, -6) * s * k, g + Vector2(0, 6) * s * k, a, 1.6, true)
		ci.draw_circle(g, 1.6 * s * k, a)


## The results screen's coin burst (a win): coins flying out of `c` and falling, over `t` seconds
## (0 .. BURST_S); nothing after.
const BURST_S := 1.4
const BURST_N := 14


static func draw_burst(ci: CanvasItem, c: Vector2, t: float) -> void:
	if t < 0.0 or t > BURST_S:
		return
	var k := t / BURST_S
	for i in BURST_N:
		var ang := -PI * 0.5 + (float(i) / (BURST_N - 1) - 0.5) * PI * 1.3
		var speed := 150.0 + 60.0 * fmod(i * 0.618, 1.0)
		var p := c + Vector2(cos(ang), sin(ang)) * speed * t + Vector2(0, 260.0 * t * t)
		var r := 7.0 * (1.0 - 0.4 * k)
		var col := Color(1, 1, 1, 1.0 - k * k)
		ci.draw_set_transform(p, 0.0, Vector2(absf(cos(t * 9.0 + i)) * 0.8 + 0.2, 1.0))
		ci.draw_circle(Vector2.ZERO, r, Color(UI.ACCENT_EDGE, col.a))
		ci.draw_circle(Vector2(-0.8, -0.8), r * 0.72, Color(UI.ACCENT, col.a))
	ci.draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
