class_name PrizeBanner
extends Control
## The PAID CUSTOM match's prize banner (the HUD's child, only while this phone's match is a paid
## challenge's own: ServerApi.result_due and paid_match_now, never a bot or PLAY WITHOUT INTERNET
## match): top centre under the score bar, small, never under a finger
## (mouse ignored) and clear of the crosshair, the minimap and the kill feed. A gold trophy (drawn
## here: draw_trophy) that glints and pulses every GLINT_S, "PRIZE" with our gem and the prize in
## DIAMONDS counting up from 0 when the match starts (COUNT_S), "ENTRY n" with our coin (the fee
## is in COINS), and a soft shine across it every SHINE_S.
## A team game shows the share of each winner ("PRIZE 40 EACH"); a 1 vs 1 the whole pot. The prep
## countdown shows it too (the HUD draws it from the start of the match). Its numbers: numbers().
## draw_trophy is also the room page's ENTRY chip's and the results screen's outcome line's.

const W := 360.0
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
var _prize_w := -1.0                 # the width of "PRIZE" (measured once)


## Puts a banner on `hud` (it hides itself whenever the match is not a paid challenge's). It starts
## hidden: a new HUD is drawn once before the banner's first _process, and a Control starts visible,
## so any match (a bot's, PLAY WITHOUT INTERNET) showed an empty "PRIZE 0 · ENTRY 0" for a frame (G1).
static func attach(on: Control) -> PrizeBanner:
	var b := PrizeBanner.new()
	b.name = "PrizeBanner"
	b.visible = false
	b.hud = on
	b.mouse_filter = Control.MOUSE_FILTER_IGNORE
	b.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS     # (the gem)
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


## The prize text: "PRIZE 80", a team game's "PRIZE 40 EACH" (shown: the number so far), in DIAMONDS.
static func prize_text(n: Dictionary, shown: int) -> String:
	return "PRIZE " + prize_amount(n, shown)


## The prize text's amount, which the banner draws after our gem: "80", a team game's "40 EACH".
static func prize_amount(n: Dictionary, shown: int) -> String:
	return "%d%s" % [shown, " EACH" if bool(n.get("team", false)) else ""]


## The number shown `t` seconds after the match started: 0 counting up to `to` over COUNT_S (eased).
static func counted(to: int, t: float) -> int:
	var k := clampf(t / COUNT_S, 0.0, 1.0)
	return roundi(to * (1.0 - pow(1.0 - k, 3.0)))


func _process(delta: float) -> void:
	var on := force or (Server.result_due() and Server.paid_match_now())     # (G1: the paid room's own match only)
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
	var y := size.y * 0.5
	if _prize_w < 0.0:
		_prize_w = HudDraw.text_width("PRIZE", 22, "heavy")
	HudDraw.text(self, "PRIZE", Vector2(54, y), 22, UI.ACCENT, 0, 2, "heavy")
	var gx := 54.0 + _prize_w + 17.0
	LobbyCoins.draw_gem(self, Vector2(gx, y), 10.5)
	HudDraw.text(self, prize_amount(info, prize), Vector2(gx + 15.0, y), 22, LobbyCoins.GEM_BLUE, 0, 2, "heavy")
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


## The PAID CUSTOM mark (ours): the gold trophy with our coin leaning on its foot at the right, `h`
## high, centred on `c`; glint as draw_trophy's (the coin catches it a moment later). The CUSTOM
## ROOM page's PAID CUSTOM tab, its cards and a paid room's ENTRY chip draw it.
static func draw_paid_icon(ci: CanvasItem, c: Vector2, h: float, glint := -1.0) -> void:
	var s := h / 32.0
	draw_trophy(ci, c + Vector2(-4.0, -1.0) * s, h * 0.9, glint)
	var cc := c + Vector2(8.5, 8.0) * s
	LobbyCoins.draw_coin(ci, cc, 7.2 * s)
	var g := glint - 0.25
	if g >= 0.0 and g < 0.5:
		var k := sin(g / 0.5 * PI)
		ci.draw_circle(cc + Vector2(-2.6, -2.6) * s, 1.8 * s * k, Color(1, 1, 0.9, 0.9 * k))


## Whether a glint cycle of `cycle` s is in its first 0.8 s at `t_ms` (offset `phase` s): the
## drawings that glint redraw only then (cheap: a list of cards, a tab).
static func glinting(t_ms: int, cycle: float, phase := 0.0) -> bool:
	return fmod(float(t_ms) / 1000.0 + phase, cycle) < 0.8


## The glint time of a cycle at `t_ms` (seconds into it), as draw_trophy takes it.
static func glint_at(t_ms: int, cycle: float, phase := 0.0) -> float:
	return fmod(float(t_ms) / 1000.0 + phase, cycle)


const GLINT_GROUP := "paid_glint"

## A drawing with a trophy that glints (a PAID CUSTOM card, its tab, a paid room's chip): `c` is
## drawn again while its glint runs (a `cycle` of GLINT_S, offset `phase` s), and not between glints. One
## GlintTicker under the tree's root serves them all.
static func glint_on(c: CanvasItem, phase := 0.0, cycle := GLINT_S) -> void:
	c.set_meta("glint_phase", phase)
	c.set_meta("glint_cycle", cycle)
	c.add_to_group(GLINT_GROUP)
	var hook := func() -> void:
		var root := c.get_tree().root
		if root.get_node_or_null(^"PaidGlintTicker") == null:
			var t := GlintTicker.new()
			t.name = "PaidGlintTicker"
			root.add_child.call_deferred(t)
	if c.is_inside_tree():
		hook.call()
	else:
		c.tree_entered.connect(hook, CONNECT_ONE_SHOT)


## The glint's clock: a drawing of GLINT_GROUP is drawn again while its glint runs, once more after.
class GlintTicker extends Node:
	func _process(_delta: float) -> void:
		var now := Time.get_ticks_msec()
		for n: Node in get_tree().get_nodes_in_group(GLINT_GROUP):
			var ci := n as CanvasItem
			if ci == null or not ci.is_visible_in_tree():
				continue
			var on := PrizeBanner.glinting(now, float(ci.get_meta("glint_cycle", GLINT_S)), float(ci.get_meta("glint_phase", 0.0)))
			if on or bool(ci.get_meta("glint_was", false)):
				ci.queue_redraw()
			ci.set_meta("glint_was", on)


## The results screen's burst (a win): coins, or (gems) diamonds - a paid match's prize - flying out
## of `c` and falling, over `t` seconds (0 .. BURST_S); nothing after.
const BURST_S := 1.4
const BURST_N := 14


static func draw_burst(ci: CanvasItem, c: Vector2, t: float, gems := false) -> void:
	if t < 0.0 or t > BURST_S:
		return
	var k := t / BURST_S
	for i in BURST_N:
		var ang := -PI * 0.5 + (float(i) / (BURST_N - 1) - 0.5) * PI * 1.3
		var speed := 150.0 + 60.0 * fmod(i * 0.618, 1.0)
		var p := c + Vector2(cos(ang), sin(ang)) * speed * t + Vector2(0, 260.0 * t * t)
		var r := 7.0 * (1.0 - 0.4 * k)
		var a := 1.0 - k * k
		var spin := absf(cos(t * 9.0 + i)) * 0.8 + 0.2
		if gems:
			LobbyCoins.draw_mini_gem(ci, p, r * 1.05, spin, a)
			continue
		ci.draw_set_transform(p, 0.0, Vector2(spin, 1.0))
		ci.draw_circle(Vector2.ZERO, r, Color(UI.ACCENT_EDGE, a))
		ci.draw_circle(Vector2(-0.8, -0.8), r * 0.72, Color(UI.ACCENT, a))
	ci.draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
