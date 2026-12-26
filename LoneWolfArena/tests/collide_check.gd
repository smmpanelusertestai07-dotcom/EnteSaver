extends Node
## Bodies never end up inside the map, walls, props or each other (headless is fine; its clocks are
## the physics ticks, so --fixed-fps 60 runs it as fast as the machine goes, as tools/qa/run_checks.sh does):
##   godot --headless --fixed-fps 60 --path . -- --autotest=script:res://tests/collide_check.gd
## In the TRAINING GROUND, on a stage of its own built beside the map (a wall, a corner, a doorway,
## stairs, a crate and a barrel, a low shelf, a thin wall, a slope, another fighter, a thin corner):
## - at each spot the player goes stand -> prone -> stand and stand -> crouch -> stand (the HUD's
##   buttons), jumps into what is there, and slides along it (the stick at an angle into it)
##   standing, crouched and prone (stairs and slope: up and down them): after every physics tick its
##   movement capsule (and lying, its pads) overlaps nothing by PEN_MAX or more, its feet stay on
##   the near side of what it pressed against (no pass-through), the drawn body never jumps more
##   than POP_MAX in a tick without the stick, and a stance with no room is refused with nothing
##   moved (lying down in a tight corner: then it lies down a step out of it; lying under the low
##   shelf, standing up, crouching and JUMP are refused, NO ROOM, until it crawls out); also on top of
##   another fighter, and a fighter knocked down against a wall and in a tight corner, a thick one
##   and a thin one, lying every way (no room there: it falls out to where it fits, never through
##   a wall, then lies still);
## - lying, the aim swung back over the own legs (the lying body turns slower than the aim), QUICK
##   WALL: it stands past the legs and the player is never in it nor moved by it; with the stage's
##   wall too near behind the legs for one, none (and none spent);
## - the other phone's QUICK WALL arriving on the player (on the map: standing, lying across and
##   along its way, and with the one who put it down or another wall right behind the spot): it
##   stands clear of the player, moved at most ShieldWall.SHIFT_MAX along its way (toward the one who
##   put it down where it can, never into that one's fighter nor across another wall), or there is
##   none; the player is never in it nor moved;
## - lying, the aim swung back over the own legs and the trigger held: no shot until the lying body
##   has turned to within Fighter.PRONE_FIRE_CONE of the aim, the gun turned toward it as far as
##   that; then every shot with the gun along the aim, its muzzle out in front; with two fighters at
##   the legs' sides (no room to turn) no shot at all;
## - a bot comes to revive a teammate knocked down on the slope from below, its lying legs between
##   them: it stops within reach to revive (the legs hold it off 1.57 m away on the floor);
## - the player walks into the training dummy, a bot and the other phone's fighter (a RemoteFighter
##   put where its states say), standing, crouched and prone, head on and off centre, and into the
##   dummy lying prone: no overlap after any tick, never through (head on it stops on its side);
##   bots walk into each other head on, off centre, four into one spot, one crawling: the same;
##   and the TRAINING SQUAD's pile-up (one sliding along a second as a third runs into it from
##   behind, squeezed between the two; the last tick of a run that failed, replayed and played on,
##   heading five ways, walking and sprinting) and its step down (one stepping down the first stair
##   into one running at it, the way back over the stair's edge: another failed run's last tick, on
##   the stage, heading nine ways): the same;
## - the other phone's fighter's states come into the standing player and stop inside it: the
##   player is eased out (at most Fighter.SOFT_PUSH a tick: a light push, no jerk) to no overlap,
##   on its own side;
## - the other phone's fighter lying down on the slope (down, up and across it): it leans with the
##   slope as on its phone, its pads never in the slope, within PAD_OFF of its phone's;
## - online, two phones in one (the other phone's fighter run by the same code on a copy of the
##   stage, each phone drawing the other from its states, 20 a second, 0 to 1000 ms on the way):
##   the two run and sprint head on at each other (at 1000 ms also with the fists in hand, as fast as
##   anyone runs): they stop where they really touch, never pass
##   through each other on either phone, neither comes deeper than SHOW_MAX into the other (really,
##   or as drawn on either phone), they end up within MEET_MAX of touching, and the player is
##   never pushed back harder than a light push; with the trip up to 250 ms longer than the phones
##   take it to be (their guess of it is all they have: half the round trip, and one way may take
##   longer than the other), the same with SHOW_OFF_MAX; from rest a step apart, both at once (a
##   blind start: neither sees the other move before they meet), 100 ms on the way: never through;
## - TRAINING SQUAD's bots playing on their own (4 v 4, everyone invulnerable) for SQUAD_S: no
##   living fighter overlaps the map, a wall or another by PEN_MAX after any tick.
## Prints "COLLIDE CHECK DONE bad=N" and exits with N.

const STAND := Fighter.Stance.STAND
const CROUCH := Fighter.Stance.CROUCH
const PRONE := Fighter.Stance.PRONE
const PEN_MAX := 0.01            # m: the deepest overlap allowed (contacts rest within a millimetre)
const POP_MAX := 0.05            # m a tick the drawn body may move without the stick (a nudge eases over)
const SQUAD_S := 20.0
const SHOW_MAX := 0.12           # m: online, the deepest the other phone's fighter may be drawn into one
const MEET_MAX := 0.15           # m: online, how far apart two that ran into each other may stop
const PAD_OFF := 0.03            # m: online, how far the other phone's fighter's lying pads may be from its phone's
const SEEN_START := 10.0         # m: online, how far apart two start their run at each other
const SHOW_OFF_MAX := 0.2        # m: the same as SHOW_MAX with the trip up to 250 ms longer than the phones take it to be
const SOLID := Fighter.MASK_ROOM | Fighter.LAYER_BODY | Fighter.LAYER_PUPPET
## The stage: beside the map (whose floor ends long before), on a floor of its own.
const O := Vector3(150.0, 0.0, 150.0)
## Each spot: where the player stands (feet, from O) facing `yaw`; `face`/`n`/`half`: the near face
## of what it presses against (a point on it from O, its outward normal, how far it reaches to either
## side of that point; no normal: nothing to press through); `moves`: [stick, ticks] each, run from
## the spot standing, crouched and prone (the stick is camera-relative: y up = ahead); `tight`: no
## room for the lying body within Fighter.NUDGE_MAX (lying down is refused there: it lies down a
## step out).
const SPOTS := [
	{"name": "wall", "at": Vector3(0.0, 0.0, -1.63), "yaw": 0.0, "face": Vector3(0, 0, -2), "n": Vector3(0, 0, 1), "half": 6.0,
		"moves": [[Vector2(0.7, 0.7), 45], [Vector2(-0.7, 0.7), 45]]},
	{"name": "wall at the back", "at": Vector3(-1.5, 0.0, -1.63), "yaw": PI, "face": Vector3(0, 0, -2), "n": Vector3(0, 0, 1), "half": 6.0,
		"moves": [[Vector2(0.7, -0.7), 45]]},
	{"name": "wall at the right", "at": Vector3(1.5, 0.0, -1.63), "yaw": PI / 2.0, "face": Vector3(0, 0, -2), "n": Vector3(0, 0, 1), "half": 6.0,
		"moves": [[Vector2(0.7, 0.7), 45]]},
	{"name": "corner", "at": Vector3(7.87, 0.0, -1.63), "yaw": PI / 4.0, "face": Vector3(7.5, 0, -2), "n": Vector3(0.7071, 0, 0.7071), "half": 0.5,
		"moves": [[Vector2(0.0, 1.0), 45], [Vector2(0.7, 0.7), 45], [Vector2(-0.7, 0.7), 45]], "tight": true},
	{"name": "doorway, through it", "at": Vector3(20.0, 0.0, -1.5), "yaw": 0.0, "face": Vector3(), "n": Vector3(),
		"moves": [[Vector2(0.0, 1.0), 60], [Vector2(0.0, -1.0), 60]]},
	{"name": "doorway, across it", "at": Vector3(20.0, 0.0, -2.15), "yaw": PI / 2.0, "face": Vector3(), "n": Vector3(),
		"moves": [[Vector2(0.0, 1.0), 40], [Vector2(0.0, -1.0), 40]]},
	{"name": "stairs, facing up", "at": Vector3(30.0, 0.45, -2.225), "yaw": 0.0, "face": Vector3(), "n": Vector3(),
		"moves": [[Vector2(0.0, 1.0), 70], [Vector2(0.0, -1.0), 70]]},
	{"name": "stairs, across", "at": Vector3(30.0, 0.45, -2.225), "yaw": PI / 2.0, "face": Vector3(), "n": Vector3(),
		"moves": [[Vector2(0.7, 0.7), 45], [Vector2(-0.7, -0.7), 45]]},
	{"name": "crate", "at": Vector3(40.0, 0.0, -1.63), "yaw": 0.0, "face": Vector3(40, 0, -2), "n": Vector3(0, 0, 1), "half": 0.5,
		"moves": [[Vector2(0.7, 0.7), 45], [Vector2(-0.7, 0.7), 45]]},
	{"name": "barrel", "at": Vector3(43.17, 0.0, -2.4), "yaw": PI / 2.0, "face": Vector3(), "n": Vector3(),
		"moves": [[Vector2(0.5, 0.85), 45], [Vector2(-0.5, 0.85), 45]]},
	{"name": "shelf edge", "at": Vector3(50.0, 0.0, -1.63), "yaw": 0.0, "face": Vector3(50, 0, -3), "n": Vector3(0, 0, 1), "half": 2.0,
		"moves": [[Vector2(0.0, 1.0), 60], [Vector2(0.7, 0.7), 45]]},
	{"name": "thin wall", "at": Vector3(60.0, 0.0, -1.63), "yaw": 0.0, "face": Vector3(60, 0, -2), "n": Vector3(0, 0, 1), "half": 4.0,
		"moves": [[Vector2(0.7, 0.7), 45], [Vector2(0.0, 1.0), 30]]},
	{"name": "slope, facing up", "at": Vector3(70.0, 0.85, -3.9), "yaw": 0.0, "face": Vector3(), "n": Vector3(),
		"moves": [[Vector2(0.0, 1.0), 60], [Vector2(0.0, -1.0), 60]]},
	{"name": "slope, across", "at": Vector3(70.0, 0.85, -3.9), "yaw": PI / 2.0, "face": Vector3(), "n": Vector3(),
		"moves": [[Vector2(0.7, 0.7), 45], [Vector2(-0.7, -0.7), 45]]},
	{"name": "another fighter", "at": Vector3(80.0, 0.0, -1.27), "yaw": 0.0, "face": Vector3(), "n": Vector3(),
		"moves": [[Vector2(0.0, 1.0), 45], [Vector2(0.7, 0.7), 45]]},
]
const FIGHTER_SPOT := Vector3(80.0, 0.0, -2.0)       # the still bot the "another fighter" spot is beside

var bad := 0
var at: Node
var arena: Node
var p: Player
var dummy: Bot
var stage: Node3D
var still_bot: Bot
var _case := ""
var _pen := 0.0
var _pen_what := ""
var _pop := 0.0
var _last_drawn := Vector3.INF
var _crossed := ""
var _trail := {}                 # fighter -> its last few ticks (shown with an overlap)
var _only: PackedStringArray     # LW_COLLIDE_ONLY="spots squad": only those parts (all when empty)
var _home := Vector3.ZERO        # the player's spawn on the map (FIGHT's start): the other phone's walls land on the map only


## A bot whose AI is its team errand alone (it comes to revive a knocked teammate in `allies`),
## walking straight there (no navigation on the stage).
class Reviver extends Bot:
	func _think(delta: float) -> void:
		nav_ready = false
		if not _team_errand(delta, false):
			move_dir = Vector2.ZERO


## A bot without its AI (its movement as any bot's): walks straight at `goal`; none: stands still.
class Walker extends Bot:
	var goal := Vector3.INF

	func _think(_delta: float) -> void:
		if goal == Vector3.INF:
			move_dir = Vector2.ZERO
			return
		var to := goal - global_position
		to.y = 0.0
		if to.length() < 0.15:
			move_dir = Vector2.ZERO
			return
		aim_yaw = atan2(-to.x, -to.z)
		move_dir = Vector2(0, 1)


## The other phone's fighter as this check's two phones in one have it: its states drawn by the
## physics ticks' clock (60 a second) rather than the wall clock, so a latency is as many ticks
## however busy the machine is.
class TickPuppet extends RemoteFighter:
	func _clock_ms() -> float:
		return float(Engine.get_physics_frames()) * 1000.0 / 60.0


func run(autotest: Node) -> int:
	at = autotest
	Game.practice = true
	Game.goto_arena()
	await at.wait(0.6)
	arena = get_tree().current_scene
	var guard := 0.0
	while int(arena.get("phase")) != 1 and guard < 40.0:
		if int(arena.get("phase")) == 0 and float(arena.get("prep_left")) > 0.6:
			arena.set("prep_left", 0.5)
		await at.wait(0.1)
		guard += 0.1
	p = arena.get("player")
	dummy = arena.get("bot")
	_expect(p != null and dummy != null and int(arena.get("phase")) == 1, "the TRAINING GROUND reached FIGHT")
	if p == null or dummy == null or int(arena.get("phase")) != 1:
		return _done()
	p.invulnerable = true
	dummy.invulnerable = true
	_home = p.global_position
	_expect(dummy.frozen, "the training dummy stands still (frozen)")
	_only = OS.get_environment("LW_COLLIDE_ONLY").split(" ", false)
	_build_stage()
	still_bot = _walker("STILL BOT", FIGHTER_SPOT, PI)
	await _tick(5)
	if _part("spots"):
		for spot: Dictionary in SPOTS:
			await _spot(spot)
	if _part("shelf"):
		await _shelf()
	if _part("top"):
		await _on_top()
	if _part("knock"):
		await _knocked_at_wall()
		await _knocked_in_corners()
	if _part("wall"):
		await _own_wall()
	if _part("netwall"):
		await _remote_wall()
	if _part("fire"):
		await _prone_fire()
	if _part("revive"):
		await _revive_on_slope()
	still_bot.queue_free()
	await _tick(3)
	if _part("bodies"):
		await _walk_into_bodies()
	if _part("bots"):
		await _bots_into_each_other()
		await _pile_up()
		await _step_down()
	if _part("puppet"):
		await _puppet_comes_in()
		await _puppet_on_slope()
	if _part("p2p"):
		await _two_phones()
	if _part("squad"):
		await _squad()
	return _done()


func _part(nm: String) -> bool:
	return _only.is_empty() or nm in _only


func _done() -> int:
	at.log_line("pushes out of the map after a move (Fighter.room_fixes): %d" % Fighter.room_fixes)
	at.log_line("COLLIDE CHECK DONE bad=%d" % bad)
	return bad


func _expect(ok: bool, what: String) -> void:
	if not ok:
		bad += 1
	at.log_line(("ok   " if ok else "FAIL ") + what)


func _tick(n := 1) -> void:
	for i in n:
		await get_tree().physics_frame


# ---------------------------------------------------------------- the stage

func _build_stage() -> void:
	stage = Node3D.new()
	stage.name = "CollideStage"
	arena.add_child(stage)
	_box(Vector3(40, -0.5, 0), Vector3(110, 1, 40))                      # its floor
	# wall (face z = -2)
	_box(Vector3(0, 1.5, -2.25), Vector3(12, 3, 0.5))
	# corner (faces z = -2 and x = 7.5)
	_box(Vector3(10.5, 1.5, -2.25), Vector3(6, 3, 0.5))
	_box(Vector3(7.25, 1.5, 0.5), Vector3(0.5, 3, 5))
	# doorway: 1 m wide, 2.1 m high, in a 0.3 m wall (faces z = -2 and -2.3)
	_box(Vector3(16.75, 1.5, -2.15), Vector3(5.5, 3, 0.3))
	_box(Vector3(23.25, 1.5, -2.15), Vector3(5.5, 3, 0.3))
	_box(Vector3(20, 2.55, -2.15), Vector3(1.0, 0.9, 0.3))
	# stairs: 8 steps of 0.1 m up 0.35 m each toward -z from z = -1, then a landing at 0.8 m
	for k in range(1, 9):
		_box(Vector3(30, 0.05 * k, -1.0 - 0.35 * (k - 0.5)), Vector3(3, 0.1 * k, 0.35))
	_box(Vector3(30, 0.4, -5.3), Vector3(3, 0.8, 3))
	# a crate (face z = -2) and a barrel
	_box(Vector3(40, 0.5, -2.5), Vector3(1, 1, 1))
	_barrel(Vector3(42.5, 0.5, -2.4), 0.3, 1.0)
	# a low shelf off a wall: 0.9-1.0 m up, 0.8 m deep (room to lie under it, not to crouch)
	_box(Vector3(50, 1.5, -3.25), Vector3(5, 3, 0.5))
	_box(Vector3(50, 0.95, -2.6), Vector3(2, 0.1, 0.8))
	# a thin wall: 0.2 m
	_box(Vector3(60, 1.5, -2.1), Vector3(8, 3, 0.2))
	# a 15 degree slope rising toward -z from z = -1 (0.777 m up at z = -3.9)
	var a := deg_to_rad(15.0)
	_box(Vector3(70, 0.777 - 0.2 * cos(a), -3.9 - 0.2 * sin(a)), Vector3(3, 0.4, 6.4), Vector3(a, 0, 0))
	# a thin corner, a container's (walls 0.2 m; faces z = -2 and x = 86)
	_box(Vector3(89, 1.5, -2.1), Vector3(6, 3, 0.2))
	_box(Vector3(85.9, 1.5, 0.8), Vector3(0.2, 3, 6))


func _box(center: Vector3, size: Vector3, rot := Vector3.ZERO) -> void:
	var shape := BoxShape3D.new()
	shape.size = size
	_solid(shape, Transform3D(Basis.from_euler(rot), O + center))


func _barrel(center: Vector3, r: float, h: float) -> void:
	var shape := CylinderShape3D.new()
	shape.radius = r
	shape.height = h
	_solid(shape, Transform3D(Basis.IDENTITY, O + center))


func _solid(shape: Shape3D, xf: Transform3D) -> void:
	var body := StaticBody3D.new()
	body.collision_layer = Fighter.LAYER_WORLD
	body.collision_mask = 0
	var cs := CollisionShape3D.new()
	cs.shape = shape
	body.add_child(cs)
	stage.add_child(body)
	body.global_transform = xf


func _walker(nm: String, local: Vector3, yaw := 0.0) -> Walker:
	var w := Walker.new()
	w.name = nm.replace(" ", "")
	w.display_name = nm
	arena.add_child(w)
	w.global_position = O + local
	w.setup_fighter("default", Weapons.DEFAULT_PICK)
	w.invulnerable = true
	w.aim_yaw = yaw
	w.rotation.y = yaw
	return w


func _puppet(nm: String, local: Vector3) -> RemoteFighter:
	var r := RemoteFighter.new()
	r.name = nm.replace(" ", "")
	r.display_name = nm
	arena.add_child(r)
	r.global_position = O + local
	r.setup_fighter("default", Weapons.DEFAULT_PICK)
	r.invulnerable = true
	return r


## The other phone's state for puppet r: standing at `pos` (world) facing `yaw` in stance `st`.
func _feed(r: RemoteFighter, pos: Vector3, yaw: float, st := 0) -> void:
	r.apply_state(PackedFloat32Array([pos.x, pos.y, pos.z, yaw, 0.0, float(st), 8.0, 0.0, 200.0, 1.0]), Time.get_ticks_msec())


# ---------------------------------------------------------------- measuring

## The deepest overlap (m) of f's body (its movement capsule, lying also its pads) with the map, the
## walls and the other fighters, as the physics server has them (taken at the start of a tick: every
## body where the last one left it), and what it is in.
func _overlap(f: Fighter) -> Array:
	if not f.alive or f.collision_layer == 0 or not f.is_inside_tree():
		return [0.0, ""]
	var space := f.get_world_3d().direct_space_state
	var deepest := 0.0
	var what := ""
	var shapes: Array = [f._collider]
	for pad: CollisionShape3D in f._pads:
		if not pad.disabled:
			shapes.append(pad)
	for cs: CollisionShape3D in shapes:
		var q := PhysicsShapeQueryParameters3D.new()
		q.shape = cs.shape
		q.transform = cs.global_transform
		q.collision_mask = SOLID
		q.exclude = [f.get_rid()]
		q.margin = 0.0
		var pts := space.collide_shape(q, 32)
		for i in range(0, pts.size() - 1, 2):
			var d := (pts[i] as Vector3).distance_to(pts[i + 1])
			if d > deepest:
				deepest = d
				what = "%s's %s" % [f.display_name, cs.name]
				if d >= PEN_MAX:
					what += " in " + _names(space, q)
	return [deepest, what]


func _names(space: PhysicsDirectSpaceState3D, q: PhysicsShapeQueryParameters3D) -> String:
	var out: Array = []
	for h: Dictionary in space.intersect_shape(q, 8):
		var c: Object = h.get("collider")
		var nm := "?"
		if c is Fighter:
			nm = (c as Fighter).display_name
		elif c is ShieldWall:
			nm = "a wall"
		elif c is Node:
			nm = String((c as Node).name)
			if (c as Node).get_parent() == stage:
				nm = "the stage at %s" % str(((c as Node3D).global_position - O).snapped(Vector3.ONE * 0.01))
		out.append(nm)
	return ", ".join(out)


func _begin(tag: String) -> void:
	_case = tag
	_pen = 0.0
	_pen_what = ""
	_pop = 0.0
	_last_drawn = Vector3.INF
	_crossed = ""
	_trail.clear()


## Takes the overlaps of `who` now into the case's worst, and the player's drawn step when `still`.
func _measure(who: Array, still := false) -> void:
	var found: Array = []
	for f: Fighter in who:
		if not is_instance_valid(f):
			continue
		var o := _overlap(f)
		var trail: Array = _trail.get(f, [])
		trail.append("%s %s yaw %.2f v %s %s%s" % [str((f.global_position - O).snapped(Vector3.ONE * 0.001)), ["stand", "crouch", "prone"][int(f.stance)],
			f.prone_yaw if f.prone else f.aim_yaw, str(f.velocity.snapped(Vector3.ONE * 0.01)), "floor" if f.is_on_floor() else "air",
			" pen %.3f" % float(o[0]) if float(o[0]) > 0.001 else ""])
		if trail.size() > 6:
			trail.pop_front()
		_trail[f] = trail
		if float(o[0]) >= PEN_MAX and _pen < PEN_MAX and found.is_empty():
			found = [f, String(o[1])]
		if float(o[0]) > _pen:
			_pen = float(o[0])
			_pen_what = String(o[1])
	if not found.is_empty():
		# the first overlap of the case: the ticks before, of it and of every fighter near it
		var f0: Fighter = found[0]
		at.log_line("  %s (positions from the stage's corner; the squad's from it too)" % found[1])
		for f: Fighter in who:
			if is_instance_valid(f) and f.global_position.distance_to(f0.global_position) < 3.0:
				at.log_line("    %s:\n      %s" % [f.display_name, "\n      ".join(_trail.get(f, []))])
	if still and p in who:
		var d := p.drawn_position()
		if _last_drawn != Vector3.INF:
			_pop = maxf(_pop, d.distance_to(_last_drawn))
		_last_drawn = d
	else:
		_last_drawn = Vector3.INF


## Runs `ticks` physics ticks: `input` (the HUD's part: the stick, a button) right before each, the
## overlaps of `who` right after each (still: the stick left alone, the drawn body's step counts;
## spot: the player's feet stay on its near side, else _crossed says where).
func _run(ticks: int, who: Array, input := Callable(), still := false, spot := {}) -> void:
	for i in ticks + 1:
		await get_tree().physics_frame
		_measure(who, still)
		if not spot.is_empty() and _crossed == "" and not _near_side(p, spot):
			_crossed = ", THROUGH it at tick %d: feet at %s" % [i, str((p.global_position - O).snapped(Vector3.ONE * 0.01))]
		if input.is_valid() and i < ticks:
			input.call(i)


func _end(extra_ok := true, extra := "") -> void:
	_expect(_pen < PEN_MAX and extra_ok, "%s: deepest overlap %.4f m%s%s" % [_case, _pen,
		(" (%s)" % _pen_what) if _pen >= PEN_MAX else "", extra])


## Puts f at `pos` (world feet) facing `yaw`, standing, still.
func _place(f: Fighter, pos: Vector3, yaw: float) -> void:
	f.move_dir = Vector2.ZERO
	f.sprinting = false
	f.want_jump = false
	if f.stance != STAND:
		f.set_stance(STAND, true, true)
	f.global_position = pos
	f.velocity = Vector3.ZERO
	f.aim_yaw = yaw
	f.aim_pitch = 0.0
	f.rotation.y = yaw
	f.prone_yaw = yaw
	f.body_turn = 0.0
	if f is Player:
		(f as Player).face_aim()


## The player's stick for the next tick (the HUD's joystick: camera-relative, y ahead).
func _stick(v: Vector2) -> Callable:
	return func(_i: int) -> void:
		p.move_dir = v


# ---------------------------------------------------------------- the spots

## One spot: stance changes, a jump, and its moves in each stance (see SPOTS).
func _spot(spot: Dictionary) -> void:
	var nm := String(spot.name)
	var pos: Vector3 = O + (spot.at as Vector3)
	var yaw := float(spot.yaw)
	_place(p, pos, yaw)
	await _tick(20)
	# stand -> prone -> stand, then crouch and up (the HUD's buttons). Where the lying body has no
	# room (a tight corner: it would need more than Fighter.NUDGE_MAX), lying down is refused with
	# nothing moved; the player then lies down a step out of it, as a player would.
	var lay: bool = await _stance_case("%s: prone" % nm, spot, "prone", STAND, PRONE)
	if not lay:
		_expect(bool(spot.get("tight", false)), "%s: lying down refused only where the lying body has no room (a tight corner)" % nm)
		_begin("%s: a step out to lie down" % nm)
		var out := await _step_out(spot, pos, yaw)
		_end(out >= 0.0, ", %.2f m out" % out if out >= 0.0 else ", no room within 0.75 m")
		await _stance_case("%s: prone, a step out" % nm, spot, "prone", STAND, PRONE)
	for step: Array in [["stand up from prone", "prone", PRONE, STAND], ["crouch", "crouch", STAND, CROUCH],
			["stand up from the crouch", "crouch", CROUCH, STAND]]:
		await _stance_case("%s: %s" % [nm, step[0]], spot, step[1], step[2], step[3])
	# a jump into it (or ahead)
	_begin("%s: jump" % nm)
	var into: Vector2 = (spot.moves[0] as Array)[0]
	var jump := func(i: int) -> void:
		p.move_dir = into
		if i == 0:
			p.do_jump()
	await _run(70, [p, still_bot], jump, false, spot)
	_end(_crossed == "", _side_note(p, spot) + _crossed)
	# its moves, standing, crouched and prone
	for st: int in [STAND, CROUCH, PRONE]:
		for mv: Array in spot.moves:
			_place(p, pos, yaw)
			await _tick(10)
			if st != STAND and not _take(st) and st == PRONE:
				await _step_out(spot, pos, yaw)          # (no room to lie down right there)
				_take(st)
			if st != STAND:
				await _tick(30)
			_begin("%s: %s, the stick at %s for %d ticks" % [nm, ["standing", "crouched", "prone"][st], str(mv[0]), int(mv[1])])
			var took := int(p.stance) == st
			await _run(int(mv[1]), [p, still_bot], _stick(mv[0]), false, spot)
			p.move_dir = Vector2.ZERO
			_end(took and _crossed == "", _side_note(p, spot) + _crossed + ("" if took else ", never %s" % ["standing", "crouched", "prone"][st]))
	p.move_dir = Vector2.ZERO


## The player put standing at the nearest point out from `pos` along the spot's face normal (0.15 m
## steps, at most 0.75 m) where its lying body has room (Fighter.stance_plan): how far out; -1: none.
func _step_out(spot: Dictionary, pos: Vector3, yaw: float) -> float:
	var n: Vector3 = spot.get("n", Vector3.ZERO)
	if n != Vector3.ZERO:
		for k: float in [0.15, 0.3, 0.45, 0.6, 0.75]:
			_place(p, pos + n * k, yaw)
			await _tick(10)
			if not p.stance_plan(PRONE).is_empty():
				return k
	_place(p, pos, yaw)
	await _tick(10)
	return -1.0


## From stance `from`, presses the HUD's `button` ("prone" or "crouch"), which takes the player to
## stance `want`, and checks the ticks after: no overlap, no pop of the drawn body; refused (no
## room), the body has not moved. True when the player took `want`.
func _stance_case(tag: String, spot: Dictionary, button: String, from: int, want: int) -> bool:
	_begin(tag)
	var names := ["standing", "crouched", "prone"]
	if int(p.stance) != from:
		_end(false, ", not %s to begin with but %s" % [names[from], names[int(p.stance)]])
		return false
	var before := p.global_position
	await get_tree().physics_frame
	var given := p.toggle_prone() if button == "prone" else p.toggle_crouch()
	await _run(40, [p, still_bot], Callable(), true)
	var ok := _pop <= POP_MAX and _near_side(p, spot)
	var note := ", drawn step at most %.3f m" % _pop
	if given:
		ok = ok and int(p.stance) == want
		note += ", %s, moved %.2f m" % [names[int(p.stance)], before.distance_to(p.global_position)]
	else:
		ok = ok and int(p.stance) == from and before.distance_to(p.global_position) < 0.02
		note += ", refused (no room): still %s, moved %.3f m" % [names[int(p.stance)], before.distance_to(p.global_position)]
	_end(ok, note + _side_note(p, spot))
	return given and int(p.stance) == want


## Takes stance st with the HUD's buttons: false when refused (no room).
func _take(st: int) -> bool:
	if st == PRONE:
		return p.toggle_prone()
	if st == CROUCH:
		return p.toggle_crouch()
	return true


## The feet stay on the near side of the face the spot presses against (never through it); round
## its end is not through it.
func _near_side(f: Fighter, spot: Dictionary) -> bool:
	var n: Vector3 = spot.get("n", Vector3.ZERO)
	if n == Vector3.ZERO:
		return true
	var rel := f.global_position - (O + (spot.face as Vector3))
	return rel.dot(n) > 0.0 or absf(rel.dot(n.cross(Vector3.UP).normalized())) > float(spot.half)


func _side_note(f: Fighter, spot: Dictionary) -> String:
	var n: Vector3 = spot.get("n", Vector3.ZERO)
	if n == Vector3.ZERO:
		return ""
	return ", feet %.2f m off the face" % (f.global_position - (O + (spot.face as Vector3))).dot(n)


## Under the low shelf: prone fits, crawling under it works, getting up is refused there (no room,
## nothing moved), and once crawled out the body stands up.
func _shelf() -> void:
	var under := {"face": Vector3(50, 0, -3), "n": Vector3(0, 0, 1), "half": 2.0}
	_place(p, O + Vector3(50, 0, -1.3), 0.0)
	await _tick(15)
	_take(PRONE)
	await _tick(30)
	_begin("shelf: crawling in under it")
	await _run(90, [p], _stick(Vector2(0, 1)))
	p.move_dir = Vector2.ZERO
	await _tick(5)
	var depth := p.global_position.z - O.z
	_end(int(p.stance) == PRONE and depth < -2.3 and _near_side(p, under), ", lying %.2f m in front of the wall at z -3" % (depth + 3.0))
	for st: int in [STAND, CROUCH]:
		_begin("shelf: %s under it" % ("standing up" if st == STAND else "crouching"))
		var before := p.global_position
		var given := p.toggle_prone() if st == STAND else p.toggle_crouch()
		await _run(20, [p], Callable(), true)
		_end(not given and int(p.stance) == PRONE and before.distance_to(p.global_position) < 0.02,
			", refused: %s, still prone: %s, moved %.3f m" % [str(not given), str(int(p.stance) == PRONE), before.distance_to(p.global_position)])
	# JUMP lying under it stands up first (Fighter._physics_process): refused the same, and told once
	_begin("shelf: JUMP under it")
	var told := [0]
	var tell := func(_s: int) -> void: told[0] += 1
	p.stance_refused.connect(tell)
	var at_jump := p.global_position
	p.do_jump()
	await _run(20, [p], Callable(), true)
	p.stance_refused.disconnect(tell)
	_end(int(p.stance) == PRONE and at_jump.distance_to(p.global_position) < 0.02 and int(told[0]) == 1 and _pop <= POP_MAX,
		", still prone: %s, moved %.3f m, NO ROOM told %d time(s)" % [str(int(p.stance) == PRONE), at_jump.distance_to(p.global_position), int(told[0])])
	_begin("shelf: crawling out and standing up")
	await _run(80, [p], _stick(Vector2(0, -1)))
	p.move_dir = Vector2.ZERO
	var given_up := p.toggle_prone()
	await _run(30, [p], Callable(), true)
	_end(given_up and int(p.stance) == STAND and _pop <= POP_MAX, ", stood up: %s, drawn step at most %.3f m" % [str(given_up), _pop])


## On top of another fighter (landed on its head): prone, then up again.
func _on_top() -> void:
	still_bot.global_position = O + FIGHTER_SPOT
	_place(p, O + FIGHTER_SPOT + Vector3(0.05, 1.85, 0.0), 0.0)
	_begin("on top of another fighter: landing on its head")
	await _run(30, [p, still_bot])
	_end()
	for step: Array in [["prone", PRONE], ["stand up", STAND]]:
		_begin("on top of another fighter: %s" % step[0])
		p.toggle_prone()
		await _run(60, [p, still_bot])
		_end(true, ", %s at %s" % [["standing", "crouched", "prone"][int(p.stance)], str((p.global_position - O).snapped(Vector3.ONE * 0.01))])
	_place(p, O + Vector3(84, 0, 0), 0.0)
	await _tick(5)


## A fighter knocked down against a wall lies where it fits (forced prone), and stays clear.
func _knocked_at_wall() -> void:
	var w := _walker("KNOCKED BOT", Vector3(-1.5, 0.0, -1.63), 0.0)
	w.team = 0
	await _tick(10)
	_begin("knocked down facing a wall")
	w.knock(null)
	await _run(60, [w])
	_end(w.knocked and int(w.stance) == PRONE and w.global_position.z - O.z > -2.0, ", knocked prone: %s, feet %.2f m off the wall" % [
		str(w.knocked and int(w.stance) == PRONE), w.global_position.z - O.z + 2.0])
	w.queue_free()
	await _tick(3)


## Knocked down in a tight corner, the corner's and a thin one (a container's), lying every way:
## the lying body has no room within Fighter.NUDGE_MAX there, so it falls out to where it fits (at
## most the last of Fighter.FORCE_REACH, along a clear way): never inside, never through a wall,
## then it lies still.
func _knocked_in_corners() -> void:
	for corner: Array in [["corner", Vector3(7.5, 0.0, -2.0)], ["thin corner", Vector3(86.0, 0.0, -2.0)]]:
		var c: Vector3 = corner[1]
		var spot := c + Vector3(0.37, 0.0, 0.37)
		for k in 8:
			var yaw := wrapf(PI / 4.0 + k * PI / 4.0, -PI, PI)
			var w := _walker("KNOCKED BOT", spot, yaw)
			w.team = 0
			await _tick(10)
			_begin("knocked down in the %s, facing %.2f" % [corner[0], yaw])
			w.knock(null)
			var lay := w.global_position
			var fell := Vector2(lay.x - O.x - spot.x, lay.z - O.z - spot.z).length()
			var seen := [0.0, ""]          # how far it moved after its fall; where it went through
			var watch := func(i: int) -> void:
				seen[0] = maxf(float(seen[0]), w.global_position.distance_to(lay))
				if String(seen[1]) == "" and (w.global_position.x - O.x <= c.x or w.global_position.z - O.z <= c.z):
					seen[1] = ", THROUGH a wall at tick %d" % i
			await _run(45, [w], watch)
			var down := w.knocked and int(w.stance) == PRONE
			_end(down and fell <= float(Fighter.FORCE_REACH.back()) + 0.01 and float(seen[0]) < 0.01 and String(seen[1]) == "",
				", knocked prone: %s, fell %.2f m, then moved %.3f m%s" % [str(down), fell, float(seen[0]), String(seen[1])])
			w.queue_free()
			await _tick(2)


# ---------------------------------------------------------------- a quick wall over the own legs

## The player lying along `yaw` at `local` (the HUD's PRONE button), the walls gone.
func _lie_down(local: Vector3, yaw: float) -> bool:
	for n in arena.get_children():
		if n is ShieldWall:
			n.queue_free()
	await _tick(1)
	_place(p, O + local, yaw)
	await _tick(10)
	p.toggle_prone()
	await _tick(40)
	return int(p.stance) == PRONE


## Lying along yaw 0, the aim swung back over the legs (the lying body turns at
## Fighter.PRONE_TURN_RATE, slower than the aim), looking down: QUICK WALL stands past the legs,
## along the aim, and the player is never in it nor moved by it. With the stage's wall right behind
## the legs there is no room past them: no wall, none spent, nothing moved.
func _own_wall() -> void:
	for pitch: float in [-0.9, -0.6, -0.3]:
		for aim: float in [PI, PI * 0.75]:
			var lying: bool = await _lie_down(Vector3(45, 0, 10), 0.0)
			_begin("quick wall lying along 0, the aim %.2f back over the legs, pitch %.2f" % [aim, pitch])
			p.shields = 3
			var before := p.global_position
			p.aim_yaw = aim
			p.aim_pitch = pitch
			p.rotation.y = aim
			var ok := p.quick_wall()
			var wall: ShieldWall = null
			for n in arena.get_children():
				if n is ShieldWall:
					wall = n
			await _run(30, [p])
			var fwd := Vector3(-sin(aim), 0.0, -cos(aim))
			var out := (wall.global_position - before).dot(fwd) if wall != null else 0.0
			var moved := before.distance_to(p.global_position)
			_end(lying and ok and wall != null and moved < 0.002 and out > 0.9,
				", lying %s, a wall %s %.2f m out along the aim, the player moved %.4f m" % [str(lying), str(ok and wall != null), out, moved])
	# the stage's wall (face z = -2) 1.3 m behind the feet: the legs reach 1.21 m, no room past them
	var down: bool = await _lie_down(Vector3(-3, 0, -0.7), PI)
	_begin("quick wall lying with the legs to a wall, the aim back at it")
	p.shields = 3
	var start := p.global_position
	p.aim_yaw = 0.0
	p.aim_pitch = -0.6
	p.rotation.y = 0.0
	var put := p.quick_wall()
	var walls := 0
	for n in arena.get_children():
		if n is ShieldWall:
			walls += 1
	await _run(10, [p])
	var went := start.distance_to(p.global_position)
	_end(down and not put and walls == 0 and p.shields == 3 and went < 0.002,
		", lying %s, a wall %s (%d), %d left, the player moved %.4f m" % [str(down), str(put), walls, p.shields, went])


## The other phone's QUICK WALL arrives where this phone's player is now (that phone put it down
## clear of the player as it drew it, a trip and more late, and the player came into the spot
## since): on the map, between the spawn and the dummy, put down from the dummy's side, its middle
## 0.1 m past the player's feet (ShieldWall.clear_spot). Standing, and lying across its way: it
## moves toward the one who put it down (the player stays behind it, as that phone has it). Lying
## along its way, legs toward the one who put it down (further than ShieldWall.SHIFT_MAX clears),
## and standing with the one who put it down (its fighter as drawn here) right behind the spot: it
## moves away, behind the player, never into that fighter. Standing with another wall right behind
## the spot (between it and the one who put it down): its middle crosses no wall nor anything of the
## map, so it moves away. Lying along its way with its middle 0.3 m nearer (no room within SHIFT_MAX
## either way): no wall. Never moved more than SHIFT_MAX; the player never in it nor moved by it.
func _remote_wall() -> void:
	var toward := dummy.global_position - _home
	toward.y = 0.0
	var spot := _home + toward.normalized() * 4.0
	var fwd := -toward.normalized()          # from the one who put it down (the dummy's side) to the player
	var yaw := atan2(-fwd.x, -fwd.z)
	var across := atan2(-fwd.z, fwd.x)       # lying across the wall's way
	# [what, stance, facing, the wall's middle along fwd from the player's feet, the way it moves (-1
	#  toward the one who put it down, 1 away, 0 no wall), that one's fighter along fwd from the
	#  wall's middle (NAN: none), another wall's middle along fwd from the wall's middle (NAN: none;
	#  0.06 m clear of the player)]
	for c: Array in [["standing", STAND, yaw, 0.1, -1, NAN, NAN], ["lying across its way", PRONE, across, 0.1, -1, NAN, NAN],
			["lying along its way", PRONE, yaw, 0.1, 1, NAN, NAN], ["lying along its way, 0.3 m nearer", PRONE, yaw, -0.3, 0, NAN, NAN],
			["standing, the one who put it down right behind the spot", STAND, yaw, 0.1, 1, -0.9, NAN],
			["standing, another wall right behind the spot", STAND, yaw, 0.1, 1, NAN, -0.7]]:
		for n in arena.get_children():
			if n is ShieldWall:
				n.queue_free()
		await _tick(1)
		_place(p, spot, float(c[2]))
		var put := spot + fwd * float(c[3])
		var pup: TickPuppet = null
		if not is_nan(float(c[5])):
			pup = _tick_puppet("THROWER", Vector3.ZERO, 100)
			pup.global_position = put + fwd * float(c[5])     # before its first tick: it stays there
			pup.aim_yaw = yaw
		var behind: ShieldWall = null
		if not is_nan(float(c[6])):
			behind = ShieldWall.new()
			arena.add_child(behind)
			var behind_at := put + fwd * float(c[6])
			behind.global_position = behind_at
			behind.look_at(behind_at + fwd, Vector3.UP)
		await _tick(10)
		if int(c[1]) == PRONE:
			p.toggle_prone()
			await _tick(40)
		arena.set("_net_spawns", {})
		arena.set("_net_buckets", {})            # (its rate goes by the wall clock: this check runs faster)
		var before := p.global_position
		_begin("the other phone's quick wall arriving on the player %s" % String(c[0]))
		arena.call("_on_net_event", "wall", [put.x, put.y, put.z, yaw])
		var wall: ShieldWall = null
		for n in arena.get_children():
			if n is ShieldWall and n != behind and not n.is_queued_for_deletion():
				wall = n
		await _run(30, [p])
		var moved := before.distance_to(p.global_position)
		var shift := (wall.global_position - put).dot(fwd) if wall != null else 0.0
		var lying := int(p.stance) == int(c[1])
		var way := int(c[4])
		var ok := lying and moved < 0.002 and (wall == null) == (way == 0)
		if wall != null:
			ok = ok and shift * float(way) > 0.0 and absf(shift) <= ShieldWall.SHIFT_MAX + 0.001
		var clear := 0.0
		if pup != null and wall != null:
			# the other's fighter behind the wall, out of it (its middle box: its body's radius and the
			# box's half thickness)
			clear = (wall.global_position - pup.global_position).dot(fwd) - (ShieldWall.THICK + 0.06) * 0.5 - Fighter.BODY_RADIUS
			ok = ok and clear > 0.0
		_end(ok, ", %s, %s, the player moved %.4f m%s" % [
			"in that stance" if lying else "NOT in that stance",
			"no wall" if wall == null else "a wall moved %.2f m %s the one who put it down" % [absf(shift), "toward" if shift < 0.0 else "away from"],
			moved, (", %.2f m clear of that one's fighter" % clear) if pup != null else ""])
		if pup != null:
			pup.queue_free()
		if int(p.stance) != STAND:
			p.set_stance(STAND, true, true)
	for n in arena.get_children():
		if n is ShieldWall:
			n.queue_free()
	arena.set("_net_spawns", {})
	arena.set("_net_buckets", {})
	await _tick(3)


# ---------------------------------------------------------------- firing lying

## Lying along 0, the aim swung back over the legs (PI) and the trigger held: no shot while the
## lying body is more than Fighter.PRONE_FIRE_CONE off the aim (it turns over at PRONE_TURN_RATE: 44
## ticks to within it), the gun never more than the cone off the body; then shots, each with the gun
## along the aim and its muzzle out in front along it. With two fighters standing at the legs' sides
## the lying body cannot turn: no shot at all, held or tapped.
func _prone_fire() -> void:
	var lying: bool = await _lie_down(Vector3(45, 0, 10), 0.0)
	_begin("firing lying along 0, the aim swung back over the legs")
	var ammo := p.weapon().ammo
	var seen := [int(p.stats.shots)]         # the shots so far (arrays: the lambda shares them)
	var first := [-1, 0.0]                   # [the first shot's tick, the body off the aim then]
	var worst := [0.0, 0.0, 9.0]             # [the gun off the body before it, the gun off the aim at a shot, the least muzzle out along it]
	var early := [0]                         # ticks a round was gone before the first shot
	p.aim_yaw = PI
	p.aim_pitch = 0.0
	p.set_firing(true)
	var watch := func(i: int) -> void:
		var fwd := Vector3(-sin(p.aim_yaw), 0.0, -cos(p.aim_yaw))
		var gun := _gun_yaw(p)
		if int(p.stats.shots) > int(seen[0]):
			seen[0] = int(p.stats.shots)
			if int(first[0]) < 0:
				first[0] = i
				first[1] = absf(wrapf(p.prone_yaw - p.aim_yaw, -PI, PI))
			worst[1] = maxf(float(worst[1]), absf(wrapf(gun - p.aim_yaw, -PI, PI)))
			worst[2] = minf(float(worst[2]), (p.model.muzzle_position() - p.global_position).dot(fwd))
		elif int(first[0]) < 0:
			worst[0] = maxf(float(worst[0]), absf(wrapf(gun - p.prone_yaw, -PI, PI)))
			if p.weapon().ammo != ammo:
				early[0] = int(early[0]) + 1
	await _run(90, [p], watch)
	p.set_firing(false)
	var want := ceili((PI - Fighter.PRONE_FIRE_CONE) / Fighter.PRONE_TURN_RATE * 60.0)
	var turn_tick := Fighter.PRONE_TURN_RATE / 60.0          # (the drawn body and the gun follow the turn within a tick)
	_end(lying and int(first[0]) >= want - 1 and int(first[0]) <= want + 3 and float(first[1]) <= Fighter.PRONE_FIRE_CONE + turn_tick + 0.01
			and int(early[0]) == 0 and float(worst[0]) <= Fighter.PRONE_FIRE_CONE + turn_tick + 0.01 and float(worst[1]) < 0.03
			and float(worst[2]) > 0.3,
		", lying %s, the first shot at tick %d (the body within the cone after %d), the body %.2f rad off the aim then; before it the gun at most %.2f rad off the body; at the shots the gun at most %.3f rad off the aim, the muzzle at least %.2f m out along it" % [
			str(lying), int(first[0]), want, float(first[1]), float(worst[0]), float(worst[1]), float(worst[2])])
	# no room to turn: two fighters at the sides of the legs (the legs' pad 0.93 m behind the feet)
	lying = await _lie_down(Vector3(45, 0, 10), 0.0)
	var left := _walker("LEFT OF THE LEGS", Vector3(45.0 + 0.03 - 0.66, 0.0, 10.93), 0.0)
	var right := _walker("RIGHT OF THE LEGS", Vector3(45.0 + 0.03 + 0.66, 0.0, 10.93), 0.0)
	await _tick(5)
	_begin("firing lying along 0 between two fighters at the legs, the aim back over them")
	var shots := int(p.stats.shots)
	ammo = p.weapon().ammo
	var most := [0.0, 0.0]                   # [the body's turn, the gun off the body]
	p.aim_yaw = PI
	p.set_firing(true)
	var watch2 := func(_i: int) -> void:
		most[0] = maxf(float(most[0]), absf(wrapf(p.prone_yaw, -PI, PI)))
		most[1] = maxf(float(most[1]), absf(wrapf(_gun_yaw(p) - p.prone_yaw, -PI, PI)))
	await _run(120, [p, left, right], watch2)
	p.set_firing(false)
	await _tick(2)
	p.set_firing(true)                       # a tap: its shot goes when it is let go (Player._fire_once)
	p.set_firing(false)
	await _tick(2)
	_end(lying and int(p.stats.shots) == shots and p.weapon().ammo == ammo and float(most[0]) < 0.2
			and float(most[1]) <= Fighter.PRONE_FIRE_CONE + Fighter.PRONE_TURN_RATE / 60.0 + 0.01,
		", lying %s, %d shots, %d rounds gone, the body turned %.2f rad, the gun at most %.2f rad off it" % [
			str(lying), int(p.stats.shots) - shots, ammo - p.weapon().ammo, float(most[0]), float(most[1])])
	left.queue_free()
	right.queue_free()
	await _tick(3)


## The yaw the fighter's gun points along (its model's aim, flattened).
func _gun_yaw(f: Fighter) -> float:
	var d: Vector3 = f.model.get("_aim_dir")
	return atan2(-d.x, -d.z)


# ---------------------------------------------------------------- a revive on a slope

## A teammate knocked down on the slope, lying up it (its legs 1.21 m down the slope from its feet),
## and a bot below it on the flat that comes to revive it: the legs hold the bot off 1.57 m away on
## the floor, farther in 3-D with the slope between their feet; it must stop there within reach to
## revive (its errand's revive branch: standing still, facing it), not walk into the legs for good.
func _revive_on_slope() -> void:
	var down := _walker("KNOCKED MATE", Vector3(70.0, 0.85, -3.4), 0.0)
	down.team = 0
	var bot := Reviver.new()
	bot.name = "Reviver"
	bot.display_name = "REVIVER"
	arena.add_child(bot)
	bot.global_position = O + Vector3(70.0, 0.0, 0.5)
	bot.setup_fighter("default", Weapons.DEFAULT_PICK)
	bot.configure(1, null)
	bot.invulnerable = true
	bot.team = 0
	bot.aim_yaw = 0.0
	bot.rotation.y = 0.0
	await _tick(20)
	down.knock(null)
	await _tick(30)
	bot.allies = [down] as Array[Fighter]
	_begin("a bot comes up the slope to revive a teammate knocked down there, over its legs")
	var still := [0]                   # ticks in a row it stood still (an array: the lambda shares it)
	var watch := func(_i: int) -> void:
		still[0] = int(still[0]) + 1 if bot.move_dir == Vector2.ZERO else 0
	await _run(240, [bot, down], watch)
	var flat := Vector2(bot.global_position.x - down.global_position.x, bot.global_position.z - down.global_position.z).length()
	var full := bot.global_position.distance_to(down.global_position)
	_end(down.knocked and int(still[0]) >= 30 and full <= Fighter.REVIVE_RANGE, ", knocked %s, standing still to revive for %d ticks, %.2f m off on the floor (%.2f in 3-D, reach %.1f)" % [
		str(down.knocked), int(still[0]), flat, full, Fighter.REVIVE_RANGE])
	bot.queue_free()
	down.queue_free()
	await _tick(3)


# ---------------------------------------------------------------- bodies

## The player walks into the training dummy, a bot and the other phone's fighter: standing,
## crouched and prone, head on and off centre; and into the dummy lying prone.
func _walk_into_bodies() -> void:
	var bot := _walker("BOT", Vector3(10, 0, 8))
	var pup := _puppet("PUPPET", Vector3(20, 0, 8))
	_place(dummy, O + Vector3(0, 0, 8), 0.0)
	await _tick(10)
	var hold_puppet := func(i: int) -> void:
		if i % 3 == 0:
			_feed(pup, O + Vector3(20, 0, 8), 0.0)
	for i in 20:
		await get_tree().physics_frame
		hold_puppet.call(i)
	await at.wait(0.3)
	# (straight ahead: the aim help would turn the walk towards the dummy's side, some 25 degrees)
	p.room_assist = false
	for t: Array in [[dummy, "the training dummy"], [bot, "a bot"], [pup, "the other phone's fighter"]]:
		var target: Fighter = t[0]
		var c := Vector3(target.global_position.x, O.y, target.global_position.z)
		for st: int in [STAND, CROUCH, PRONE]:
			for off: float in [0.0, 0.3]:
				_place(p, c + Vector3(off, 0, 2.6), 0.0)
				await _tick(8)
				if st != STAND:
					_take(st)
					await _tick(30)
				_begin("the player %s into %s%s" % [["walking", "walking crouched", "crawling"][st], t[1], ", off centre" if off > 0.0 else ", head on"])
				var closest := INF
				var tz := target.global_position.z
				var drive := func(i: int) -> void:
					p.move_dir = Vector2(0, 1)
					if target == pup:
						hold_puppet.call(i)
				for i in (150 if st == PRONE else 90):
					await get_tree().physics_frame
					_measure([p, target])
					drive.call(i)
					closest = minf(closest, p.global_position.z - tz)
				await get_tree().physics_frame
				_measure([p, target])
				p.move_dir = Vector2.ZERO
				# head on it never gets past the other's middle (off centre it may slide round it)
				_end(off > 0.0 or closest > 0.3, ", closest %.2f m along the way" % closest)
	# the dummy lying prone: the player walks into its pads
	dummy.set_stance(PRONE, true, true)
	await _tick(10)
	for off: float in [0.0, 0.6, -0.6]:
		_place(p, O + Vector3(off, 0, 10.2), 0.0)
		await _tick(8)
		_begin("the player walking into the dummy lying prone, %.1f m to the side" % off)
		await _run(90, [p, dummy], _stick(Vector2(0, 1)))
		p.move_dir = Vector2.ZERO
		_end()
	dummy.set_stance(STAND, true, true)
	p.room_assist = true
	bot.queue_free()
	pup.queue_free()
	await _tick(3)


## Bots walking into each other: head on, off centre, four into one spot, one crawling.
func _bots_into_each_other() -> void:
	_place(p, O + Vector3(-10, 0, 12), 0.0)
	_place(dummy, O + Vector3(-8, 0, 14), 0.0)
	for off: float in [0.0, 0.3]:
		var a := _walker("BOT A", Vector3(30, 0, 8))
		var b := _walker("BOT B", Vector3(35, 0, 8 + off))
		await _tick(10)
		a.goal = O + Vector3(36, 0, 8)
		b.goal = O + Vector3(29, 0, 8 + off)
		_begin("two bots walking into each other%s" % (", off centre" if off > 0.0 else ", head on"))
		var swapped := false
		for i in 150:
			await get_tree().physics_frame
			_measure([a, b])
			if off == 0.0 and a.global_position.x > b.global_position.x:
				swapped = true
		_end(not swapped, ", passed through each other: %s" % str(swapped))
		a.queue_free()
		b.queue_free()
		await _tick(3)
	var pile: Array = []
	for k in 4:
		var dir := Vector3(0, 0, 1).rotated(Vector3.UP, k * PI / 2.0)
		var w := _walker("BOT %d" % k, Vector3(30, 0, 8) + dir * 3.0)
		pile.append(w)
	await _tick(10)
	for w: Walker in pile:
		w.goal = O + Vector3(30, 0, 8)
	_begin("four bots walking into one spot")
	await _run(150, pile)
	_end()
	for w: Walker in pile:
		w.queue_free()
	await _tick(3)
	var crawler := _walker("CRAWLING BOT", Vector3(30, 0, 8))
	var stander := _walker("STANDING BOT", Vector3(30, 0, 5.5))
	await _tick(10)
	crawler.set_stance(PRONE, true)
	await _tick(10)
	crawler.goal = O + Vector3(30, 0, 4)
	_begin("a bot crawling into a standing one")
	await _run(150, [crawler, stander])
	_end(crawler.global_position.z > stander.global_position.z, ", crawler %.2f m from the other" % (crawler.global_position.z - stander.global_position.z))
	crawler.queue_free()
	stander.queue_free()
	await _tick(3)


## The TRAINING SQUAD's pile-up, from a run that failed (GHOST 1.85 cm inside REX): its last tick
## replayed, each bot where it was and as fast, in the same order in the tree (REX moves before
## GHOST, so the engine has REX a tick behind when GHOST moves), then played on. VIPER runs into
## GHOST, GHOST slides along VIPER, REX runs into GHOST from behind, RAPTOR is beside them: GHOST is
## squeezed between REX and VIPER, heading five ways, walking and sprinting.
func _pile_up() -> void:
	var c := Vector3(30, 0, 8)
	_begin("the TRAINING SQUAD's pile-up: one sliding along a second as a third runs into it from behind")
	for turn: float in [-45.0, -30.0, -15.0, 0.0, 15.0]:
		for sprint: bool in [false, true]:
			var viper := _walker("VIPER", c)
			var rex := _walker("REX", c + Vector3(-0.07, 0, -1.438))
			var raptor := _walker("RAPTOR", c + Vector3(0.694, 0, -0.2))
			var ghost := _walker("GHOST", c + Vector3(0.158, 0, -0.702))
			await _tick(4)
			# (the tick's start: the velocities of the tick before, each heading on as it was)
			viper.velocity = Vector3(-0.69, 0, -2.03)
			rex.velocity = Vector3(-0.44, 0, 4.63)
			ghost.velocity = Vector3(-3.52, 0, -0.79)
			viper.goal = viper.global_position + Vector3(0, 0, -5)
			rex.goal = rex.global_position + Vector3(-0.095, 0, 0.995) * 5.0
			raptor.goal = raptor.global_position + Vector3(-0.28, 0, -0.96) * 5.0
			ghost.goal = ghost.global_position + Vector3(-0.82, 0, 0.57).rotated(Vector3.UP, deg_to_rad(turn)) * 5.0
			ghost.sprinting = sprint
			await _run(30, [viper, rex, raptor, ghost])
			for f: Fighter in [viper, rex, raptor, ghost]:
				f.queue_free()
			await _tick(3)
	_end()


## The TRAINING SQUAD's step down, from a run that failed (KAI 4.37 cm inside RAPTOR): RAPTOR stepped
## down off the open container's floor (0.12 m) into KAI running at it (KAI moved first: the engine
## had it a tick behind). Its last tick on the stage, turned (the container's +x is the stage's +z):
## RAPTOR resting on the edge of the first stair (0.1 m), KAI on the floor ahead, each heading three
## ways. The way out of KAI and the way back both cross the stair's edge: a straight sweep back
## clips it (Fighter._put_back).
func _step_down() -> void:
	_begin("the TRAINING SQUAD's step down: one stepping down the first stair into one running at it")
	for kai_turn: float in [-20.0, 0.0, 20.0]:
		for raptor_turn: float in [-20.0, 0.0, 20.0]:
			var kai := _walker("KAI", Vector3(30.252, 0, -0.146))
			var raptor := _walker("RAPTOR", Vector3(30.0, 0.095, -0.94))
			await _tick(4)
			kai.velocity = Vector3(-2.83, 0, -4.72)
			raptor.velocity = Vector3(0.85, 0, 4.76)
			kai.goal = kai.global_position + kai.velocity.normalized().rotated(Vector3.UP, deg_to_rad(kai_turn)) * 5.0
			raptor.goal = raptor.global_position + raptor.velocity.normalized().rotated(Vector3.UP, deg_to_rad(raptor_turn)) * 5.0
			await _run(20, [kai, raptor])
			kai.queue_free()
			raptor.queue_free()
			await _tick(3)
	_end()


## The other phone's fighter's states come into the standing player and stop inside it (its phone
## saw this one late): the player is eased out, a little each tick, on its own side.
func _puppet_comes_in() -> void:
	var pup := _puppet("PUPPET", Vector3(20, 0, 4))
	var spot := O + Vector3(20, 0, 8)
	_place(p, spot, PI)
	for i in 20:
		await get_tree().physics_frame
		if i % 3 == 0:
			_feed(pup, O + Vector3(20, 0, 4), 0.0)
	await at.wait(0.3)
	var z := 4.0
	var stop_z := 8.0 - 0.55       # centres 0.55 m apart: 0.17 m inside the player
	var step_max := 0.0
	var last := p.global_position
	var after: Array = []
	_begin("the other phone's fighter coming into the standing player")
	for i in 150:
		await get_tree().physics_frame
		p.move_dir = Vector2.ZERO
		var o := _overlap(p)
		if i > 0:
			step_max = maxf(step_max, p.global_position.distance_to(last))
		last = p.global_position
		if z >= stop_z and i > 80:
			after.append(float(o[0]))
		if i % 3 == 0:
			_feed(pup, O + Vector3(20, 0, z), 0.0)
		z = minf(z + 3.0 / 60.0, stop_z)
	var end_pen := float(after[-1]) if not after.is_empty() else INF
	_pen = end_pen
	_pen_what = "the player in the other phone's fighter at the end"
	_end(step_max <= Fighter.SOFT_PUSH + 0.002 and p.global_position.z > pup.global_position.z,
		", pushed at most %.3f m a tick (light: %.2f), player %.2f m past the other" % [step_max, Fighter.SOFT_PUSH,
		p.global_position.z - pup.global_position.z])
	pup.queue_free()
	await _tick(3)


## The other phone's fighter lying down on the slope, facing down it (its legs up it), up it and
## across it: its states are a fighter's run here there (standing, then lying; that one gone
## first). It leans with the slope as on its phone (Fighter._update_lean; its phone sends no lean:
## RemoteFighter._lean_on_floor) from the tick it lies down: its pads never in the slope (they are
## what the fighters run here keep clear of), at the end within PAD_OFF of where they lay there.
func _puppet_on_slope() -> void:
	for c: Array in [["facing down it", PI], ["facing up it", 0.0], ["across it", PI / 2.0]]:
		var w := _walker("ITS PHONE", Vector3(70.0, 0.85, -3.9), float(c[1]))
		await _tick(30)
		var standing := RemoteFighter.pack(w)
		w.set_stance(PRONE)
		await _tick(90)
		var lying := RemoteFighter.pack(w)
		var tilt := w._prone_tilt
		var there: Array = w.parts()
		var lay := int(w.stance) == PRONE
		w.queue_free()
		await _tick(2)
		var pup := _tick_puppet("ITS FIGHTER HERE", Vector3.ZERO, 100)
		pup.global_position = Vector3(standing[0], standing[1], standing[2])   # before its first tick
		var feed := func(i: int, st: PackedFloat32Array) -> void:
			if i % 3 == 0:
				pup.apply_state(st, int(float(Engine.get_physics_frames()) * 1000.0 / 60.0))
		for i in 40:
			await get_tree().physics_frame
			feed.call(i, standing)
		_begin("the other phone's fighter lying down on the slope %s" % String(c[0]))
		for i in 90:
			await get_tree().physics_frame
			feed.call(i, lying)
			_measure([pup])
		var here: Array = pup.parts()
		var off := 0.0
		for k in mini(here.size(), there.size()):
			off = maxf(off, ((here[k][0] as Vector3) - (there[k][0] as Vector3)).length())
		_end(lay and int(pup.stance) == PRONE and here.size() == there.size() and off < PAD_OFF,
			", lying %s here and %s there, leaning (%.3f, %.3f) here and (%.3f, %.3f) there, its pads %.3f m off" % [
				str(int(pup.stance) == PRONE), str(lay), pup._prone_tilt.x, pup._prone_tilt.z, tilt.x, tilt.z, off])
		pup.queue_free()
		await _tick(3)


## Online (P2P): each phone runs its own fighter and draws the other's from the states it sends (20
## a second, `lat` ms on the way, drawn NetSmoother.DELAY_MS later still). Two phones in one: this
## phone's player on the stage at z 14, the other phone's player (a bot there, run by the same
## Fighter code) on a copy of the stage 10 m over, each phone with a RemoteFighter of the other fed
## its states (TickPuppet). They run, then sprint, head on at each other: with the trip as the phones
## take it to be (up to 750 ms from 10 m apart; 1 s, the longest arena.ahead_trip takes, from 20 m
## apart), and up to 250 ms longer (one way may take longer than the other: 400 ms here and 100 there
## is a round trip of 500, taken to be 250 each way); and from rest a step apart, both at once.
func _two_phones() -> void:
	for sprint: bool in [false, true]:
		var off := SEEN_START * maxf(1.0, Fighter.SPRINT_SPEED / 5.5) if sprint else SEEN_START
		# (750 ms is the longest trip with which each phone sees the other start before they meet
		# from 10 m apart at 5.5 m/s: a faster run starts as much further off, by the speed the two
		# really have, the gun in their hands with it. By the sprint alone, the first gun, a
		# twentieth faster than it, had them meet before the start was seen. The shorter trips are
		# seen in time from `off` with any gun)
		var seen := SEEN_START * maxf(1.0, _ahead_speed(sprint) / 5.5)
		for lat: int in [0, 100, 250, 500, 750]:
			await _head_on(lat, sprint, lat, -1, seen if lat == 750 else off)
		# The longest trip arena.ahead_trip takes (AHEAD_TRIP_MAX_S, half a measured round trip of 2 s),
		# from far enough apart that each phone sees the other start before they meet (from 10 m they
		# would not: a blind start). Its newest state carried on that long and the margin must fit in
		# NetSmoother.AHEAD_MAX_MS: with 900 ms there they went 0.71 m deep sprinting, through.
		await _head_on(1000, sprint, 1000, -1, 20.0)
		if sprint:
			# The same as fast as anyone runs, the fists in hand: the other's way ahead is 9 m long then
			# and holds a body back anywhere along it (Fighter._near_bodies; asked for within 3.4 m of
			# its two ends alone, it held nothing in between, and they went 0.58 m deep).
			await _head_on(1000, sprint, 1000, -1, 20.0, Weapons.FISTS)
		# [ms on the way to this phone, the phones take it to be, ms on the way to the other]
		for c: Array in [[250, 150, 250], [280, 150, 280], [300, 150, 300], [350, 150, 350], [400, 150, 400],
				[400, 250, 400], [400, 250, 100]]:
			await _head_on(c[0], sprint, c[1], c[2], off)
		# From rest a step apart, both at once: neither sees the other move before they meet (only
		# where each stood), so each holds back from the other only there: never through at 100 ms
		# on the way, however deep (see design/MATCH_SERVER.txt for longer trips).
		for apart: float in [1.6, 3.0]:
			await _head_on(100, sprint, 100, -1, apart)


## `lat`: the ms the other's states take to this phone (`lat_b`: the player's to the other; -1: the
## same); `trip`: the ms the phones take it to be (RemoteFighter.trip_ms: in a match, half the
## measured round trip); `apart`: how far apart they start (m; under 5: from rest a step apart, a
## blind start, where only never through is required); `hand`: what both have in hand.
func _head_on(lat: int, sprint: bool, trip: int, lat_b := -1, apart0 := SEEN_START, hand := Weapons.GUN) -> void:
	if lat_b < 0:
		lat_b = lat
	var blind := apart0 < 5.0
	var gap := Vector3(0, 0, -10)            # the other phone's copy of the stage
	_place(p, O + Vector3(30, 0, 14), -PI / 2.0)
	var other := _walker("OTHER PLAYER", Vector3(30.0 + apart0, 0, 14) + gap, PI / 2.0)
	p.switch_weapon(hand)
	other.switch_weapon(hand)
	var pup_b := _tick_puppet("OTHER PLAYER HERE", Vector3(30.0 + apart0, 0, 14), trip)         # this phone's of the other
	var pup_a := _tick_puppet("THE PLAYER THERE", Vector3(30, 0, 14) + gap, trip)    # the other phone's of the player
	var mail: Array = []                     # [arrives, sent (ms on the ticks' clock), puppet, state]
	var post := func(i: int) -> void:
		var now := float(Engine.get_physics_frames()) * 1000.0 / 60.0
		if i % 3 == 0:
			var sa := RemoteFighter.pack(p)
			sa[2] += gap.z
			mail.append([now + float(lat_b), now, pup_a, sa])
			var sb := RemoteFighter.pack(other)
			sb[2] -= gap.z
			mail.append([now + float(lat), now, pup_b, sb])
		var k := 0
		while k < mail.size():               # (each way in the order sent)
			if float(mail[k][0]) <= now + 0.5:
				var m: Array = mail.pop_at(k)
				(m[2] as RemoteFighter).apply_state(m[3], int(m[1]))
			else:
				k += 1
	for i in 30:
		await get_tree().physics_frame
		post.call(i)
	await _tick(int(float(maxi(lat, lat_b)) / 1000.0 * 60.0) + 15)
	var same := trip == lat and lat_b == lat
	var way := ("%d ms on the way" % lat) if lat_b == lat else ("%d ms on the way here, %d there" % [lat, lat_b])
	var start := (", from rest %.1f m apart" % apart0) if blind else ((", from %.1f m apart" % apart0) if apart0 != SEEN_START else "")
	_begin("online, %s%s%s%s: the player and the other phone's player %s head on at each other" % [
		way, "" if same else " (the phones take it to be %d)" % trip, start, ", the fists in hand" if hand == Weapons.FISTS else "",
		"sprinting" if sprint else "running"])
	var worst := [0.0, 0.0, 0.0, INF, 0.0]   # [deepest really, drawn here, drawn there; the least x apart of the three; the biggest step back]
	var last_x := [p.global_position.x]
	var drive := func(i: int) -> void:
		p.move_dir = Vector2(0, 1)
		p.set_sprint(sprint)
		other.goal = pup_a.global_position
		other.sprinting = sprint
		post.call(i)
		var me := p.global_position
		var pairs := [[me, other.global_position - gap], [me, pup_b.global_position], [pup_a.global_position, other.global_position]]
		for k in 3:
			var a: Vector3 = pairs[k][0]
			var b: Vector3 = pairs[k][1]
			worst[k] = maxf(float(worst[k]), 0.72 - Vector2(b.x - a.x, b.z - a.z).length())
			worst[3] = minf(float(worst[3]), b.x - a.x)
		worst[4] = maxf(float(worst[4]), float(last_x[0]) - me.x)
		last_x[0] = me.x
	await _run(240, [], drive)
	p.move_dir = Vector2.ZERO
	p.set_sprint(false)
	var apart := Vector2(other.global_position.x - p.global_position.x, other.global_position.z - gap.z - p.global_position.z).length()
	# (the trip longer than taken: each phone holds its fighter back from where the other's states,
	# that much older than it thinks, have the other; they meet a little deeper, never through)
	var most := INF if blind else (SHOW_MAX if same else SHOW_OFF_MAX)
	_end(float(worst[3]) > 0.0 and float(worst[0]) <= most and float(worst[1]) <= most and float(worst[2]) <= most
			and apart <= 0.72 + MEET_MAX and float(worst[4]) <= Fighter.SOFT_PUSH + 0.005,
		", deepest really %.3f m, drawn on this phone %.3f m, on the other %.3f m; at least %.2f m apart along the way (never through); pushed back at most %.3f m a tick; %.2f m apart at the end" % [
			float(worst[0]), float(worst[1]), float(worst[2]), float(worst[3]), float(worst[4]), apart])
	p.switch_weapon(Weapons.GUN)
	other.queue_free()
	pup_a.queue_free()
	pup_b.queue_free()
	await _tick(3)


## How fast the player goes straight ahead with what he has in hand, sprinting or not, by the fighters'
## own rule (the other phone's player has the same gun).
func _ahead_speed(sprint: bool) -> float:
	p.move_dir = Vector2(0, 1)
	p.sprinting = sprint
	var v := p.move_speed()
	p.move_dir = Vector2.ZERO
	p.sprinting = false
	return v


func _tick_puppet(nm: String, local: Vector3, trip: int) -> TickPuppet:
	var r := TickPuppet.new()
	r.name = nm.replace(" ", "")
	r.display_name = nm
	arena.add_child(r)
	r.global_position = O + local
	r.setup_fighter("default", Weapons.DEFAULT_PICK)
	r.invulnerable = true
	r.trip_ms = float(trip)
	return r


## TRAINING SQUAD's bots playing on their own for SQUAD_S: no living fighter overlaps the map, a
## wall or another.
func _squad() -> void:
	Game.practice = false
	Game.team_match = TeamArena.offline_match(4, "training", 1)
	Game.goto_arena()
	await at.wait(1.0)
	var ta := get_tree().current_scene
	await at.wait_for_phase(ta, 1, 40.0)
	_expect(int(ta.get("phase")) == 1, "TRAINING SQUAD reached FIGHT")
	if int(ta.get("phase")) != 1:
		return
	var fs: Array = ta.get("fighters")
	for f: Fighter in fs:
		f.invulnerable = true
	var pl: Player = ta.get("player")
	if pl != null:
		pl.frozen = true
	_begin("TRAINING SQUAD, %d fighters for %.0f s" % [fs.size(), SQUAD_S])
	await _run(int(SQUAD_S * 60.0), fs)
	_end()
