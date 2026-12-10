extends Node
## AIM LAB, a measuring tool (no pass / fail on the numbers; tools/qa/run_checks.sh runs only its
## repeat check, LW_LAB_REPEAT): what a
## player's thumb gets from each gun, pressing and dragging FIRE the ways players do (the thumb
## model: tests/thumb.gd). Runs inside the game, headless is fine; tools/qa/aim_lab.sh runs it a
## gun at a time and tools/qa/aim_lab_report.py turns its JSON lines into per-gun tables:
##   godot --headless --fixed-fps 60 --path . -- --autotest=script:res://tests/aim_lab.gd
## With --fixed-fps 60 every frame is one physics tick of 1/60 s, as on a phone at 60 FPS, and the
## run goes as fast as the machine allows; without it the game keeps time with the wall clock. The
## shots, the aim and the assist all run on game time; a few animation timers run on the wall clock
## (the target's hit flinch, at most one every CharacterModel.FLINCH_GAP s), so each cell logs how
## fast the game ran against the wall clock ("speed"): a part played both ways shows what that does.
##
## The target is the arena's bot, frozen and silent with endless HP (every hit counts, nothing
## dies), DISTS metres away where the eye and the shoulder camera's ray see its head and chest:
## standing, crouched, or strafing (run speed side to side up to STRAFE_M from its spot, turning
## every 0.35-1.2 s as a fighting bot does, Bot._engage, its legs playing the strafe). With
## LW_LAB_PRACTICE=1 it is TRAINING GROUND's target dummy where the game puts it (Arena.dummy_spot:
## about 10 m from the spawn, else the middle of the map, which the spawn may not see: the lab
## then measures nothing), standing. For every gun and both aim assists (on: the default
## settings; off: as with Aim precision FULL MANUAL) the thumb presses FIRE in each of
## Thumb.FAMILIES REPS times in a shuffled order (the sloppy drags twice as often), each after a
## pause, starting (LW_LAB_START) on the chest with a human's error (chest: CHEST_ERR) or turned
## back onto the chest with a look drag from 5-20 degrees to a side (look: the practice's default).
## Then the time to kill: KILLS presses of each of Thumb.KILL_FAMILIES (FIRE held on the chest; a
## sloppy drag, then FIRE held), until the bot has lost KILL_HP through its armour: the seconds from
## the first shot. The magazine is full at each press (a kill reloads).
## Every press is seeded on its own, from LW_LAB_SEED, the cell and the press's number in it: the
## thumb's plan and moves, the gun's spread, and the target's start (a strafing one at a seeded point
## of its run, running a seeded way; its turns draw from their own numbers). So a press plays the
## same whatever ran before it - the other cells, the timed kills (they stop when the bot is down),
## the clock - and a cell played twice, or before and after a change to the game, meets the same
## presses. (Until 10 Dec 2026 the strafe drew from the thumb's numbers and kept its place from the
## cell before: a strafing cell's presses hung on what ran before it.) The target is placed only once
## the arena's navigation map is baked (on a thread, by the wall clock), so every run finds the same
## spot.
## Per cell (gun x distance x target x assist), for each family and all presses together: the
## shots, the hits, the hits on the head, the first shot of a press against the later ones, the
## presses by their hits on the head (0, 1, 2, 3+), the drag headshots (Player.drag_shots), and the
## head hits with the crosshair's ray clear of the head (the spread or a drag headshot took them).
## With LW_LAB_GESTURES each gesture's presses also log how far the view rose ("rises": [the most
## during the press, at the finger's lift, 0.3 s after it] in pixels of a PHONE_H high screen at the
## camera's field of view: the drawn view, kick included, as the phone's screen recordings measured
## it; with the assist off the look is the plain one, as with no target near). Each row also lists
## its presses ("fp", _cell): two runs of a cell met the same presses when their fp agree but for
## each press's last entry (its shots, an outcome).
##
## Options (environment): LW_LAB_GUNS (weapon ids, default every pickable gun), LW_LAB_DISTS
## (metres, default 5,13,25), LW_LAB_TARGETS (stand, crouch, strafe), LW_LAB_ASSIST (on, off),
## LW_LAB_REPS (presses of each family, default 3), LW_LAB_KILLS (default 2), LW_LAB_SEED
## (default 1), LW_LAB_OUT (the JSON lines file, outside the project; default user://aim_lab.jsonl),
## LW_LAB_PRACTICE (1: the target dummy; no DISTS, the target stands), LW_LAB_START (chest, look,
## upper: the crosshair UPPER_DEG under the head's middle, no error), LW_LAB_GESTURES (1: Thumb.GESTURES
## REPS times each instead of the families; no kills unless LW_LAB_KILLS says so), LW_LAB_REPEAT (1:
## each distance's cells played again in reverse order after the others, a "LAB REPEAT" line each:
## the second play's presses must be the first's, press by press; its numbers are printed beside the
## first's, not written to LW_LAB_OUT).
## A gun, distance, target or assist it does not know (a gun id that is no weapon, a distance that is
## no number of metres) stops the run before it starts (exit 2). Prints a "LAB" line per cell
## and "AIM LAB DONE cells=N bad=M" (bad: a distance with no clear spot, the target dummy out of
## sight, a cell with no shot, a repeated cell whose presses differ); exits with M.

const Thumb := preload("res://tests/thumb.gd")
const TARGETS := ["stand", "crouch", "strafe"]
const TICK := 1.0 / 60.0
## Where a press starts: the chest, off by up to this much (m) sideways, down and up.
const CHEST_ERR := Vector3(0.12, 0.2, 0.12)
const KILL_HP := 200.0
const STRAFE_M := 1.8
const SIZE_BAND := 0.05            # screen heights: the drag sizes' bands
## LW_LAB_START upper: the head's middle this far over the crosshair (the upper chest of a standing
## body about 10 m away: the head 23-24 px over the crosshair on a 960 px high screen at FOV_HIP).
const UPPER_DEG := 1.85
const PAUSE_S := [0.4, 0.55]
const NAV_WAIT_S := 60.0                    # the longest wait for the arena's navigation map (wall clock)
## The phone the gestures were recorded on: its screen's height (px), the unit of the view's rise.
const PHONE_H := 960.0
const ANGLES := [0.0, 12.0, -12.0, 25.0, -25.0, 40.0, -40.0, 60.0, -60.0, 90.0, -90.0, 135.0, -135.0, 180.0]
## More places to stand when neither the spawn nor the middle has a clear line that long (the hall
## is about 42 x 30 m between containers): a grid over the floor (m), every 15 degrees round.
const FLOOR_X := [-20.0, -16.0, -12.0, -8.0, -4.0, 0.0, 4.0, 8.0, 12.0, 16.0, 20.0]
const FLOOR_Z := [-14.0, -10.0, -6.0, -2.0, 2.0, 6.0, 10.0, 14.0]

var bad := 0
var cells := 0
var repeats := 0
var mismatched := 0
var at: Node
var arena: Node
var p: Player
var b: Bot
var rng := RandomNumberGenerator.new()      # the thumb's numbers
var strafe_rng := RandomNumberGenerator.new()   # the strafing target's (both seeded for each press: _begin_press)
var thumb: Thumb
var _out: FileAccess
var _tick := 0
var _recording := false
var _family := ""
var _press := 0
var _press_shots := 0
var _shot_head := 0.0
var _shot_body := 0.0
var _shots: Array[Dictionary] = []
var _rises := {}                            # press id -> [most, at the lift, 0.3 s after] (px up, PHONE_H)
var _target := "stand"
var _base := Vector3.ZERO
var _side := Vector3.RIGHT
var _strafe_dir := 1.0
var _strafe_left := 0.0
var _start := "chest"
var _gestures := false
var _armed := ""                            # the gun both fighters hold now


func run(autotest: Node) -> int:
	at = autotest
	var guns := _env_list("LW_LAB_GUNS", Weapons.PICKABLE)
	var dists := _env_list("LW_LAB_DISTS", ["5", "13", "25"])
	var targets := _env_list("LW_LAB_TARGETS", TARGETS)
	var assists := _env_list("LW_LAB_ASSIST", ["on", "off"])
	var reps := maxi(int(_env("LW_LAB_REPS", "3")), 1)
	_gestures = _env("LW_LAB_GESTURES", "0") == "1"
	var kills := maxi(int(_env("LW_LAB_KILLS", "0" if _gestures else "2")), 0)
	var seed_base := int(_env("LW_LAB_SEED", "1"))
	var out_path := _env("LW_LAB_OUT", "user://aim_lab.jsonl")
	var practice := _env("LW_LAB_PRACTICE", "0") == "1"
	var repeat := _env("LW_LAB_REPEAT", "0") == "1"
	_start = _env("LW_LAB_START", "look" if practice else "chest")
	if out_path.begins_with("res://") or not _start in ["chest", "look", "upper"] or guns.is_empty():
		at.log_line("AIM LAB: LW_LAB_OUT must be outside the project, LW_LAB_START chest, look or upper, LW_LAB_GUNS a gun")
		return 2
	# (a cell it cannot play is no pass: the run would report on the others as if it had, or measure
	# a standing target under a strafing one's name, the assist off under "yes")
	var unknown := PackedStringArray()
	for gun: String in guns:
		if not Weapons.DEFS.has(gun):
			unknown.append("gun " + gun)
	for dist_s: String in ([] if practice else dists):
		if not dist_s.is_valid_float() or float(dist_s) <= 0.0:
			unknown.append("distance " + dist_s)
	for target: String in targets:
		if not target in TARGETS:
			unknown.append("target " + target)
	for assist: String in assists:
		if not assist in ["on", "off"]:
			unknown.append("assist " + assist)
	if not unknown.is_empty():
		at.log_line("AIM LAB: no %s (LW_LAB_GUNS takes weapon ids: %s; LW_LAB_DISTS metres; LW_LAB_TARGETS %s; LW_LAB_ASSIST on, off)"
			% [", ".join(unknown), ",".join(PackedStringArray(Weapons.DEFS.keys())), ",".join(PackedStringArray(TARGETS))])
		return 2
	if practice:
		targets = ["stand"]
	_out = FileAccess.open(out_path, FileAccess.WRITE)
	if _out == null:
		at.log_line("AIM LAB: cannot write " + out_path)
		return 2
	Game.practice = practice
	Game.settings.difficulty = 1
	Game.goto_arena()
	await at.wait(1.0)
	arena = get_tree().current_scene
	var hud: HUD = arena.get("hud")
	hud.close_weapon_pick()                               # the prep: the first gun, half a second
	arena.call("_apply_pick", String(guns[0]) if Weapons.DEFS.has(String(guns[0])) else Weapons.DEFAULT_PICK)
	arena.set("prep_left", 0.5)
	await at.wait_for_phase(arena, 1, 40.0)
	p = arena.get("player")
	b = arena.get("bot")
	if p == null or b == null or arena.get("phase") != 1:
		at.log_line("AIM LAB: the arena never reached FIGHT")
		Game.practice = false
		return 2
	thumb = Thumb.new(p, rng)
	hud.process_mode = Node.PROCESS_MODE_DISABLED        # (its stick would reset move_dir)
	b.frozen = true
	b.hold_fire = true
	b.endless_hp = true
	b.invulnerable = false
	p.fired.connect(_on_fired)
	p.hit_landed.connect(_on_hit)
	at.log_line("AIM LAB guns=%s dists=%s targets=%s assist=%s reps=%d kills=%d seed=%d start=%s practice=%s gestures=%s repeat=%s screen %dx%d"
		% [",".join(guns), "dummy" if practice else ",".join(dists), ",".join(targets), ",".join(assists), reps, kills,
		seed_base, _start, practice, _gestures, repeat, int(get_viewport().get_visible_rect().size.x), int(thumb.vh)])
	# The arena bakes its navigation map on a thread, on the wall clock: placed before it is ready
	# the target would stand on raw points, not the map's (another spot each run, or "no clear spot"
	# at all). The spots wait for it.
	var nav_from := Time.get_ticks_msec()
	while not b.nav_ready and Time.get_ticks_msec() - nav_from < NAV_WAIT_S * 1000.0:
		await get_tree().process_frame
	if not b.nav_ready:
		at.log_line("AIM LAB: the navigation map was not ready after %.0f s" % NAV_WAIT_S)
		Game.practice = false
		return 2
	at.log_line("AIM LAB the navigation map was ready (waited %d ms)" % (Time.get_ticks_msec() - nav_from))
	if practice:
		dists = [str(roundi(p.global_position.distance_to(b.global_position)))]
	for dist_s: String in dists:
		var dist := float(dist_s)
		if practice:
			_base = b.global_position
			at.log_line("AIM LAB the target dummy stands %.1f m away (at %s, the player at %s)" % [
				p.global_position.distance_to(_base), str(_base.snapped(Vector3.ONE * 0.1)),
				str(p.global_position.snapped(Vector3.ONE * 0.1))])
			if not await _dummy_seen():
				at.log_line("AIM LAB: the target dummy is out of sight")
				bad += 1
				continue
		elif not await _place(dist):
			at.log_line("AIM LAB: no clear spot %.0f m ahead" % dist)
			bad += 1
			continue
		var real_d := p.global_position.distance_to(b.global_position)
		var played := []                              # [gun, target, assist, the cell's first play]
		for target: String in targets:
			await _set_target(target)
			for gun: String in guns:
				await _arm(gun)
				for assist: String in assists:
					played.append([gun, target, assist, await _play(gun, dist_s, real_d, target, assist, reps, kills, seed_base, true)])
		if repeat:
			# This distance's cells once more, in reverse order: other cells (and their timed kills,
			# which stop early) ran before each one now. A cell must play the same presses again.
			for i in range(played.size() - 1, -1, -1):
				var c: Array = played[i]
				if String(c[1]) != _target:
					await _set_target(String(c[1]))
				if String(c[0]) != _armed:
					await _arm(String(c[0]))
				_compare(c, dist_s, await _play(String(c[0]), dist_s, real_d, String(c[1]), String(c[2]), reps, kills, seed_base, false))
		await _set_target("stand")
	_out.close()
	Game.practice = false
	at.log_line("AIM LAB DONE cells=%d bad=%d%s" % [cells, bad, (" repeats=%d mismatched=%d" % [repeats, mismatched]) if repeat else ""])
	return bad


## Both fighters take `gun`.
func _arm(gun: String) -> void:
	p.set_loadout(gun)
	b.set_loadout(gun)
	_armed = gun
	await _ticks(24)


## One cell with the assist as named; `record`: its row goes to the JSON lines (a repeat's does not).
func _play(gun: String, dist_s: String, real_d: float, target: String, assist: String, reps: int, kills: int, seed_base: int, record: bool) -> Dictionary:
	p.assist_on = assist == "on"
	return await _cell(gun, dist_s, real_d, target, assist, reps, kills, hash([seed_base, gun, dist_s, target, assist]), record)


## Before press n of a cell: the thumb's and the strafe's numbers start from the cell's seed and n,
## and the target from a seeded start (_reset_target). So a press plays the same whatever ran before
## it (the cells before, and the timed kills before it in its own cell, which stop when the bot is
## down), at --fixed-fps or on the wall clock: the strafe's turns never shift the thumb's numbers.
func _begin_press(cell_seed: int, n: int) -> void:
	rng.seed = hash([cell_seed, n])
	strafe_rng.seed = hash([cell_seed, n, "strafe"])
	_reset_target()


## Right before press n is played: the thumb's numbers for the press itself and the gun's spread
## (Player.rng) start from the seed too, however many numbers getting ready took (LW_LAB_START look
## turns the view for as long as it needs) or the presses before it spent.
func _seed_run(cell_seed: int, n: int) -> void:
	rng.seed = hash([cell_seed, n, "run"])
	p.rng.seed = hash([cell_seed, n, "spread"])


## A press's target: standing or crouched on its spot; strafing, at a seeded point of its run
## (STRAFE_M either side of its spot) running a seeded way, its next turn a seeded time off (the
## pause before the press then plays it on).
func _reset_target() -> void:
	b.velocity = Vector3.ZERO
	_strafe_dir = 1.0 if strafe_rng.randf() < 0.5 else -1.0
	_strafe_left = 0.0
	var spot := _base
	if _target == "strafe":
		var want := _base + _side * strafe_rng.randf_range(-STRAFE_M, STRAFE_M)
		var nav: Vector3 = arena.call("closest_nav_point", want)
		# (the floor there: walkable, on the spot's own level; else the spot itself)
		if Vector2(nav.x - want.x, nav.z - want.z).length() < 0.35 and absf(nav.y - _base.y) < 0.3:
			spot = want
	b.global_position = spot


## A cell's second play against its first (LW_LAB_REPEAT): the presses (each one's family, plan, and
## where the target was and which way it ran when the press began) must be the same, or the cell
## counts as bad. The outcomes are printed beside each other: at --fixed-fps they differ only by the
## few animation timers that keep the wall clock (the target's hit flinch, CharacterModel.FLINCH_GAP).
func _compare(c: Array, dist_s: String, again: Dictionary) -> void:
	repeats += 1
	var first: Dictionary = c[3]
	var fa: Array = first.fp
	var fb: Array = again.fp
	var diff := -1
	var shots_diff := 0
	for i in maxi(fa.size(), fb.size()):
		if i >= fa.size() or i >= fb.size():
			diff = i if diff < 0 else diff
			break
		if (fa[i] as Array).slice(0, 5) != (fb[i] as Array).slice(0, 5) and diff < 0:
			diff = i
		if int(fa[i][5]) != int(fb[i][5]):
			shots_diff += 1
	var ra: Dictionary = (first.row as Dictionary).all
	var rb: Dictionary = (again.row as Dictionary).all
	var ta: Dictionary = (first.row as Dictionary).ttk
	var tb: Dictionary = (again.row as Dictionary).ttk
	at.log_line("LAB REPEAT %s %sm %s assist=%s: %s; presses with other shots %d; shots %d/%d hits %d/%d head %d/%d; ttk hold %s/%s drag %s/%s"
		% [c[0], dist_s, c[1], c[2], "the same %d presses" % fa.size() if diff < 0 else "PRESS %d DIFFERS" % diff, shots_diff,
		int(ra.shots), int(rb.shots), int(ra.hits), int(rb.hits), int(ra.heads), int(rb.heads),
		str(ta.hold), str(tb.hold), str(ta.drag), str(tb.drag)])
	if diff >= 0:
		mismatched += 1
		bad += 1
		at.log_line("LAB REPEAT MISMATCH press %d: first %s, again %s" % [diff, str(fa[diff]) if diff < fa.size() else "-",
			str(fb[diff]) if diff < fb.size() else "-"])


func _env(key: String, fallback: String) -> String:
	var v := OS.get_environment(key).strip_edges()
	return v if v != "" else fallback


func _env_list(key: String, fallback: Array) -> Array:
	var raw := OS.get_environment(key).strip_edges()
	if raw == "":
		return fallback.duplicate()
	var out := []
	for part in raw.split(",", false):
		out.append(part.strip_edges())
	return out


## Waits n physics ticks, driving the target meanwhile.
func _ticks(n: int) -> void:
	for _i in n:
		_drive_target()
		await get_tree().physics_frame
		_tick += 1


# ---------------------------------------------------------------- the target

## The bot DIST m ahead (or within 2 m of it) where the eye and the shoulder camera see its head
## and chest standing, a crouched body's chest, and its chest and head STRAFE_M to either side.
## From the spawn first, then from the middle of the map, then (a long distance) from the first
## spot of FLOOR_X x FLOOR_Z with such a line on the same floor (sight lines checked first).
func _place(dist: float) -> bool:
	var tries := [dist, dist - 1.0, dist + 1.0, dist - 2.0, dist + 2.0]
	for from_mid in [false, true]:
		if from_mid:
			p.global_position = arena.call("closest_nav_point", arena.get("zone_center"))
			p.velocity = Vector3.ZERO
			await _ticks(10)
		for d: float in tries:
			for ang: float in ANGLES:
				var dir := Vector3(0, 0, -1).rotated(Vector3.UP, p.aim_yaw + deg_to_rad(ang))
				b.global_position = arena.call("closest_nav_point", p.global_position + dir * d)
				b.velocity = Vector3.ZERO
				await _ticks(15)
				if absf(p.global_position.distance_to(b.global_position) - d) < 0.8 and await _clear():
					return _placed(dist)
	var chest_off := b.chest_position() - b.global_position
	var head_off := b.head_position() - b.global_position
	for x: float in FLOOR_X:
		for z: float in FLOOR_Z:
			var from: Vector3 = arena.call("closest_nav_point", Vector3(x, 0.0, z))
			for d: float in tries:
				for k in 24:
					var spot: Vector3 = arena.call("closest_nav_point", from + Vector3(0, 0, -1).rotated(Vector3.UP, deg_to_rad(15.0 * k)) * d)
					if absf(from.distance_to(spot) - d) >= 0.8 or absf(spot.y - from.y) > 0.3 \
							or not _sight_lines(from, spot, chest_off, head_off):
						continue
					p.global_position = from
					p.velocity = Vector3.ZERO
					var to := spot - from
					p.aim_yaw = atan2(-to.x, -to.z)
					p.forget_aim_hold()
					await _ticks(10)
					b.global_position = spot
					b.velocity = Vector3.ZERO
					await _ticks(15)
					if absf(p.global_position.distance_to(b.global_position) - d) < 0.8 and await _clear():
						return _placed(dist)
	return false


func _placed(dist: float) -> bool:
	_base = b.global_position
	at.log_line("AIM LAB placed the target %.1f m away (wanted %.0f)" % [p.global_position.distance_to(_base), dist])
	return true


## The sight lines _clear checks, as straight rays from where the eye and (about) the shoulder
## camera would be standing at `from` facing `spot`: a quick test before anything is moved there.
func _sight_lines(from: Vector3, spot: Vector3, chest_off: Vector3, head_off: Vector3) -> bool:
	var fwd := spot - from
	fwd.y = 0.0
	fwd = fwd.normalized()
	var side := Vector3.UP.cross(fwd)
	var eye := from + Vector3.UP * Fighter.EYE_HEIGHT
	var cam := from + Vector3.UP * (Player.CAM_HEIGHT + Player.CAM_RAISE) + fwd.cross(Vector3.UP) * Player.CAM_SHOULDER - fwd * Player.CAM_DIST
	var chest := spot + chest_off
	var head := spot + head_off
	var space := p.get_world_3d().direct_space_state
	for o: Vector3 in [eye, cam]:
		for pt: Vector3 in [chest, head, chest + Vector3.DOWN * 0.5, chest + side * STRAFE_M, chest - side * STRAFE_M,
				head + side * STRAFE_M, head - side * STRAFE_M]:
			if not space.intersect_ray(PhysicsRayQueryParameters3D.create(o, pt, Fighter.MASK_SIGHT)).is_empty():
				return false
	return true


## The target dummy where the game put it: a shot's ray reaches its head and chest, and turned
## onto it the eye and the camera see both.
func _dummy_seen() -> bool:
	if not await _ray_hits(b.head_position()) or not await _ray_hits(b.chest_position()):
		return false
	var cam := p.camera.global_position
	for pt: Vector3 in [b.chest_position(), b.head_position()]:
		if not p.can_see(pt) or not p.can_see(pt, cam):
			return false
	return true


func _clear() -> bool:
	var cam := p.camera.global_position
	var chest := b.chest_position()
	var head := b.head_position()
	var to := b.global_position - p.global_position
	to.y = 0.0
	var side := Vector3.UP.cross(to.normalized())
	for pt: Vector3 in [chest, head, chest + Vector3.DOWN * 0.5, chest + side * STRAFE_M, chest - side * STRAFE_M,
			head + side * STRAFE_M, head - side * STRAFE_M]:
		if not p.can_see(pt) or not p.can_see(pt, cam):
			return false
	return await _ray_hits(chest) and await _ray_hits(head)


func _ray_hits(point: Vector3) -> bool:
	for _k in 2:
		_aim_at(point)
		await get_tree().process_frame
		await get_tree().physics_frame
		_tick += 1
	var ray: Array = p.call("_shot_ray")
	var hit := p.trace(ray[0], ray[1], 60.0)
	return hit.get("collider") is Area3D and (hit.collider as Area3D).get_meta("fighter", null) == b


func _aim_at(point: Vector3) -> void:
	var dir := (point - p.camera.global_position).normalized()
	p.aim_yaw = atan2(-dir.x, -dir.z) - deg_to_rad(p.recoil_yaw)
	p.aim_pitch = asin(clampf(dir.y, -1.0, 1.0)) - deg_to_rad(p.recoil_pitch)
	p.forget_aim_hold()


func _set_target(target: String) -> void:
	_target = target
	b.global_position = _base
	b.velocity = Vector3.ZERO
	b.set_stance(Fighter.Stance.CROUCH if target == "crouch" else Fighter.Stance.STAND, true)
	var to := b.global_position - p.global_position
	to.y = 0.0
	_side = Vector3.UP.cross(to.normalized())
	_strafe_dir = 1.0
	_strafe_left = 0.0
	await _ticks(40)


## Each tick: the target faces the player; strafing, it runs side to side (frozen, the fighter eases
## its velocity to 0 by 38 m/s a second on the floor: it is handed that much more, so it moves at
## the run's speed and its legs play the strafe); otherwise it stands still on its spot.
func _drive_target() -> void:
	var to := p.global_position - b.global_position
	b.aim_yaw = atan2(-to.x, -to.z)
	if _target != "strafe":
		b.velocity.x = 0.0
		b.velocity.z = 0.0
		return
	_strafe_left -= TICK
	if _strafe_left <= 0.0:
		_strafe_left = strafe_rng.randf_range(0.35, 1.2)
		if strafe_rng.randf() < 0.7:
			_strafe_dir = -_strafe_dir
	var off := (b.global_position - _base).dot(_side)
	if off > STRAFE_M:
		_strafe_dir = -1.0
	elif off < -STRAFE_M:
		_strafe_dir = 1.0
	var want := _side * _strafe_dir * Fighter.RUN_SPEED * Weapons.move_mult(b.weapon().def)
	var extra := 38.0 * TICK
	b.velocity.x = want.x + signf(want.x) * extra
	b.velocity.z = want.z + signf(want.z) * extra


# ---------------------------------------------------------------- the shots

func _on_hit(target: Fighter, amount: float, headshot: bool, _pos: Vector3, _killed: bool) -> void:
	if not _recording or target != b:
		return
	if headshot:
		_shot_head += amount
	else:
		_shot_body += amount


## One shot (a shotgun's shell: all its pellets): what it hit, what it took, where the crosshair's
## ray passed the head (m over its middle: the aim, before the spread and any drag headshot).
func _on_fired(_w: WeaponState) -> void:
	if not _recording:
		return
	var ray: Array = p.call("_shot_ray")
	var o: Vector3 = ray[0]
	var f: Vector3 = ray[1]
	var hc := b.head_position()
	var off := o + f * (hc - o).dot(f) - hc
	_shots.append({"f": _family, "p": _press, "i": _press_shots, "t": _tick,
		"z": "head" if _shot_head > 0.0 else ("body" if _shot_body > 0.0 else "miss"),
		"d": _shot_head + _shot_body, "g": false, "y": off.y, "x": off.length()})
	_press_shots += 1
	_shot_head = 0.0
	_shot_body = 0.0


## The drawn view's pitch (radians, + up): the aim, its climb and the kick (Player._process).
func _view_pitch() -> float:
	return p.aim_pitch + deg_to_rad(p.recoil_pitch + float(p.get("_punch")))


## How far the view has risen since `from` (_view_pitch), in pixels of a PHONE_H high screen at the
## camera's field of view: how far a point in the middle of the screen moved down.
func _rise_px(from: float) -> float:
	return PHONE_H * 0.5 / tan(deg_to_rad(p.camera.fov) * 0.5) * tan(_view_pitch() - from)


## Plays one press (Thumb.make) at the bot, tick by tick; a kill stops once the bot has lost KILL_HP.
## Returns [the first shot's tick, the tick its damage reached KILL_HP] (-1: none).
func _run(press: Dictionary, kill: bool) -> Array:
	_family = String(press.family)
	_press += 1
	_press_shots = 0
	_recording = true
	var first_i := _shots.size()
	var counted := first_i
	var dealt := 0.0
	var killed_at := -1
	var drag_seen := p.drag_shots
	var pitch0 := _view_pitch()
	var most := 0.0
	thumb.start(press, b)
	while true:
		_drive_target()
		if not thumb.step():
			break
		await get_tree().physics_frame
		_tick += 1
		most = maxf(most, _rise_px(pitch0))
		if p.drag_shots != drag_seen and _shots.size() > first_i:
			_shots[_shots.size() - 1].g = true
			drag_seen = p.drag_shots
		if kill:
			while counted < _shots.size():
				dealt += float(_shots[counted].d)
				counted += 1
			if dealt >= KILL_HP:
				killed_at = int(_shots[_shots.size() - 1].t)
				break
	var lift := _rise_px(pitch0)
	thumb.stop()
	await _ticks(3)                    # (a tap's shot leaves as FIRE goes up)
	if p.drag_shots != drag_seen and _shots.size() > first_i:
		_shots[_shots.size() - 1].g = true
	_recording = false
	if _gestures and not kill:
		for _i in 15:                  # where the view rests 0.3 s after the lift
			most = maxf(most, _rise_px(pitch0))
			await _ticks(1)
		_rises[_press] = [snappedf(most, 0.1), snappedf(lift, 0.1), snappedf(_rise_px(pitch0), 0.1)]
	var first_t := int(_shots[first_i].t) if _shots.size() > first_i else -1
	return [first_t, killed_at]


## Before a press: the round goes on (no zone, no clock), a pause, the gun full and cool, the last
## climb gone and the crosshair where LW_LAB_START puts it.
func _ready_press() -> void:
	arena.set("elapsed", 1.0)
	arena.set("time_left", 100.0)
	await _ticks(roundi(rng.randf_range(PAUSE_S[0], PAUSE_S[1]) * 60.0))
	p.recoil_pitch = 0.0
	p.recoil_yaw = 0.0
	var w := p.weapon()
	w.cancel_reload()
	w.ammo = int(w.def.mag)
	w.cooldown = 0.0
	w.since_shot = 99.0
	w.bloom = 0.0
	w.burst = 0
	var to := b.chest_position() - p.camera.global_position
	to.y = 0.0
	var right := Vector3.UP.cross(-to.normalized())
	var off := right * rng.randf_range(-CHEST_ERR.x, CHEST_ERR.x) + Vector3.UP * rng.randf_range(-CHEST_ERR.y, CHEST_ERR.z)
	if _start != "chest":
		off = Vector3.ZERO
	for _k in 2:
		_aim_at(b.chest_position() + off)
		if _start == "upper":
			_aim_at(b.head_position())
			p.aim_pitch -= deg_to_rad(UPPER_DEG)
		await get_tree().process_frame
		_drive_target()
		await get_tree().physics_frame
		_tick += 1
	if _start != "look":
		return
	# Looking 5-20 degrees to a side (and a little up or down), the thumb turns back onto the chest
	# on the look area as a player's does, lifts, and comes down on FIRE a moment later.
	p.aim_yaw += deg_to_rad(rng.randf_range(5.0, 20.0)) * (1.0 if rng.randf() < 0.5 else -1.0)
	p.aim_pitch += deg_to_rad(rng.randf_range(-5.0, 5.0))
	p.forget_aim_hold()
	await _ticks(rng.randi_range(6, 15))
	thumb.reset()
	var delay := rng.randi_range(5, 8)
	for _t in 90:
		_drive_target()
		var left := thumb.turn_to(b.chest_position(), 0.03, delay)
		await get_tree().physics_frame
		_tick += 1
		if left < 1.5:
			break
	thumb.stop()
	await _ticks(rng.randi_range(4, 10))


# ---------------------------------------------------------------- one cell

## Plays one cell: its presses, then its timed kills, each press seeded on its own (_begin_press,
## _seed_run). Returns {"row": the cell's numbers (_summarise), "fp": per press [number in the cell,
## family, its plan's hash, where the target stood along its run (m from its spot) and which way it
## ran as the press began, its shots (-1 for a timed kill: it stops when the bot is down)]}.
## `record`: the row goes to LW_LAB_OUT and the log.
func _cell(gun: String, dist_s: String, real_d: float, target: String, assist: String, reps: int, kills: int, cell_seed: int, record := true) -> Dictionary:
	_shots.clear()
	_rises.clear()
	var wall0 := Time.get_ticks_msec()
	var tick0 := _tick
	var def := p.weapon().def
	rng.seed = cell_seed                               # the order of the presses
	var order := []
	for fam: String in (Thumb.GESTURES.keys() if _gestures else Thumb.FAMILIES):
		for _r in reps * (2 if fam == "sloppy" else 1):
			order.append(fam)
	for i in range(order.size() - 1, 0, -1):          # (a seeded shuffle)
		var j := rng.randi_range(0, i)
		var tmp: Variant = order[i]
		order[i] = order[j]
		order[j] = tmp
	var presses := {}                                  # press id -> family
	var sizes := {}                                    # press id -> the drag's size (screen heights)
	var fp := []
	for fam: String in order:
		_begin_press(cell_seed, fp.size())
		var start := _target_start()
		var press := thumb.gesture(fam) if _gestures else thumb.make(fam)
		var plan := var_to_str(press).hash()
		await _ready_press()
		_seed_run(cell_seed, fp.size())
		presses[_press + 1] = fam
		await _run(press, false)
		sizes[_press] = float(press.size)
		fp.append([fp.size(), fam, plan, start[0], start[1], _press_shots])
	var ttk := {}
	var kill_fail := {}
	for kind: String in Thumb.KILL_FAMILIES:
		ttk[kind] = []
		kill_fail[kind] = 0
		for _i in kills:
			_begin_press(cell_seed, fp.size())
			var start := _target_start()
			var press := thumb.make(kind)
			var plan := var_to_str(press).hash()
			await _ready_press()
			_seed_run(cell_seed, fp.size())
			var res: Array = await _run(press, true)
			fp.append([fp.size(), kind, plan, start[0], start[1], -1])
			if int(res[1]) >= 0:
				(ttk[kind] as Array).append(snappedf((int(res[1]) - int(res[0])) / 60.0, 0.001))
			else:
				kill_fail[kind] = int(kill_fail[kind]) + 1
	var wall_s := (Time.get_ticks_msec() - wall0) / 1000.0
	var game_s := (_tick - tick0) / 60.0
	var row := _summarise(gun, dist_s, real_d, target, assist, presses, sizes)
	row["ttk"] = ttk
	row["kill_fail"] = kill_fail
	row["theory"] = _theory(def, real_d)
	row["speed"] = snappedf(game_s / maxf(wall_s, 0.001), 0.01)
	row["game_s"] = snappedf(game_s, 0.1)
	row["fp"] = fp
	var out := {"row": row, "fp": fp}
	if not record:
		return out
	_out.store_line(JSON.stringify(row))
	_out.flush()
	cells += 1
	var all: Dictionary = row.all
	if int(all.shots) == 0:
		bad += 1
	var fam: Dictionary = row.fam
	var sl: Dictionary = fam.get("sloppy", _blank())
	var theory: Dictionary = row.theory
	at.log_line("LAB %s %sm(%.1f) %s assist=%s: %d shots %d hits %d head (%.1f %%); first %d/%d head, later %d/%d hits (%.1f %%); sloppy >=1 head %d/%d, %.2f head/press; drag headshots %d; ttk hold %s drag %s (kills %d/%d, %d/%d); theory body %.2f s head %.2f s; speed x%.1f"
		% [gun, dist_s, real_d, target, assist, all.shots, all.hits, all.heads, 100.0 * int(all.heads) / maxf(int(all.hits), 1.0),
		all.first_heads, all.first_shots, all.later_heads, all.later_hits, 100.0 * int(all.later_heads) / maxf(int(all.later_hits), 1.0),
		sl.head1, sl.presses, float(sl.heads) / maxf(float(sl.presses), 1.0),
		all.drag_heads, str(ttk.hold), str(ttk.drag), (ttk.hold as Array).size(), kills, (ttk.drag as Array).size(), kills,
		float(theory.body_s), float(theory.head_s), float(row.speed)])
	return out


## Where the target stands along its run as a press begins (m from its spot, + to the side it
## strafes towards first) and which way it runs.
func _target_start() -> Array:
	return [snappedf((b.global_position - _base).dot(_side), 0.001), _strafe_dir]


## The cell's numbers: for each family and for all the presses together (the kills apart); for the
## drag families also by the drag's size (SIZE_BAND bands: [presses, with a head hit, head hits]).
func _summarise(gun: String, dist_s: String, real_d: float, target: String, assist: String, presses: Dictionary, sizes: Dictionary) -> Dictionary:
	var fam := {}
	for f: String in Thumb.FAMILIES + Thumb.KILL_FAMILIES + Thumb.GESTURES.keys():
		fam[f] = _blank()
	var all := _blank()
	var per_press := {}                     # press id -> [shots, heads, family]
	for s: Dictionary in _shots:
		var f := String(s.f)
		var pid := int(s.p)
		var rows: Array = [fam[f], all] if presses.has(pid) else [fam[f]]
		var hit := String(s.z) != "miss"
		var head := String(s.z) == "head"
		for r: Dictionary in rows:
			r.shots += 1
			r.hits += 1 if hit else 0
			r.heads += 1 if head else 0
			r.drag_heads += 1 if bool(s.g) else 0
			r.dealt += float(s.d)
			if int(s.i) == 0:
				r.first_shots += 1
				r.first_hits += 1 if hit else 0
				r.first_heads += 1 if head else 0
			else:
				r.later_shots += 1
				r.later_hits += 1 if hit else 0
				r.later_heads += 1 if head else 0
			if head and bool(s.g):
				pass                        # (the drag headshot's: drag_heads)
			elif head and float(s.x) > Fighter.HEAD_RADIUS + 0.05:
				r.heads_off += 1            # a head hit with the crosshair's ray clear of the head: the spread
			elif head:
				r.heads_aim += 1            # a head hit with the crosshair's ray on the head
		var pp: Array = per_press.get(pid, [0, 0, f])
		pp[0] = int(pp[0]) + 1
		pp[1] = int(pp[1]) + (1 if head else 0)
		per_press[pid] = pp
	for pid: int in presses:
		var f := String(presses[pid])
		var pp: Array = per_press.get(pid, [0, 0, f])
		var h := int(pp[1])
		for r: Dictionary in [fam[f], all]:
			r.presses += 1
			r.hist[mini(h, 3)] += 1
			r.head1 += 1 if h >= 1 else 0
			r.max_heads = maxi(int(r.max_heads), h)
		if _rises.has(pid):
			((fam[f] as Dictionary).rises as Array).append(_rises[pid])
		var size := float(sizes.get(pid, 0.0))
		if size > 0.0:
			var bands: Dictionary = (fam[f] as Dictionary).bands
			var key := str(int(size / SIZE_BAND) * roundi(SIZE_BAND * 100.0))
			var band: Array = bands.get(key, [0, 0, 0])
			band[0] = int(band[0]) + 1
			band[1] = int(band[1]) + (1 if h >= 1 else 0)
			band[2] = int(band[2]) + h
			bands[key] = band
	for pid: int in per_press:
		if not presses.has(pid):
			var pp: Array = per_press[pid]
			var r: Dictionary = fam[String(pp[2])]
			r.presses += 1
			r.head1 += 1 if int(pp[1]) >= 1 else 0
	for f: String in fam.keys():
		if int((fam[f] as Dictionary).shots) == 0 and int((fam[f] as Dictionary).presses) == 0:
			fam.erase(f)
	return {"gun": gun, "dist": float(dist_s), "real_d": snappedf(real_d, 0.1), "target": target, "assist": assist,
		"k": snappedf(clampf(float(p.call("_assist_strength")), 0.0, 1.0) if p.assist_on else 0.0, 0.001),
		"interval": float(p.weapon().def.interval), "auto": bool(p.weapon().def.auto), "all": all, "fam": fam}


func _blank() -> Dictionary:
	return {"presses": 0, "shots": 0, "hits": 0, "heads": 0, "drag_heads": 0, "heads_aim": 0, "heads_off": 0, "dealt": 0.0,
		"first_shots": 0, "first_hits": 0, "first_heads": 0, "later_shots": 0, "later_hits": 0, "later_heads": 0,
		"head1": 0, "max_heads": 0, "hist": [0, 0, 0, 0], "bands": {}, "rises": []}


## The fewest shots (a shell's pellets all on) that take KILL_HP through the armour at distance d,
## on the body and on the head, and how long they take from the first (reloads included).
static func _theory(def: Dictionary, d: float) -> Dictionary:
	var out := {}
	for zone: String in ["body", "head"]:
		var cut := Weapons.HELMET_REDUCTION if zone == "head" else Weapons.VEST_REDUCTION
		var per := roundf(Weapons.damage_at(def, float(def.damage), d) * Weapons.zone_mult(def, zone, d) * Weapons.pen_mult(def, zone) * (1.0 - cut))
		var hit := per * int(def.pellets)
		var n := int(ceil(KILL_HP / maxf(hit, 1.0)))
		var mag := maxi(int(def.mag), 1)
		out[zone + "_shots"] = n
		out[zone + "_s"] = snappedf((n - 1) * float(def.interval) + floorf((n - 1) / float(mag)) * float(def.reload), 0.001)
		out[zone + "_dmg"] = hit
	return out
