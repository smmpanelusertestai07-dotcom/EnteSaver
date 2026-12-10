extends RefCounted
## The thumb model the measuring tools share (tests/aim_lab.gd, tests/match_lab.gd): presses of
## FIRE and drags as players make them, played into the player's input API one physics tick at a
## time (set_firing, add_look, look_begin / look_end: what the HUD calls on a phone; a drag on FIRE
## goes to add_look(rel, true), one on the free screen to add_look(rel, false)).
##
## A press is a plan (make()): when FIRE is down, the strokes (on FIRE or on the look area) and
## whether the thumb pulls down against the climb. The families (FAMILIES):
##   tap        FIRE down for 2-5 ticks (60 a second), no drag
##   burst      FIRE held 0.2-0.6 s, no drag
##   spray      FIRE held 1.2-2.5 s, no drag
##   flick      a quick upward drag on FIRE with the press, sized for the middle of the head (the
##              assist's drag regions, or the plain look with the assist off: head_drag()) x
##              N(1, 0.3), in 3-9 ticks, then FIRE held a moment (a single-shot gun lets go)
##   drag_fire  an upward drag on the look area (4-45 % of the screen height), then FIRE (mostly
##              50-250 ms after it, sometimes while it ends: a second finger)
##   fire_drag  FIRE held, then an upward drag on it 0.13-0.8 s later (4-45 %), FIRE held on
##   through    FIRE held through an upward drag that starts with the press (4-45 %)
##   sloppy     FIRE held through a careless drag: 5-40 % of the screen, up to 35 degrees off
##              straight up, 0-0.4 s after the press, sometimes in two or three jerks or with a
##              little way back down at its end
## and for a timed kill (KILL_FAMILIES): hold (FIRE held, no drag) and drag (a sloppy drag, then
## FIRE held), KILL_S long at most. A single-shot gun lets go soon after a drag; a held FIRE fires
## again as soon as the gun can (as the game does). A sniper rifle with the default "hold fire to
## scope" (scoped()) holds FIRE while the scope comes in, drags then and lets go for its one shot;
## its kills press again and again.
## Every drag eases in and out as thumbs do (minimum jerk) with a slight bow, and lands on a
## PHONE_PX high screen's whole pixels. While FIRE is held the thumb trembles a little,
## follows the target's chest sideways after a human's 0.12-0.2 s (what it saw then: the camera as
## drawn, its kick included), and in half the presses with no drag pulls down against the climb.

const FAMILIES := ["tap", "burst", "spray", "flick", "drag_fire", "fire_drag", "through", "sloppy"]
const KILL_FAMILIES := ["hold", "drag"]
const KILL_S := 8.0
## Fixed gestures, the same touches a phone's input tool sends (to set the lab beside a recorded play
## on a phone): [up, right (screen heights), seconds]; FIRE held from the touch to the lift, the
## finger moving at an even speed all the way (no ease, no tremor, no tracking). g1 a tap, g4 a hold.
const GESTURES := {"g1": [0.0, 0.0, 0.017], "g2": [0.05, 0.0, 0.15], "g3": [0.2, 0.0, 0.15], "g4": [0.0, 0.0, 1.5],
	"g5": [0.1, 0.0, 1.5], "g6a": [0.1, 0.019, 0.12], "g6b": [0.3, -0.031, 0.3], "g6c": [0.05, 0.008, 0.08],
	"g6d": [0.4, 0.04, 0.25], "g6e": [0.25, -0.012, 0.5]}
## A phone screen's height in pixels: a finger's movement lands on its whole pixels.
const PHONE_PX := 1080.0

var p: Player
var rng: RandomNumberGenerator
var target: Fighter
var vh := 720.0
var plan := {}
var tick := 0
var fire_held := false
var area_held := false
var dragged := false                  # a deliberate stroke has moved this press (no pull-down after it)
var _fire_pos := Vector2.ZERO         # the fingers' exact places (canvas px) and where they last landed on the grid
var _fire_grid := Vector2.ZERO
var _area_pos := Vector2.ZERO
var _area_grid := Vector2.ZERO
var _seen: Array[Vector2] = []        # the chest as the player saw it, the last ticks
var _grid := 1.5                      # the phone's pixels a canvas pixel (the canvas is vh high)
var _delay := 9
var _gain := 0.12
var _tremor := 0.3                    # canvas px


func _init(player: Player, numbers: RandomNumberGenerator) -> void:
	p = player
	rng = numbers
	vh = player.get_viewport().get_visible_rect().size.y
	_grid = PHONE_PX / maxf(vh, 1.0)


## Whether FIRE scopes in and the shot leaves when it is let go (a sniper rifle with the default
## "hold fire to scope"): each press is one shot then, through the scope.
func scoped() -> bool:
	return p.scope_type() == "sniper" and bool(Game.settings.hold_fire_scope)


## Degrees of yaw one canvas pixel of drag on FIRE turns at the full rate (Fire Button Drag included).
func deg_per_px() -> float:
	return p.look_deg_per_px() * maxf(float(Game.settings.sens_fire), 1.0) / 100.0


## How far up (screen heights) a drag on FIRE goes from the chest to the middle of the head: with the
## assist, the drag regions' shares (Player.ASSIST neck_drag + half of head_drag, x the gun's
## assist); without it, the look's response (Player.LOOK: its curve, the pitch rate, FIRE's drag).
func head_drag() -> float:
	if p.call("_assist_active"):
		var k := clampf(float(p.call("_assist_strength")), 0.0, 1.0)
		return (float(Player.ASSIST.neck_drag) + 0.5 * float(Player.ASSIST.head_drag)) * k
	var chest: Vector2 = p.call("_aim_angles_for", target.chest_position())
	var head: Vector2 = p.call("_aim_angles_for", target.head_position())
	var want := rad_to_deg(head.y - chest.y)
	var per := deg_per_px() * float(Player.LOOK.pitch) * vh      # degrees a screen height at the full rate
	var lo := 0.0
	var hi := 1.0
	for _i in 30:
		var mid := (lo + hi) * 0.5
		if Player.look_travel(mid) * per < want:
			lo = mid
		else:
			hi = mid
	return (lo + hi) * 0.5


## Minimum jerk: how far along a smooth movement (0..1) is at u (0..1) of its time.
static func _mj(u: float) -> float:
	var x := clampf(u, 0.0, 1.0)
	return x * x * x * (10.0 + x * (6.0 * x - 15.0))


## A stroke's per-tick movement (screen heights, +y up): `size` long, `slant` radians off straight
## up (+ to the right), over `ticks` ticks, with a slight bow.
func stroke(size: float, slant: float, ticks: int) -> Array[Vector2]:
	var out: Array[Vector2] = []
	var dir := Vector2(sin(slant), cos(slant))
	var bow := Vector2(dir.y, -dir.x) * size * rng.randf_range(-0.06, 0.06)
	var prev := Vector2.ZERO
	for i in ticks:
		var u := float(i + 1) / ticks
		var pos := dir * size * _mj(u) + bow * sin(PI * u)
		out.append(pos - prev)
		prev = pos
	return out


## A careless drag: one stroke, or two or three jerks with short stops between, sometimes a little
## way back down at the end.
func sloppy_stroke(size: float, slant: float, ticks: int) -> Array[Vector2]:
	var out: Array[Vector2] = []
	var parts := 1 if rng.randf() < 0.7 else rng.randi_range(2, 3)
	var left := size
	for k in parts:
		var part := left if k == parts - 1 else left * rng.randf_range(0.3, 0.6)
		left -= part
		out.append_array(stroke(part, slant + rng.randf_range(-0.15, 0.15), maxi(3, ticks / parts)))
		if k < parts - 1:
			for _i in rng.randi_range(3, 9):
				out.append(Vector2.ZERO)
	if rng.randf() < 0.25:
		out.append_array(stroke(size * rng.randf_range(0.1, 0.3), PI + slant, rng.randi_range(4, 8)))
	return out


## One press of `family` (FAMILIES or KILL_FAMILIES) with the gun in hand, as a plan of ticks:
## "fires" ([down, up) pairs), "strokes" ([start, on FIRE (else the look area), the per-tick
## moves]; a flick's moves are made when it starts, [start, true, [], size factor, ticks]),
## "comp" (the pull against the climb, 0 none), "size" (screen heights the drag goes up; a flick's
## once it starts; 0 no drag), "len".
func make(family: String) -> Dictionary:
	var single := not bool(p.weapon().def.auto)
	var out := {"family": family, "fires": [], "strokes": [], "comp": 0.0, "size": 0.0, "len": 0}
	var scope := scoped()
	var hold_after := rng.randi_range(2, 6) if single else rng.randi_range(12, 48)
	var down := 0
	var up := 0
	match family:
		"tap":
			up = rng.randi_range(2, 5)
		"burst":
			up = rng.randi_range(12, 36)
			out.comp = 0.0 if rng.randf() < 0.5 else rng.randf_range(0.3, 0.9)
		"spray", "hold":
			up = rng.randi_range(72, 150)
			out.comp = 0.0 if rng.randf() < 0.5 else rng.randf_range(0.3, 0.9)
		"flick":
			var t0 := rng.randi_range(0, 2)
			var ticks := rng.randi_range(3, 9)
			out.strokes = [[t0, true, [], clampf(1.0 + rng.randfn(0.0, 0.3), 0.3, 2.2), ticks]]
			up = t0 + ticks + hold_after
		"drag_fire":
			out.size = rng.randf_range(0.04, 0.45)
			var s := stroke(out.size, rng.randfn(0.0, 0.2), rng.randi_range(5, 27))
			out.strokes = [[0, false, s]]
			if rng.randf() < 0.8:
				down = s.size() + rng.randi_range(3, 15)
			else:
				down = s.size() - rng.randi_range(0, s.size() * 3 / 10)
			up = down + (rng.randi_range(2, 6) if single else rng.randi_range(9, 48))
		"fire_drag":
			out.size = rng.randf_range(0.04, 0.45)
			var s := stroke(out.size, rng.randfn(0.0, 0.2), rng.randi_range(5, 27))
			var t0 := rng.randi_range(8, 48)
			out.strokes = [[t0, true, s]]
			up = t0 + s.size() + hold_after
		"through":
			out.size = rng.randf_range(0.04, 0.45)
			var s := stroke(out.size, rng.randfn(0.0, 0.2), rng.randi_range(6, 30))
			var t0 := rng.randi_range(0, 3)
			out.strokes = [[t0, true, s]]
			up = t0 + s.size() + hold_after
		"sloppy", "drag":
			out.size = rng.randf_range(0.05, 0.4)
			var s := sloppy_stroke(out.size, rng.randf_range(-0.61, 0.61), rng.randi_range(4, 27))
			var t0 := rng.randi_range(0, 24) if family == "sloppy" else rng.randi_range(0, 12)
			out.strokes = [[t0, true, s]]
			up = t0 + s.size() + hold_after
	if scope:
		# The scope comes in first (about 0.3 s), then the thumb drags, then lets go: one shot.
		var settle := rng.randi_range(16, 24)
		var last := down + settle
		for st: Array in out.strokes:
			if bool(st[1]):
				st[0] = maxi(int(st[0]), down + settle)
				last = maxi(last, int(st[0]) + (int(st[4]) if st.size() > 4 else (st[2] as Array).size()))
		up = down + settle if family == "tap" or family == "hold" else maxi(up, last + rng.randi_range(2, 6))
	if family in KILL_FAMILIES:
		var end := roundi(KILL_S * 60.0)
		out.fires = [[down, up if scope else end]]
		var t := up
		while scope and t < end:
			var next := t + roundi(float(p.weapon().def.interval) * 60.0) + rng.randi_range(6, 15)
			var hold := rng.randi_range(16, 24)
			out.fires.append([next, next + hold])
			t = next + hold
		out.len = end + 1
		return out
	out.fires = [[down, up]]
	out.len = up + 1
	return out


## One of GESTURES as a plan (make()'s form; "plain": played exactly).
func gesture(gesture_name: String) -> Dictionary:
	var g: Array = GESTURES[gesture_name]
	var ticks := maxi(roundi(float(g[2]) * 60.0), 1)
	var out := {"family": gesture_name, "fires": [[0, ticks]], "strokes": [], "comp": 0.0, "size": float(g[0]),
		"len": ticks + 1, "plain": true}
	if float(g[0]) != 0.0 or float(g[1]) != 0.0:
		var moves: Array[Vector2] = []
		for _i in ticks:
			moves.append(Vector2(float(g[1]), float(g[0])) / ticks)
		out.strokes = [[0, true, moves]]
	return out


## Starts playing `press` (make()) at `who`.
func start(press: Dictionary, who: Fighter) -> void:
	plan = press
	target = who
	tick = 0
	fire_held = false
	area_held = false
	dragged = false
	_seen.clear()
	_delay = rng.randi_range(7, 12)
	_gain = rng.randf_range(0.08, 0.18)
	_tremor = rng.randf_range(0.15, 0.45) * vh / 720.0      # (0.2-0.7 of a phone's pixels)


## Forgets what the thumb saw (a new look at the target begins).
func reset() -> void:
	_seen.clear()


## Plays this tick of the press (call it before the physics tick: the player reads the input in
## its tick). False once the press is over (FIRE let go, the look area's finger up).
func step() -> bool:
	if tick >= int(plan.len) or target == null or not is_instance_valid(target):
		stop()
		return false
	_seen.append(chest_seen())
	if _seen.size() > 16:
		_seen.pop_front()
	var want := false
	for f: Array in plan.fires:
		want = want or (tick >= int(f[0]) and tick < int(f[1]))
	if want and not fire_held:
		p.set_firing(true)
		fire_held = true
		_fire_pos = Vector2.ZERO
		_fire_grid = Vector2.ZERO
	elif fire_held and not want:
		p.set_firing(false)
		fire_held = false
	var on_fire := Vector2.ZERO
	var on_area := Vector2.ZERO
	for st: Array in plan.strokes:
		var s0 := int(st[0])
		if tick == s0 and st.size() > 4 and (st[2] as Array).is_empty():
			# a flick: sized now (a scope that came in turns slower), for the middle of the head
			plan.size = head_drag() * float(st[3])
			st[2] = stroke(float(plan.size), rng.randfn(0.0, 0.17), int(st[4]))
		var moves: Array = st[2]
		if tick < s0 or tick >= s0 + moves.size():
			if not bool(st[1]) and tick == s0 + moves.size() and area_held:
				p.look_end()
				area_held = false
			continue
		var mv: Vector2 = moves[tick - s0]
		dragged = true
		if bool(st[1]):
			on_fire += Vector2(mv.x, -mv.y) * vh
		else:
			if not area_held:
				p.look_begin()
				area_held = true
				_area_pos = Vector2.ZERO
				_area_grid = Vector2.ZERO
			on_area += Vector2(mv.x, -mv.y) * vh
	if fire_held and bool(plan.get("plain", false)):
		if on_fire != Vector2.ZERO:
			p.add_look(on_fire, true)
	elif fire_held:
		var seen: Vector2 = _seen[maxi(_seen.size() - 1 - _delay, 0)]
		var dpp := deg_per_px()
		if absf(seen.x) > 0.25:
			on_fire.x += seen.x * _gain / dpp
		var comp := float(plan.comp)
		if comp > 0.0 and not dragged and absf(seen.y) > 0.3:
			on_fire.y -= seen.y * comp * 0.12 / (dpp * float(Player.LOOK.pitch))
		on_fire += Vector2(rng.randfn(0.0, _tremor), rng.randfn(0.0, _tremor))
		_fire_pos += on_fire
		var g := (_fire_pos * _grid).round() / _grid
		if g != _fire_grid:
			p.add_look(g - _fire_grid, true)
			_fire_grid = g
	if area_held and on_area != Vector2.ZERO:
		_area_pos += on_area
		var ga := (_area_pos * _grid).round() / _grid
		if ga != _area_grid:
			p.add_look(ga - _area_grid, false)
			_area_grid = ga
	tick += 1
	return true


## Lets go: FIRE up (as a player's thumb, so a waiting first shot still leaves), the look area's
## finger up.
func stop() -> void:
	if fire_held:
		p.set_firing(false)
		fire_held = false
	if area_held:
		p.look_end()
		area_held = false


## The target's chest as the player sees it: degrees right of and over the crosshair (the camera as
## drawn, its kick included).
func chest_seen() -> Vector2:
	var xf := p.camera.global_transform
	var d := target.chest_position() - xf.origin
	var z := maxf(d.dot(-xf.basis.z), 0.01)
	return Vector2(rad_to_deg(atan2(d.dot(xf.basis.x), z)), rad_to_deg(atan2(d.dot(xf.basis.y), z)))


## The look area's finger turns the view toward `point` as a player's thumb does (a free stroke:
## look_begin when it goes down), at most `max_rate` screen heights a tick, after what it saw
## `delay` ticks ago; returns how far off the point still is (degrees). Lift it with stop().
func turn_to(point: Vector3, max_rate := 0.03, delay := 6) -> float:
	var xf := p.camera.global_transform
	var d := point - xf.origin
	var z := d.dot(-xf.basis.z)
	var now := Vector2(rad_to_deg(atan2(d.dot(xf.basis.x), maxf(z, 0.01))), rad_to_deg(atan2(d.dot(xf.basis.y), maxf(z, 0.01))))
	if z <= 0.01:
		now = Vector2(180.0 if d.dot(xf.basis.x) >= 0.0 else -180.0, 0.0)
	_seen.append(now)
	if _seen.size() > 16:
		_seen.pop_front()
	var seen: Vector2 = _seen[maxi(_seen.size() - 1 - delay, 0)]
	if not area_held:
		p.look_begin()
		area_held = true
		_area_pos = Vector2.ZERO
		_area_grid = Vector2.ZERO
	var dpp := deg_per_px()
	# The view turns 0.1 of what the eye saw a tick (with a 5-8 tick delay that overshoots by a
	# tenth to a third and settles in about 10 ticks): the finger moves that much over the look's
	# rate where the stroke is now (Player.LOOK.curve: slow for its first part).
	var want := Vector2(seen.x / dpp, -seen.y / (dpp * float(Player.LOOK.pitch))) * 0.1
	var d0 := _area_pos.length() / maxf(vh, 1.0)
	var move := want
	for _i in 2:
		var d1 := (_area_pos + move).length() / maxf(vh, 1.0)
		var r := (Player.look_travel(d1) - Player.look_travel(d0)) / (d1 - d0) if absf(d1 - d0) > 1e-4 \
			else (Player.look_travel(d0 + 0.001) - Player.look_travel(d0)) / 0.001
		move = want / maxf(r, 0.1)
	move = move.limit_length(max_rate * vh)
	var shake := 0.3 * vh / 720.0
	_area_pos += move + Vector2(rng.randfn(0.0, shake), rng.randfn(0.0, shake))
	var ga := (_area_pos * _grid).round() / _grid
	if ga != _area_grid:
		p.add_look(ga - _area_grid, false)
		_area_grid = ga
	return now.length()
