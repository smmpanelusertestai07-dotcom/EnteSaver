class_name HudHits
extends RefCounted
## Hit feedback (1.14: one fixed look, no settings): the hit marker, the damage numbers and the
## incoming-damage marks, drawn by the match HUD. Our own shapes and colours: the marker is four
## short diagonal ticks (an X with an open middle) round the crosshair that pop in and fade, white
## for a hit; a headshot's ticks are larger and yellow; a kill's are larger still, thicker and red,
## with a bigger pop. Damage numbers are bold slanted digits with a dark edge rising from where the
## hit landed (FLOAT): yellow for the body, a headshot's larger and red. Incoming damage is a
## tapered red arc round the crosshair with a pointer toward the shooter. (1.13's HIT FEEDBACK page
## let a player pick these colours, a ring style and STACK numbers, and switch the marker, the hit
## sound and the arcs off; 1.14 keeps its defaults as the one look, and only DAMAGE NUMBERS stays a
## setting: SETTINGS > IN-MATCH > INFORMATION.)

## A hit's ticks: white.
const MARKER_COLOR := Color(1, 1, 1)
## A headshot's ticks and the head icon: yellow.
const HEAD_COLOR := Color(1.0, 0.86, 0.12)
## The kill's ticks: red.
const KILL_COLOR := Color(1.0, 0.13, 0.1)
## A body hit's damage number: yellow.
const DAMAGE_COLOR := HudDraw.DMG_BODY
## A headshot's damage number: red (a yellow one would not tell it from the body's).
const DAMAGE_HEAD_COLOR := Color(1.0, 0.2, 0.16)

## The marker's life: a hit (and a headshot), a kill.
const MARK_T := 0.24
const KILL_T := 0.5
## The pop: the ticks start this much larger and settle in POP_T s.
const POP_T := 0.09
const POP := {"body": 1.22, "head": 1.32, "kill": 1.7}
## Tick length as a share of HudLayout.unit and the size of each kind against a body hit's.
const TICK_U := 0.018
const SCALE := {"body": 1.0, "head": 1.28, "kill": 1.6}


## The marker's colour for a "body" hit, a "head" hit or a "kill".
static func marker_color(kind: String) -> Color:
	if kind == "kill":
		return KILL_COLOR
	return HEAD_COLOR if kind == "head" else MARKER_COLOR


## A damage number's colour: yellow for the body, red for the head.
static func number_color(head: bool) -> Color:
	return DAMAGE_HEAD_COLOR if head else DAMAGE_COLOR


## How long a marker of this kind stays.
static func life(kind: String) -> float:
	return KILL_T if kind == "kill" else MARK_T


## The pop factor `age` s after the hit (POP[kind] down to 1 in POP_T, eased).
static func pop_factor(kind: String, age: float) -> float:
	var e := clampf(age / POP_T, 0.0, 1.0)
	return lerpf(float(POP.get(kind, 1.2)), 1.0, 1.0 - pow(1.0 - e, 3.0))


## The marker's ticks: [inner radius, outer radius, line width] at `age` s, round a crosshair whose
## ring is `gap` px (the ticks start just outside it).
static func tick_geometry(kind: String, age: float, u: float, gap: float) -> Vector3:
	var k := float(SCALE.get(kind, 1.0)) * pop_factor(kind, age)
	var r_in := maxf(gap, 0.012 * u) + 0.003 * u
	var w := maxf(2.2, 0.0034 * u) * (1.6 if kind == "kill" else (1.2 if kind == "head" else 1.0))
	return Vector3(r_in, r_in + TICK_U * u * k, w)


## Draws the hit marker of `kind` ("body", "head", "kill") `age` s old at `c` (u: HudLayout.unit;
## gap: the crosshair ring's radius in px).
static func draw_marker(ci: CanvasItem, c: Vector2, u: float, kind: String, age: float, gap: float) -> void:
	var lf := life(kind)
	if age < 0.0 or age >= lf:
		return
	var a := clampf((lf - age) / (lf * 0.5), 0.0, 1.0)
	var col := marker_color(kind)
	var g := tick_geometry(kind, age, u, gap)
	for i in 4:
		var d := Vector2(1, 1).normalized().rotated(i * PI * 0.5)
		ci.draw_line(c + d * (g.x - 1.0), c + d * (g.y + 1.0), Color(0, 0, 0, 0.55 * a), g.z + 2.6, true)
		ci.draw_line(c + d * g.x, c + d * g.y, Color(col, a), g.z, true)
	if kind == "kill":
		# A thin bright core along each tick: the kill's X reads hot, not just darker red.
		for i in 4:
			var d := Vector2(1, 1).normalized().rotated(i * PI * 0.5)
			ci.draw_line(c + d * (g.x + 1.5), c + d * (g.y - 1.5), Color(1.0, 0.75, 0.6, 0.8 * a), maxf(1.0, g.z * 0.3), true)


## The ring bloom's full radius on `vs`: 1/16 of the width across (a headshot's 15 % larger).
static func bloom_radius(vs: Vector2, head: bool) -> float:
	return vs.x * 0.0625 * 0.5 * (1.15 if head else 1.0)


## Font size of a damage number of `amount` HP: 0.032u .. 0.05u growing a little with the damage,
## a headshot's 1.3 times that.
static func number_size(amount: float, head: bool, u: float) -> int:
	return int(clampf((0.032 + amount * 0.00015) * u, 0.032 * u, 0.05 * u) * (1.3 if head else 1.0))


## Draws a damage number centred on `sp`: bold slanted digits with a dark edge, `a` its opacity,
## grown `pop` times by the drawing, never by the font size (HudDraw.text_popped says why).
static func draw_number(ci: CanvasItem, sp: Vector2, amount: float, head: bool, fs: int, a: float, pop := 1.0) -> void:
	var f := UI.font("number")
	var txt := str(maxi(roundi(amount), 1))
	var w := f.get_string_size(txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
	ci.draw_set_transform_matrix(Transform2D(0.0, Vector2(pop, pop), -0.22, sp))
	var base := Vector2(-w * 0.5, (f.get_ascent(fs) - f.get_descent(fs)) * 0.5)
	ci.draw_string_outline(f, base, txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, maxi(3, fs / 7), Color(0.05, 0.02, 0.0, 0.85 * a))
	ci.draw_string(f, base, txt, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, Color(number_color(head), a))
	ci.draw_set_transform_matrix(Transform2D.IDENTITY)


## FLOAT numbers: how far one has risen `t` s after its hit (px), eased out over FLOAT_LIFE.
const FLOAT_LIFE := 0.8
const FLOAT_RISE_U := 0.075
## ... and the lanes side by side that the numbers of quick hits on one target take in turn.
const FLOAT_LANES := [0.0, 1.0, -1.0, 2.0, -2.0]
const FLOAT_LANE_U := 0.046


static func float_rise(t: float, u: float) -> float:
	var e := clampf(t / FLOAT_LIFE, 0.0, 1.0)
	return FLOAT_RISE_U * u * (1.0 - pow(1.0 - e, 2.0))


## A FLOAT number's opacity `t` s after its hit: full, then fading over its last 0.3 s.
static func float_alpha(t: float) -> float:
	return clampf((FLOAT_LIFE - t) / 0.3, 0.0, 1.0)


## The lane offset (px) of the n-th number of a quick run on one target.
static func float_lane(n: int, u: float) -> Vector2:
	var k := float(FLOAT_LANES[n % FLOAT_LANES.size()])
	return Vector2(k * FLOAT_LANE_U * u, -absf(k) * 0.016 * u)


## Incoming damage: the angle on screen (0 = right, -PI/2 = up, the view's ahead) of `from` seen
## by a camera at `at` looking along `fwd` with `right` its right (all flattened to the ground).
static func dir_angle(at: Vector3, from: Vector3, fwd: Vector3, right: Vector3) -> float:
	var to := from - at
	to.y = 0.0
	if to.length() < 0.1:
		return -PI * 0.5
	to = to.normalized()
	return atan2(to.dot(right), to.dot(fwd)) - PI * 0.5


## DAMAGE DIRECTION: a tapered red arc round the crosshair at angle `ang` (dir_angle) with a pointer
## outward toward the shooter; `a` its opacity, `strength` 0..1 (the damage it stands for) widens it.
static func draw_dir(ci: CanvasItem, c: Vector2, u: float, ang: float, a: float, strength: float) -> void:
	var r := 0.19 * u
	var span := 0.3 + 0.16 * clampf(strength, 0.0, 1.0)
	var w := 0.02 * u
	ci.draw_arc(c, r, ang - span * 1.1, ang + span * 1.1, 24, Color(0.35, 0.0, 0.0, 0.3 * a), w + 0.014 * u, true)
	ci.draw_arc(c, r, ang - span, ang + span, 24, Color(0.95, 0.08, 0.05, 0.45 * a), w, true)
	ci.draw_arc(c, r, ang - span * 0.7, ang + span * 0.7, 20, Color(1.0, 0.14, 0.08, 0.75 * a), w, true)
	ci.draw_arc(c, r, ang - span * 0.4, ang + span * 0.4, 14, Color(1.0, 0.3, 0.2, 0.95 * a), w, true)
	var d := Vector2.from_angle(ang)
	var s := d.orthogonal()
	var base := c + d * (r + w * 0.5 + 0.004 * u)
	var tip := base + d * 0.026 * u
	var pts := PackedVector2Array([tip, base + s * 0.016 * u, base - s * 0.016 * u])
	ci.draw_colored_polygon(pts, Color(1.0, 0.2, 0.12, 0.95 * a))
	pts.append(tip)
	ci.draw_polyline(pts, Color(0.2, 0.0, 0.0, 0.6 * a), 1.5, true)
