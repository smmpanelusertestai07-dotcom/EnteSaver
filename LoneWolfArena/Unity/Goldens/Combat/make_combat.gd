extends SceneTree
## unity/combat STEP 1: the goldens of the guns and the damage, made by the real Godot game on main (the worktree's own
## LoneWolfArena: weapons.gd, weapon_state.gd, fighter.gd, player.gd and bot.gd run as they are). One file,
## combat.json, read by the combat lane's Unity tests (Tests/Core.Rules/Combat, Tests/Game/Fighters):
##   sources        the Godot files and their last commits on main when the golden was made
##   constants      weapons.gd's tables (PICKABLE, DEFAULT_PICK, the kit's indexes, CYCLE, CLASS_MOVE, GUN_MOVE_MAX, the
##                  armour, ATTACH_EFFECT, STATS and the two curves), fighter.gd's and player.gd's combat constants
##   defs           every DEFS entry as it is, in DEFS order
##   rows           weapons.gd's functions over a grid of their inputs (damage_at, zone_mult, pen_mult, after_armor,
##                  hit_cap, hit_rate, min_interval, stat_bars, stats_of, _curve, magazine_text, attach_effect,
##                  move_mult, is_melee, gun_ids, models, icons, blast_mult) and fighter.gd's hit_points / armor_mult
##   spread_dir     Weapons.spread_dir over forwards and cones, drawn in turn from one RandomNumberGenerator of SEED
##   weapon_state   a WeaponState of every weapon through the same program of shots, ticks and reloads (WS_PROGRAM),
##                  each step's state after it
##   spread         current_spread() of a Bot (fighter.gd's) and of the Player (player.gd's: no assist target) on the
##                  floor and in the air, standing, crouched and prone, from the hip and aiming, still and moving,
##                  with bloom, a moment after a shot and after a pause
##   recoil         player.gd _apply_recoil(w) after each w.on_fire() of a burst (no assist target: the climb shows
##                  and RECOIL_KEEP stays in the aim), the Player's rng seeded with SEED, then its _process(delta)
##                  frames easing the climb and the kick back (w.tick(delta) before each, as a physics tick before the
##                  frame): every gun, standing from the hip, aiming, crouched and prone
##   skeleton       the Player standing on the floor at the origin facing 0 in each stance (STAND, CROUCH, PRONE),
##                  after its idle has played SETTLE_FRAMES frames: every hit zone of fighter.gd (HITBOX_DEFS) as
##                  _update_hitboxes() placed it (its zone, shape, centre, local Y axis, radius and height), the bones
##                  they and the aim assist read (bone_position), head_up(), muzzle_position(), head_position(),
##                  chest_position(), eye_height(): the stand-in skeleton of the Unity fighters until the hero lane's
##                  character model gives its own bones; CROUCH with its hips lower (Fighter.CROUCH_LOW, tools/match/low_crouch.gd)
## Godot space throughout: right-handed, -Z forward, Y up, radians; GDScript floats are doubles, a Vector3's parts
## float32 (written as the doubles they are).
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file. The game's scripts are
## loaded at run time (load()): a -s script is compiled before the autoloads exist, and the game's code names them.

const MAIN := "041233d"
const SOURCES := ["scripts/weapons.gd", "scripts/weapon_state.gd", "scripts/fighter.gd", "scripts/player.gd",
	"scripts/bot.gd", "scripts/secure_num.gd"]
const SEED := 20261211
const FRAME := 1.0 / 60.0
const SETTLE_FRAMES := 90
const ZONES := ["head", "body", "limb", "zone", "fall", "arm"]
## The WeaponState program: ["fire"] fires when can_fire() (on_fire()), ["tick", dt], ["ticks", n, dt] (n ticks, the
## row says which returned true), ["reload"] (start_reload()), ["cancel"] (cancel_reload()), ["empty"] (fires and ticks
## its interval while it can, at most 80 times), ["reserve", n] (sets reserve), ["ammo", n] (sets ammo).
const WS_PROGRAM := [
	["fire"], ["tick", FRAME], ["fire"], ["tick", 0.1], ["fire"], ["tick", 0.05], ["fire"], ["tick", 0.2],
	["ticks", 30, FRAME], ["reload"], ["ticks", 20, FRAME], ["cancel"], ["fire"], ["reload"], ["ticks", 240, FRAME],
	["empty"], ["fire"], ["reload"], ["ticks", 30, FRAME], ["fire"], ["ticks", 240, FRAME], ["reserve", 3],
	["empty"], ["reload"], ["ticks", 240, FRAME], ["reload"], ["empty"], ["reload"], ["ticks", 240, FRAME],
	["ammo", 0], ["reserve", 0], ["reload"], ["fire"], ["tick", 0.5], ["ticks", 12, 0.04],
]

var low_crouch_gd                       # tools/match/low_crouch.gd
var weapons_gd                          # the game's scripts (untyped: their constants are read by name)
var weapon_state_gd
var fighter_gd
var player_gd
var bot_gd
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_combat: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
		quit(2)
		return
	_run()


## Why this run would touch a Godot user folder that is not its own ("" when it is its own): XDG_DATA_HOME must be
## set, must not be the machine's shared default, and must hold the user folder Godot uses.
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set (Godot would use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _fail(why: String) -> void:
	_failed = true
	printerr("make_combat FAIL: ", why)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_combat.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	weapons_gd = load("res://scripts/weapons.gd")
	weapon_state_gd = load("res://scripts/weapon_state.gd")
	fighter_gd = load("res://scripts/fighter.gd")
	low_crouch_gd = load("res://tools/match/low_crouch.gd")
	player_gd = load("res://scripts/player.gd")
	bot_gd = load("res://scripts/bot.gd")
	for s: Variant in [weapons_gd, weapon_state_gd, fighter_gd, player_gd, bot_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	var g := {"main": MAIN, "godot": Engine.get_version_info().string, "seed": SEED,
		"space": "godot (right-handed, -Z forward, Y up, radians)"}
	g["sources"] = _sources()
	g["constants"] = _constants()
	var defs := {}
	for id: String in weapons_gd.DEFS:
		defs[id] = weapons_gd.DEFS[id]
	g["def_order"] = weapons_gd.DEFS.keys()
	g["defs"] = defs
	g["rows"] = _rows()
	g["spread_dir"] = _spread_dirs()
	g["weapon_state"] = _weapon_states()
	var stage := Node3D.new()
	stage.name = "CombatStage"
	root.add_child(stage)
	var floor := StaticBody3D.new()
	floor.collision_layer = fighter_gd.LAYER_WORLD
	floor.collision_mask = 0
	var cs := CollisionShape3D.new()
	var box := BoxShape3D.new()
	box.size = Vector3(200.0, 2.0, 200.0)
	cs.shape = box
	floor.add_child(cs)
	stage.add_child(floor)
	floor.global_position = Vector3(0.0, -1.0, 0.0)
	var p: Variant = player_gd.new()
	p.name = "Player"
	stage.add_child(p)
	p.global_position = Vector3.ZERO
	p.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	p.reset_for_round(Vector3.ZERO, 0.0)
	var b: Variant = bot_gd.new()
	b.name = "Bot"
	stage.add_child(b)
	b.global_position = Vector3(30.0, 0.0, 0.0)
	b.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	b.reset_for_round(Vector3(30.0, 0.0, 0.0), 0.0)
	b.frozen = true
	for i in 4:
		await physics_frame
	g["skeleton"] = await _skeleton(p)
	p.set_process(false)
	p.set_physics_process(false)
	b.set_process(false)
	b.set_physics_process(false)
	g["spread"] = await _spreads(p, b)
	g["recoil"] = _recoils(p)
	p.queue_free()
	b.queue_free()
	stage.queue_free()
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("combat.json"), FileAccess.WRITE)
	if f == null:
		_fail("cannot write combat.json: %s" % error_string(FileAccess.get_open_error()))
		quit(1)
		return
	f.store_string(_json(g, "") + "\n")
	f.close()
	print("make_combat wrote combat.json")
	quit(0)


## The Godot files this golden runs, each with its last commit (read from git by the caller: the run has no git; the
## header of each file is the proof it is main's: the golden says which main it was made at).
func _sources() -> Array:
	return SOURCES.duplicate()


func _constants() -> Dictionary:
	var w = weapons_gd
	var curve := func(points: Array) -> Array:
		var o := []
		for v: Vector2 in points:
			o.append([v.x, v.y])
		return o
	var c := {
		"NUMBERS_V": w.NUMBERS_V, "PICKABLE": w.PICKABLE, "DEFAULT_PICK": w.DEFAULT_PICK, "GUN": w.GUN,
		"FISTS": w.FISTS, "SIDE": w.SIDE, "SIDEARM": w.SIDEARM, "CYCLE": w.CYCLE, "CLASS_MOVE": w.CLASS_MOVE,
		"GUN_MOVE_MAX": w.GUN_MOVE_MAX, "HELMET_REDUCTION": w.HELMET_REDUCTION, "VEST_REDUCTION": w.VEST_REDUCTION,
		"VEST_EXPLOSION": w.VEST_EXPLOSION, "ATTACH_EFFECT": w.ATTACH_EFFECT, "STATS": w.STATS,
		"DAMAGE_CURVE": curve.call(w.DAMAGE_CURVE), "RATE_CURVE": curve.call(w.RATE_CURVE),
	}
	var f = fighter_gd
	c["fighter"] = {"MAX_HP": f.MAX_HP, "MELEE_RANGE": f.MELEE_RANGE, "THROW_RELEASE": f.THROW_RELEASE,
		"START_MEDKITS": f.START_MEDKITS, "START_SHIELDS": f.START_SHIELDS, "START_GRENADES": f.START_GRENADES,
		"HEAL_WINDUP": f.HEAL_WINDUP, "HEAL_RATE": f.HEAL_RATE, "HEAL_AMOUNT": f.HEAL_AMOUNT, "HEAL_TIME": f.HEAL_TIME,
		"HEAD_RADIUS": f.HEAD_RADIUS, "HEAD_LIFT": f.HEAD_LIFT, "HITBOX_DEFS": f.HITBOX_DEFS,
		"LAYER_WORLD": f.LAYER_WORLD, "LAYER_BODY": f.LAYER_BODY, "LAYER_HITBOX": f.LAYER_HITBOX,
		"LAYER_SHIELD": f.LAYER_SHIELD, "MASK_SHOT": f.MASK_SHOT, "MASK_SIGHT": f.MASK_SIGHT}
	var p = player_gd
	c["player"] = {"PUNCH_RECOVER": p.PUNCH_RECOVER, "CLIMB_SHARE": p.CLIMB_SHARE, "CLIMB_EASE": p.CLIMB_EASE,
		"CLIMB_RECOVER": p.CLIMB_RECOVER, "CLIMB_GAP": p.CLIMB_GAP, "SHOW_TOP_F": p.SHOW_TOP_F,
		"SHOW_HEAD": p.SHOW_HEAD, "RECOIL_KEEP": p.RECOIL_KEEP, "ASSIST": p.ASSIST,
		"DRAG_HEAD_SPEED": p.DRAG_HEAD_SPEED, "DRAG_HEAD_MIN": p.DRAG_HEAD_MIN, "DRAG_HEAD_WINDOW": p.DRAG_HEAD_WINDOW,
		"DRAG_HEAD_REACH": p.DRAG_HEAD_REACH, "DRAG_HEAD_SPREAD": p.DRAG_HEAD_SPREAD,
		"DRAG_HEAD_PELLETS": p.DRAG_HEAD_PELLETS, "HEAD_AFTER_F": p.HEAD_AFTER_F,
		"DRAG_SHOT_WINDOW": p.DRAG_SHOT_WINDOW, "DRAG_SHOT_START": p.DRAG_SHOT_START, "HOLD_F_MIN": p.HOLD_F_MIN,
		"MAGNET_KEEP": p.MAGNET_KEEP, "FOV_HIP": p.FOV_HIP, "PITCH_MIN": p.PITCH_MIN, "PITCH_MAX": p.PITCH_MAX}
	return c


func _ids() -> Array:
	return weapons_gd.DEFS.keys()


func _rows() -> Dictionary:
	var w = weapons_gd
	var r := {}
	var damage := []
	var zone := []
	for id: String in _ids():
		var d: Dictionary = w.DEFS[id]
		var fs := float(d.falloff_start)
		var rg := float(d.range)
		for dist: float in [0.0, 1.0, fs * 0.5, fs - 0.01, fs, fs + 0.01, (fs + rg) * 0.5, rg - 0.01, rg, rg + 5.0,
				rg * 1.6, 500.0, 10.0, 11.0, 20.0, 25.0]:
			damage.append([id, float(d.damage), dist, w.damage_at(d, float(d.damage), dist)])
			for z: String in ZONES:
				zone.append([id, z, dist, w.zone_mult(d, z, dist)])
		damage.append([id, 100.0, (fs + rg) * 0.5, w.damage_at(d, 100.0, (fs + rg) * 0.5)])
		zone.append([id, "head", -1.0, w.zone_mult(d, "head")])
	r["damage_at"] = damage
	r["zone_mult"] = zone
	var pen := []
	for id: String in _ids():
		for z: String in ZONES:
			pen.append([id, z, w.pen_mult(w.DEFS[id], z)])
	r["pen_mult"] = pen
	var armor := []
	for amount: float in [0.0, 19.5, 54.0, 137.8, 1000.5]:
		for z: String in ZONES:
			for vh: Array in [[0.5, 0.45], [0.0, 0.0], [0.3, 0.2]]:
				armor.append([amount, z, vh[0], vh[1], w.after_armor(amount, z, float(vh[0]), float(vh[1]))])
	r["after_armor"] = armor
	r["blast_mult"] = w.blast_mult()
	var f: Variant = fighter_gd.new()
	var hp := []
	var am := []
	for z: String in ZONES:
		am.append([z, f.armor_mult(z)])
		for amount: float in [0.0, 0.4, 0.5, 1.5, 2.5, 19.5, 54.0, 77.77, 140.4, 400.0, -3.0, 0.25, 21.3 * 2.0]:
			hp.append([amount, z, f.hit_points(amount, z)])
	f.free()
	r["hit_points"] = hp
	r["armor_mult"] = am
	var sets := [["ar"], ["ar", "fists"], ["sniper", "fists", "sidearm"], ["lever"], ["sg", "fists", "sidearm"],
		_ids(), ["fists"]]
	var cap := []
	var rate := []
	var mi := []
	for s: Array in sets:
		var ds := []
		for id: String in s:
			ds.append(w.DEFS[id])
		for z: String in ["head", "body", "limb"]:
			cap.append([s, z, w.hit_cap(ds, z)])
		var hr: Vector2 = w.hit_rate(ds)
		rate.append([s, [hr.x, hr.y]])
		mi.append([s, w.min_interval(ds)])
	r["hit_cap"] = cap
	r["hit_rate"] = rate
	r["min_interval"] = mi
	var bars := []
	for id: String in _ids() + ["nope"]:
		bars.append([id, w.stat_bars(id)])
	r["stat_bars"] = bars
	var odd: Dictionary = (w.DEFS["ar"] as Dictionary).duplicate(true)
	odd["pellets"] = 3
	odd["interval"] = 0.004
	odd["reload"] = 5.0
	odd["pen"] = 1.5
	odd["move"] = 2.0
	odd["spread_per_shot"] = 9.0
	var odd2: Dictionary = (w.DEFS["fists"] as Dictionary).duplicate(true)
	odd2["melee"] = false
	odd2["move"] = 0.9
	r["stats_of"] = [["ar", {"pellets": 3, "interval": 0.004, "reload": 5.0, "pen": 1.5, "move": 2.0,
		"spread_per_shot": 9.0}, w.stats_of(odd)], ["fists", {"melee": false, "move": 0.9}, w.stats_of(odd2)]]
	var curves := []
	for x: float in [-5.0, 0.0, 30.0, 59.99, 60.0, 61.0, 100.0, 219.0, 220.0, 300.0]:
		curves.append(["DAMAGE_CURVE", x, w._curve(x, w.DAMAGE_CURVE)])
	for x: float in [-1.0, 0.0, 0.5, 0.75, 1.0, 3.4, 9.99, 10.0, 12.0, 14.5, 14.2857, 20.0]:
		curves.append(["RATE_CURVE", x, w._curve(x, w.RATE_CURVE)])
	r["curve"] = curves
	var mags := []
	for id: String in _ids() + ["nope"]:
		mags.append([id, w.magazine_text(id)])
	r["magazine_text"] = mags
	var att := []
	for id: String in _ids() + ["nope"]:
		for a: String in (w.ATTACH_EFFECT as Dictionary).keys() + ["LASER"]:
			att.append([a, id, w.attach_effect(a, id)])
	r["attach_effect"] = att
	var mm := []
	for id: String in _ids():
		mm.append([id, w.move_mult(w.DEFS[id]), w.is_melee(w.DEFS[id])])
	mm.append(["ar+move2", w.move_mult(odd), w.is_melee(odd)])
	mm.append(["fists-melee", w.move_mult(odd2), w.is_melee(odd2)])
	r["move_mult"] = mm
	r["gun_ids"] = w.gun_ids()
	r["models"] = w.models()
	r["icons"] = w.icons()
	return r


func _v(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


func _spread_dirs() -> Dictionary:
	var rng := RandomNumberGenerator.new()
	rng.seed = SEED
	var forwards := [Vector3(0.0, 0.0, -1.0), Vector3(0.3, -0.1, -0.9).normalized(), Vector3(0.0, 0.99, -0.141).normalized(),
		Vector3(0.0, -1.0, 0.0), Vector3(1.0, 0.0, 0.0), Vector3(-0.2, 0.979, 0.04).normalized()]
	var rows := []
	for pass_i in 2:
		for fwd: Vector3 in forwards:
			for angle: float in [0.0, 0.001, 0.0011, 0.25, 1.1, 2.8, 6.0, 8.0, 12.5]:
				rows.append([_v(fwd), angle, _v(weapons_gd.spread_dir(fwd, angle, rng))])
	return {"seed": SEED, "rows": rows, "state_after": str(rng.state)}


func _ws_row(w: Variant, step: Array, result: Variant) -> Array:
	return [step, result, w.ammo, w.reserve, w.cooldown, w.reloading, w.reload_left, w.bloom, w.burst, w.since_shot,
		w.can_fire(), w.can_reload(), w.reload_progress(), w.infinite()]


func _weapon_states() -> Dictionary:
	var out := {}
	for id: String in _ids():
		var w: Variant = weapon_state_gd.new(id)
		var rows := [_ws_row(w, ["new"], null)]
		for step: Array in WS_PROGRAM:
			var result: Variant = null
			match String(step[0]):
				"fire":
					result = w.can_fire()
					if result:
						w.on_fire()
				"tick":
					result = w.tick(float(step[1]))
				"ticks":
					var done := []
					for i in int(step[1]):
						if w.tick(float(step[2])):
							done.append(i)
					result = done
				"reload":
					result = w.start_reload()
				"cancel":
					w.cancel_reload()
				"empty":
					var n := 0
					while w.can_fire() and n < 80:
						w.on_fire()
						w.tick(float(w.def.interval))
						n += 1
					result = n
				"reserve":
					w.reserve = int(step[1])
				"ammo":
					w.ammo = int(step[1])
				_:
					_fail("unknown step %s" % str(step))
			rows.append(_ws_row(w, step, result))
		out[id] = rows
	return {"columns": ["step", "result", "ammo", "reserve", "cooldown", "reloading", "reload_left", "bloom", "burst",
		"since_shot", "can_fire", "can_reload", "reload_progress", "infinite"], "program": WS_PROGRAM, "runs": out}


## current_spread() of the Bot (fighter.gd's own) and the Player (player.gd's) in a grid of states.
func _spreads(p: Variant, b: Variant) -> Dictionary:
	var rows := []
	var cases := [
		# [stance, ads, speed, bloom, since_shot]
		[0, false, 0.0, 0.0, 99.0], [0, true, 0.0, 0.0, 99.0], [0, false, 2.3, 0.0, 99.0], [0, false, 9.0, 0.0, 99.0],
		[0, true, 4.6, 0.6, 0.1], [1, false, 0.0, 0.3, 0.2], [1, true, 1.6, 1.0, 0.35], [2, false, 0.7, 0.0, 0.36],
		[2, true, 0.0, 2.5, 0.05], [0, false, 3.0, 1.2, 0.5],
	]
	for id: String in _ids():
		for who: Variant in [b, p]:
			who.set_loadout(id)
		for c: Array in cases:
			for who: Variant in [b, p]:
				_put(who, Vector3(30.0, 0.0, 0.0) if who == b else Vector3.ZERO, int(c[0]), true)
				who.ads = bool(c[1])
				who.velocity = Vector3(float(c[2]) * 0.6, 0.0, -float(c[2]) * 0.8)
				var w: Variant = who.weapon()
				w.bloom = float(c[3])
				w.since_shot = float(c[4])
			rows.append([id, c, true, b.current_spread(), p.current_spread()])
		# in the air (no floor under the body since its last move_and_slide)
		for who: Variant in [b, p]:
			_put(who, (Vector3(30.0, 0.0, 0.0) if who == b else Vector3.ZERO) + Vector3.UP * 5.0, 0, false)
			who.ads = false
			who.velocity = Vector3(1.0, 0.0, 0.0)
			var w: Variant = who.weapon()
			w.bloom = 0.4
			w.since_shot = 0.2
		rows.append([id, [0, false, 1.0, 0.4, 0.2], false, b.current_spread(), p.current_spread()])
	for who: Variant in [b, p]:
		_put(who, Vector3(30.0, 0.0, 0.0) if who == b else Vector3.ZERO, 0, true)
		who.set_loadout(weapons_gd.DEFAULT_PICK)
	await physics_frame
	return {"columns": ["id", "case [stance, ads, speed, bloom, since_shot]", "on_floor", "bot (fighter.gd)",
		"player (player.gd)"], "rows": rows}


## Puts a fighter at `pos` in `stance`, still, its floor state from one move_and_slide there (on_floor: on the floor;
## else in the air).
func _put(f: Variant, pos: Vector3, stance: int, on_floor: bool) -> void:
	f.global_position = pos
	f.set_stance(stance, true)
	f.velocity = Vector3.ZERO if on_floor else Vector3(0.0, 0.5, 0.0)
	f.move_and_slide()
	if f.is_on_floor() != on_floor:
		_fail("the fighter is not where the spread case needs it (on floor %s)" % str(on_floor))


func _recoils(p: Variant) -> Dictionary:
	var runs := []
	for id: String in _ids():
		for c: Array in [[0, false], [0, true], [1, false], [2, true]]:
			p.set_loadout(id)
			_put(p, Vector3.ZERO, int(c[0]), true)
			p.ads = bool(c[1])
			p.rng.seed = SEED
			p.recoil_pitch = 0.0
			p.recoil_yaw = 0.0
			p._punch = 0.0
			p.shake = 0.0
			p.aim_pitch = 0.0
			p.aim_yaw = 0.0
			var w: Variant = p.weapon()
			var shots := 16 if bool(w.def.auto) else 4
			var rows := []
			for i in shots:
				w.on_fire()
				p._apply_recoil(w)
				rows.append(["shot", w.burst, p.recoil_pitch, p.recoil_yaw, p._punch, p.aim_pitch, p.shake])
				for k in 2:
					w.tick(FRAME)
					p._process(FRAME)
					rows.append(["frame", w.since_shot, p.recoil_pitch, p.recoil_yaw, p._punch, p.aim_pitch, p.shake])
			for k in 50:
				w.tick(FRAME)
				p._process(FRAME)
				rows.append(["frame", w.since_shot, p.recoil_pitch, p.recoil_yaw, p._punch, p.aim_pitch, p.shake])
			runs.append({"id": id, "stance": c[0], "ads": c[1], "rows": rows})
	p.ads = false
	p.set_stance(0, true)
	return {"columns": ["what", "burst (shot) or since_shot (frame)", "recoil_pitch", "recoil_yaw", "_punch",
		"aim_pitch", "shake"], "runs": runs}


func _skeleton(p: Variant) -> Dictionary:
	var stances := {}
	var bones := ["head", "neck", "spine1", "spine2", "spine3", "pelvis", "upperarm_l", "upperarm_r", "lowerarm_l",
		"lowerarm_r", "hand_l", "hand_r", "thigh_l", "thigh_r", "calf_l", "calf_r", "foot_l", "foot_r", "ball_l",
		"ball_r"]
	for s: int in [0, 1, 2]:
		p.reset_for_round(Vector3.ZERO, 0.0)
		p.set_stance(s, true)
		for i in SETTLE_FRAMES:
			await physics_frame
		await process_frame
		p._update_hitboxes()
		var zones := {}
		for key: String in fighter_gd.HITBOX_DEFS:
			var area: Area3D = p._boxes[key]
			var shape: Shape3D = (area.get_child(0) as CollisionShape3D).shape
			var xf := area.global_transform
			var z := {"zone": String(area.get_meta("zone")), "centre": _v(xf.origin), "axis": _v(xf.basis.y)}
			if shape is SphereShape3D:
				z["shape"] = "sphere"
				z["radius"] = (shape as SphereShape3D).radius
			else:
				z["shape"] = "capsule"
				z["radius"] = (shape as CapsuleShape3D).radius
				z["height"] = (shape as CapsuleShape3D).height
			zones[key] = z
		var at := {}
		for bone: String in bones:
			at[bone] = p.model.bone_position(bone)
		var low := float(fighter_gd.CROUCH_LOW) if s == 1 else 0.0
		if s == 1:                   # (the hips lower than in the clip: low_crouch.gd)
			at = low_crouch_gd.bones(at, low)
			for key: String in zones:
				var z: Array = low_crouch_gd.zone(fighter_gd.HITBOX_DEFS[key], at, p.model.head_up(), fighter_gd.HEAD_LIFT)
				zones[key]["centre"] = _v(z[0])
				if zones[key]["shape"] == "capsule":
					zones[key]["axis"] = _v(z[1])
		var bone_pos := {}
		for bone: String in bones:
			bone_pos[bone] = _v(at[bone])
		stances[str(s)] = {"position": _v(p.global_position), "aim_yaw": p.aim_yaw, "aim_pitch": p.aim_pitch,
			"on_floor": p.is_on_floor(), "zones": zones, "bones": bone_pos, "head_up": _v(p.model.head_up()),
			"muzzle": _v(p.model.muzzle_position() + Vector3.DOWN * low), "head_position": _v(p.head_position() + Vector3.DOWN * low),
			"chest_position": _v(p.chest_position() + Vector3.DOWN * low), "eye_height": p.eye_height()}
	p.reset_for_round(Vector3.ZERO, 0.0)
	return {"frames": SETTLE_FRAMES, "stances": stances}


## JSON with full double precision (shortest round trip) and one line per list of plain values (a row, an input),
## so a diff shows what changed (make_motion.gd _json).
static func _json(v: Variant, indent: String) -> String:
	var inner := indent + "\t"
	if v is Dictionary:
		var d: Dictionary = v
		if d.is_empty():
			return "{}"
		var parts := PackedStringArray()
		for k: Variant in d:
			parts.append(inner + JSON.stringify(str(k)) + ": " + _json(d[k], inner))
		return "{\n" + ",\n".join(parts) + "\n" + indent + "}"
	if v is Array:
		var a: Array = v
		var flat := true
		for e: Variant in a:
			if e is Dictionary or e is Array:
				flat = false
				break
		var parts := PackedStringArray()
		if flat:
			for e: Variant in a:
				parts.append(JSON.stringify(e, "", false, true))
			return "[" + ", ".join(parts) + "]"
		for e: Variant in a:
			parts.append(inner + _json(e, inner))
		return "[\n" + ",\n".join(parts) + "\n" + indent + "]"
	return JSON.stringify(v, "", false, true)
