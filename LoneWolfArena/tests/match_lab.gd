extends Node
## MATCH LAB, a measuring tool (no pass / fail; tools/qa/run_checks.sh does not run it): whole
## offline matches played by a pilot with a player's thumb (tests/thumb.gd) against the game's own
## bots, at the game's own pace (no --fixed-fps: the bots' alert and shield timers and the
## animations run on the wall clock, so a match keeps time with it; each logs the game's speed):
##   godot --headless --path . -- --autotest=script:res://tests/match_lab.gd
## LW_MATCH_MODE:
##   solo   TRAINING GROUND against the bot (1 v 1), LW_MATCH_LEVEL 0 EASY, 1 NORMAL (default), 2 HARD
##   duo    TRAINING GROUND DUO: the player and a bot teammate against two bots
##   squad  TRAINING GROUND SQUAD: 4 against 4
## (The target dummy: tests/aim_lab.gd with LW_LAB_PRACTICE=1.)
## The pilot walks the navigation mesh toward the nearest enemy (into the safe zone when out of
## it, turning the view along the way); when an enemy comes into sight it reacts after 0.25-0.4 s
## (out of sight for less than LOST_S, behind a post or a corner's edge, is no new sighting),
## turns onto its chest with a look drag, lifts, and fires press after press (the thumb's families,
## weighted as players fight: WEIGHTS), strafing in most presses and now and then crouched. Out
## of sight and not hit for HEAL_QUIET_S it heals below HEAL_BELOW and (DUO, SQUAD) revives a
## knocked teammate.
## The gun: LW_MATCH_GUN, a pickable weapon id (in the 1 v 1 both fighters', the game's own rule;
## in a team match the player's, the bots pick theirs); unset: a random one at each of the
## player's picks, the bot picking on its own turns.
## Other options: LW_MATCH_MATCHES (default 1), LW_MATCH_SEED (1), LW_MATCH_OUT (JSON lines,
## outside the project; default user://match_lab.jsonl), LW_MATCH_MAX_S (game seconds a match at
## most, default 900), LW_MATCH_TRACE (1: a line for each sighting, press, heal and hit taken),
## LW_ROUNDS_TO_WIN (the game's own: the rounds a match is played to).
## Per match: the result and the rounds (length, winner, the player's gun), the player's shots, hits
## and head hits by press family (shots that only hit a knocked enemy apart), the time to kill (the
## player's first hit on an enemy to its going down: knocked or out; "s" over the enemy's life, a
## fight broken off and taken up again counted from its first hit, "fight" from the first hit of
## the last fight: hits at most FIGHT_GAP_S apart) and to be killed (the same, from the damage the
## player took until it went down; a knocked player's finish is not counted again; "hp0": the HP the
## one going down had when that last fight began, -1 if not seen: the fights begun at full HP compare
## with a 200 HP time to kill), and the shots, hits and head hits of the bots on either side.
## Prints "MATCH ..." lines and "MATCH LAB DONE matches=N bad=M" (bad: a match that never ended);
## exits with M.

const Thumb := preload("res://tests/thumb.gd")
const TICK := 1.0 / 60.0
const MODES := {"solo": 0, "duo": 2, "squad": 4}
const WEIGHTS := {"spray": 30, "burst": 20, "through": 15, "sloppy": 15, "flick": 10, "fire_drag": 10}
const SEE_M := 70.0
const AIM_OK_DEG := 1.5           # the look drag is done this close to the chest (degrees) ...
const AIM_MAX_S := 1.5            # ... or after this long
const HEAL_BELOW := 150.0
const HEAL_QUIET_S := 2.0
const REVIVE_GO_M := 25.0
const LOST_S := 0.35              # out of sight this long: the enemy is lost (shorter: still the same fight)
const FIGHT_GAP_S := 3.0          # a fight goes on while the hits come at most this far apart

var bad := 0
var at: Node
var arena: Node
var p: Player
var thumb: Thumb
var rng := RandomNumberGenerator.new()
var _out: FileAccess
var _mode := "solo"
var _gun := ""
var _tick := 0
var _phase := -1
var _prep_round := -1
var _prep_ticks := 0
# the pilot
var _foe: Fighter
var _react := 0.0
var _aim_t := 0.0
var _gap := 0.0
var _armed := false
var _pressing := false
var _crouched := false
var _strafe := 0.0
var _strafe_t := 0.0
var _quiet := 0.0
var _unseen := 0.0
var _path := PackedVector3Array()
var _path_i := 0
var _path_t := 0.0
var _family := ""
# the numbers
var _fam := {}                    # family -> {"presses", "shots", "hits", "heads", "head1", "down_shots"}
var _press_heads := 0
var _press_shots := 0
var _shot_head := 0.0
var _shot_body := 0.0
var _shot_down := false
var _first_hit := {}              # enemy -> the tick of the player's first hit on it (this life)
var _fight_hit := {}              # enemy -> the tick of the player's first hit on it in this fight
var _last_hit := {}               # enemy -> the tick of the player's last hit on it
var _shot_hp := {}                # enemy -> [tick, its HP before the player's first hit of that tick]
var _fight_hp := {}               # enemy -> its HP when the player's last fight with it began
var _downed_at := {}              # fighter -> the tick it went down (knocked or out)
var _hurt_since := -1             # the tick of the first damage the player took (this life)
var _hurt_last := -100000         # the tick of the last damage it took
var _hurt_fight := -1             # the tick of the first damage it took in this fight
var _hurt_hp := Fighter.MAX_HP    # the player's HP when that fight began
var _trace := false
var _ttk: Array = []
var _ttd: Array = []
var _rounds: Array = []
var _round_t0 := 0
var _round_score := [0, 0]


func run(autotest: Node) -> int:
	at = autotest
	_mode = _env("LW_MATCH_MODE", "solo")
	var level := clampi(int(_env("LW_MATCH_LEVEL", "1")), 0, 2)
	_gun = _env("LW_MATCH_GUN", "")
	var matches := maxi(int(_env("LW_MATCH_MATCHES", "1")), 1)
	var seed_base := int(_env("LW_MATCH_SEED", "1"))
	var max_s := float(_env("LW_MATCH_MAX_S", "900"))
	var out_path := _env("LW_MATCH_OUT", "user://match_lab.jsonl")
	_trace = _env("LW_MATCH_TRACE", "0") == "1"
	if not MODES.has(_mode) or (_gun != "" and not _gun in Weapons.PICKABLE) or out_path.begins_with("res://"):
		at.log_line("MATCH LAB: LW_MATCH_MODE solo, duo or squad; LW_MATCH_GUN a pickable gun; LW_MATCH_OUT outside the project")
		return 2
	_out = FileAccess.open(out_path, FileAccess.WRITE)
	if _out == null:
		at.log_line("MATCH LAB: cannot write " + out_path)
		return 2
	Game.practice = false
	Game.settings.difficulty = level
	at.log_line("MATCH LAB mode=%s level=%d gun=%s matches=%d seed=%d rounds_to_win=%d"
		% [_mode, level, _gun if _gun != "" else "picked", matches, seed_base, Game.rounds_to_win()])
	for m in matches:
		rng.seed = hash([seed_base, _mode, level, _gun, m])
		await _match(m, level, max_s)
	_out.close()
	at.log_line("MATCH LAB DONE matches=%d bad=%d" % [matches, bad])
	return bad


func _env(key: String, fallback: String) -> String:
	var v := OS.get_environment(key).strip_edges()
	return v if v != "" else fallback


func _log(what: String) -> void:
	if _trace:
		at.log_line("MATCH t=%.2f %s" % [_tick * TICK, what])


# ---------------------------------------------------------------- one match

func _match(index: int, level: int, max_s: float) -> void:
	var size: int = MODES[_mode]
	Game.team_match = TeamArena.offline_match(size, "training", level) if size > 0 else {}
	Game.goto_arena()
	await at.wait(1.0)
	arena = get_tree().current_scene
	p = arena.get("player")
	if p == null or not arena.has_method("closest_nav_point"):
		at.log_line("MATCH %d: no arena" % index)
		bad += 1
		return
	thumb = Thumb.new(p, rng)
	p.rng.seed = rng.seed + 1
	_reset_numbers()
	p.fired.connect(_on_fired)
	p.hit_landed.connect(_on_hit)
	p.damaged.connect(_on_hurt)
	p.died.connect(_on_player_down)
	p.knocked_down.connect(_on_player_down)
	p.revived.connect(func(_v: Fighter, _by: Fighter) -> void: _hurt_since = -1)
	for f: Fighter in _fighters():
		if _enemy(f):
			f.died.connect(_on_foe_down)
			f.knocked_down.connect(_on_foe_down)
			f.revived.connect(func(v: Fighter, _by: Fighter) -> void: _first_hit.erase(v))
			f.damaged.connect(_on_foe_hurt.bind(f))
	var wall0 := Time.get_ticks_msec()
	var tick0 := _tick
	var ended := false
	while (_tick - tick0) * TICK < max_s:
		if not is_instance_valid(arena) or not is_instance_valid(p):
			break
		if bool(arena.get("_result_shown")):
			ended = true
			break
		_step()
		await get_tree().physics_frame
		_tick += 1
	if not is_instance_valid(arena) or not is_instance_valid(p):
		bad += 1
		at.log_line("MATCH %d: the arena went away" % index)
		return
	if _pressing or thumb.fire_held or thumb.area_held:
		_end_press()
	p.move_dir = Vector2.ZERO
	var game_s := (_tick - tick0) * TICK
	var wall_s := (Time.get_ticks_msec() - wall0) / 1000.0
	if not ended:
		bad += 1
		at.log_line("MATCH %d: no result after %.0f game s" % [index, game_s])
	var row := _row(index, level, ended, game_s, wall_s)
	_out.store_line(JSON.stringify(row))
	_out.flush()
	_log_match(row)
	Engine.time_scale = 1.0
	Game.team_match = {}


func _reset_numbers() -> void:
	_phase = -1
	_prep_round = -1
	_prep_ticks = 0
	_foe = null
	_pressing = false
	_armed = false
	_crouched = false
	_family = ""
	_fam.clear()
	_first_hit.clear()
	_fight_hit.clear()
	_last_hit.clear()
	_shot_hp.clear()
	_fight_hp.clear()
	_downed_at.clear()
	_hurt_since = -1
	_hurt_last = -100000
	_hurt_fight = -1
	_hurt_hp = Fighter.MAX_HP
	_ttk.clear()
	_ttd.clear()
	_rounds.clear()
	_path = PackedVector3Array()


func _fighters() -> Array[Fighter]:
	var out: Array[Fighter] = []
	for f: Fighter in arena.get("fighters"):
		if is_instance_valid(f):
			out.append(f)
	return out


func _enemy(f: Fighter) -> bool:
	return f != p and (p.team < 0 or f.team != p.team)


## [the player's side's rounds won, the other side's].
func _score() -> Array:
	if _mode == "solo":
		var s: Dictionary = arena.get("score")
		return [int(s.player), int(s.bot)]
	var ts: Array = arena.get("team_score")
	return [int(ts[p.team]), int(ts[1 - p.team])]


## Each physics tick, before the fighters move.
func _step() -> void:
	var phase := int(arena.get("phase"))
	if phase != _phase:
		_on_phase(_phase, phase)
		_phase = phase
	if phase == 0:
		_prep()
	if phase != 1 or not p.alive or p.knocked:
		if _pressing or thumb.fire_held or thumb.area_held:
			_end_press()
		_foe = null
		return
	_pilot()


func _on_phase(was: int, now: int) -> void:
	if now == 1:
		_round_t0 = _tick
		_round_score = _score()
		_first_hit.clear()
		_fight_hit.clear()
		_last_hit.clear()
		_downed_at.clear()
		_hurt_since = -1
		_foe = null
		_crouched = false
		_quiet = 0.0
	elif was == 1:
		var s := _score()
		var won := 1 if int(s[0]) > int(_round_score[0]) else (-1 if int(s[1]) > int(_round_score[1]) else 0)
		var foes := []
		for f: Fighter in _fighters():
			if _enemy(f):
				foes.append(f.gun().id)
		_rounds.append({"round": int(arena.get("round_index")), "s": snappedf((_tick - _round_t0) * TICK, 0.1), "won": won,
			"gun": p.gun().id, "foes": foes, "alive": p.alive and not p.knocked})


## The prep: the pick made at once (LW_MATCH_GUN or a random gun on the player's turn), half a
## second to the fight.
func _prep() -> void:
	var r := int(arena.get("round_index"))
	if _prep_round == r:
		return
	_prep_ticks += 1
	if _prep_ticks < 6:
		return
	_prep_round = r
	_prep_ticks = 0
	var hud: HUD = arena.get("hud")
	var any := String(Weapons.PICKABLE[rng.randi() % Weapons.PICKABLE.size()])
	if _mode == "solo":
		if (r - 1) % 2 == 0:
			if _gun != "" or bool(arena.call("_i_pick")):
				hud.close_weapon_pick()
				arena.set("_bot_pick_t", -1.0)
				arena.call("_apply_pick", _gun if _gun != "" else String(arena.call("legal_pick", any)))
			else:
				arena.set("_bot_pick_t", 0.05)               # the bot's turn: it picks now
	else:
		hud.close_weapon_pick()
		arena.call("_on_weapon_picked", _gun if _gun != "" else any)
	if float(arena.get("prep_left")) > 0.6:
		arena.set("prep_left", 0.6)


# ---------------------------------------------------------------- the pilot

func _pilot() -> void:
	var foe := _visible_foe()
	if foe == null:
		_unseen += TICK
		if _foe != null and _unseen < LOST_S:
			if _pressing:
				_press_step()               # (a moment out of sight behind a post: the thumb goes on)
			return
		if _pressing or thumb.area_held:
			_end_press()
		if _foe != null:
			_log("loses sight")
		_foe = null
		_quiet += TICK
		_roam()
		return
	_unseen = 0.0
	_quiet = 0.0
	if foe != _foe:
		if _pressing or thumb.area_held:
			_end_press()
		_react = rng.randf_range(0.25, 0.4) if _foe == null else rng.randf_range(0.12, 0.2)
		_foe = foe
		_log("sees %s %.1f m%s, hp %.0f" % [foe.name, p.global_position.distance_to(foe.global_position), " (knocked)" if foe.knocked else "", p.hp])
		_aim_t = 0.0
		_armed = false
		thumb.reset()
		if p.healing:
			p.cancel_heal()
	_fight_moves()
	if _react > 0.0:
		_react -= TICK
		return
	if _pressing:
		_press_step()
		return
	if _gap > 0.0:
		_gap -= TICK
		return
	if _armed:
		_armed = false
		_start_press(foe)
		return
	var off := thumb.turn_to(foe.chest_position(), 0.03, 6)
	_aim_t += TICK
	if off <= AIM_OK_DEG or _aim_t >= AIM_MAX_S:
		thumb.stop()                         # the look finger up, the thumb on to FIRE
		_armed = true
		_gap = rng.randf_range(0.05, 0.15)
		_aim_t = 0.0


## The nearest enemy in sight that is up (the one already fought while it stays in sight), else
## the nearest knocked one.
func _visible_foe() -> Fighter:
	var best: Fighter = null
	var best_d := SEE_M
	var down: Fighter = null
	var down_d := SEE_M
	for f: Fighter in _fighters():
		if not _enemy(f) or not f.alive:
			continue
		var d := p.global_position.distance_to(f.global_position)
		if d > SEE_M or not (p.can_see(f.chest_position()) or p.can_see(f.head_position())):
			continue
		if f == _foe and not f.knocked:
			return f
		if f.knocked:
			if d < down_d:
				down = f
				down_d = d
		elif d < best_d:
			best = f
			best_d = d
	return best if best != null else down


func _pick_family() -> String:
	var total := 0
	for k: String in WEIGHTS:
		total += int(WEIGHTS[k])
	var x := rng.randi_range(1, total)
	for k: String in WEIGHTS:
		x -= int(WEIGHTS[k])
		if x <= 0:
			return k
	return "spray"


func _start_press(foe: Fighter) -> void:
	_family = _pick_family()
	_press_heads = 0
	_press_shots = 0
	if not _crouched and rng.randf() < 0.15:
		_crouched = p.set_stance(Fighter.Stance.CROUCH)
	elif _crouched and rng.randf() < 0.5:
		_crouched = not p.set_stance(Fighter.Stance.STAND)
	_strafe = 0.0 if rng.randf() < 0.35 else (1.0 if rng.randf() < 0.5 else -1.0)
	_strafe_t = rng.randf_range(0.35, 1.2)
	thumb.start(thumb.make(_family), foe)
	_pressing = true
	_log("press %s%s%s, %.1f deg off" % [_family, " crouched" if _crouched else "", "" if _strafe == 0.0 else " strafing",
		thumb.chest_seen().length()])
	_press_step()


func _press_step() -> void:
	if not thumb.step():
		_end_press()


func _end_press() -> void:
	thumb.stop()
	if _pressing:
		_pressing = false
		var r := _fam_row(_family)
		r.presses += 1
		r.head1 += 1 if _press_heads > 0 else 0
		_gap = rng.randf_range(0.05, 0.25)
		_log("press over: %d shots, %d on the head" % [_press_shots, _press_heads])
	_armed = false


func _fight_moves() -> void:
	if _strafe != 0.0:
		_strafe_t -= TICK
		if _strafe_t <= 0.0:
			_strafe_t = rng.randf_range(0.35, 1.2)
			if rng.randf() < 0.7:
				_strafe = -_strafe
	p.move_dir = Vector2(_strafe, 0.0)


## Out of sight: heal, revive a knocked teammate, or walk (into the safe zone, else toward the
## nearest enemy).
func _roam() -> void:
	if _crouched:
		_crouched = not p.set_stance(Fighter.Stance.STAND)
	if p.healing or p.reviving != null:
		p.move_dir = Vector2.ZERO
		return
	if _quiet > 1.5 and (_tick - _hurt_last) * TICK > HEAL_QUIET_S and p.hp < HEAL_BELOW and p.medkits > 0:
		p.use_medkit()
		p.move_dir = Vector2.ZERO
		_log("heals at %.0f hp" % p.hp)
		return
	if _mode != "solo" and _quiet > 1.0:
		var mate := _knocked_mate()
		if mate != null:
			if arena.call("revive_candidate", p) == mate and bool(arena.call("start_revive", p, mate)):
				p.move_dir = Vector2.ZERO
				return
			_walk_to(mate.global_position)
			return
	var goal: Vector3 = arena.get("zone_center")
	if bool(arena.call("in_zone", p.global_position)):
		var best_d := INF
		for f: Fighter in _fighters():
			if _enemy(f) and f.alive:
				var d := p.global_position.distance_to(f.global_position)
				if d < best_d:
					best_d = d
					goal = f.global_position
	_walk_to(goal)


func _knocked_mate() -> Fighter:
	var best: Fighter = null
	var best_d := REVIVE_GO_M
	for f: Fighter in _fighters():
		if f != p and not _enemy(f) and f.alive and f.knocked and (f.revived_by == null or f.revived_by == p):
			var d := p.global_position.distance_to(f.global_position)
			if d < best_d:
				best = f
				best_d = d
	return best


## Along the navigation mesh, the view turning toward the way ahead.
func _walk_to(goal: Vector3) -> void:
	_path_t -= TICK
	var nav_map: RID = arena.get("nav_map")
	if _path_t <= 0.0 and nav_map.is_valid():
		_path_t = 0.5
		_path = NavigationServer3D.map_get_path(nav_map, p.global_position, goal, true)
		_path_i = 0
	while _path_i < _path.size():
		var to := _path[_path_i] - p.global_position
		to.y = 0.0
		if to.length() < 0.8:
			_path_i += 1
			continue
		p.aim_yaw = lerp_angle(p.aim_yaw, atan2(-to.x, -to.z), 0.15)
		p.aim_pitch = lerpf(p.aim_pitch, 0.0, 0.1)
		p.forget_aim_hold()
		p.move_dir = Vector2(0.0, 1.0)
		return
	p.move_dir = Vector2.ZERO


# ---------------------------------------------------------------- the numbers

func _fam_row(fam: String) -> Dictionary:
	var key := fam if fam != "" else "none"
	if not _fam.has(key):
		_fam[key] = {"presses": 0, "shots": 0, "hits": 0, "heads": 0, "head1": 0, "down_shots": 0}
	return _fam[key]


func _on_hit(target: Fighter, amount: float, headshot: bool, _pos: Vector3, _killed: bool) -> void:
	if not _enemy(target):
		return
	if target.knocked and int(_downed_at.get(target, -1)) != _tick:
		_shot_down = true                # an enemy already knocked: finishing it, apart
		return
	if headshot:
		_shot_head += amount
	else:
		_shot_body += amount
	if not _first_hit.has(target):
		_first_hit[target] = _tick
	if (_tick - int(_last_hit.get(target, -100000))) * TICK > FIGHT_GAP_S:
		_fight_hit[target] = _tick
		var before: Array = _shot_hp.get(target, [-1, Fighter.MAX_HP])
		_fight_hp[target] = float(before[1]) if int(before[0]) == _tick else target.hp + amount
	_last_hit[target] = _tick


## An enemy's damage, as it lands (its HP already lowered; hit_landed reports the whole shot after
## all its pellets): its HP before the player's first hit of this tick, for the fight's start.
func _on_foe_hurt(amount: float, _from: Vector3, _head: bool, attacker: Fighter, f: Fighter) -> void:
	if attacker == p and not f.knocked and int((_shot_hp.get(f, [-1, 0.0]) as Array)[0]) != _tick:
		_shot_hp[f] = [_tick, f.hp + amount]


func _on_fired(_w: WeaponState) -> void:
	var r := _fam_row(_family)
	_press_shots += 1
	if _shot_head > 0.0 or _shot_body > 0.0 or not _shot_down:
		r.shots += 1
		r.hits += 1 if _shot_head > 0.0 or _shot_body > 0.0 else 0
		if _shot_head > 0.0:
			r.heads += 1
			_press_heads += 1
	else:
		r.down_shots += 1
	_shot_head = 0.0
	_shot_body = 0.0
	_shot_down = false


func _on_foe_down(victim: Fighter, killer: Fighter, headshot: bool) -> void:
	_downed_at[victim] = _tick
	if killer == p and _first_hit.has(victim):
		# (the shot that downs it reports its hit after this: a fight it starts lasts no time)
		var new_fight := (_tick - int(_last_hit.get(victim, -100000))) * TICK > FIGHT_GAP_S
		var fight := _tick if new_fight else int(_fight_hit.get(victim, _tick))
		var shot: Array = _shot_hp.get(victim, [-1, -1.0])
		var hp0 := (float(shot[1]) if int(shot[0]) == _tick else -1.0) if new_fight else float(_fight_hp.get(victim, -1.0))
		_ttk.append({"s": snappedf((_tick - int(_first_hit[victim])) * TICK, 0.001),
			"fight": snappedf((_tick - fight) * TICK, 0.001), "hp0": roundf(hp0), "gun": p.weapon().id,
			"head": headshot, "d": snappedf(p.global_position.distance_to(victim.global_position), 0.1),
			"knock": victim.knocked})
	_first_hit.erase(victim)
	_fight_hit.erase(victim)
	_fight_hp.erase(victim)


func _on_hurt(amount: float, _from: Vector3, head: bool, attacker: Fighter) -> void:
	# (DUO, SQUAD: the hits that finish a knocked player are not counted: its going down was, at the knock)
	if amount > 0.0 and attacker != null and attacker != p and not p.knocked:
		if (_tick - _hurt_last) * TICK > FIGHT_GAP_S:
			_hurt_fight = _tick
			_hurt_hp = p.hp + amount
		_hurt_last = _tick
		_log("hit by %s for %.0f%s, hp %.0f" % [attacker.name, amount, " (head)" if head else "", p.hp])
		if _hurt_since < 0:
			_hurt_since = _tick


func _on_player_down(_victim: Fighter, killer: Fighter, headshot: bool) -> void:
	if _hurt_since >= 0 and killer != null and killer != p:
		var new_fight := (_tick - _hurt_last) * TICK > FIGHT_GAP_S or _hurt_fight < 0
		var fight := _tick if new_fight else _hurt_fight
		_ttd.append({"s": snappedf((_tick - _hurt_since) * TICK, 0.001), "fight": snappedf((_tick - fight) * TICK, 0.001),
			"hp0": -1.0 if new_fight else roundf(_hurt_hp), "gun": killer.weapon().id, "head": headshot})
	_hurt_since = -1


func _row(index: int, level: int, ended: bool, game_s: float, wall_s: float) -> Dictionary:
	var side := {"shots": 0, "hits": 0, "heads": 0, "damage": 0.0}
	var allies := side.duplicate()
	var enemies := side.duplicate()
	for f: Fighter in _fighters():
		if f == p:
			continue
		var into: Dictionary = enemies if _enemy(f) else allies
		into.shots += int(f.stats.shots)
		into.hits += int(f.stats.hits)
		into.heads += int(f.stats.headshots)
		into.damage += float(f.stats.damage)
	var st: Dictionary = p.stats
	var all := {"presses": 0, "shots": 0, "hits": 0, "heads": 0, "head1": 0, "down_shots": 0}
	for fam: String in _fam:
		for k: String in all:
			all[k] = int(all[k]) + int((_fam[fam] as Dictionary)[k])
	var score := _score()
	return {"mode": _mode, "level": level, "gun": _gun, "match": index, "ended": ended,
		"won": int(score[0]) > int(score[1]), "score": score, "rounds": _rounds.duplicate(true),
		"game_s": snappedf(game_s, 0.1), "wall_s": snappedf(wall_s, 0.1), "speed": snappedf(game_s / maxf(wall_s, 0.001), 0.01),
		"player": {"shots": int(st.shots), "hits": int(st.hits), "heads": int(st.headshots), "damage": roundi(float(st.damage)),
			"kills": int(st.kills), "knocks": int(st.get("knocks", 0)), "revives": int(st.get("revives", 0)),
			"taken": roundi(float(st.taken)), "healed": roundi(float(st.get("healed", 0.0)))},
		"all": all, "fam": _fam.duplicate(true), "ttk": _ttk.duplicate(true), "ttd": _ttd.duplicate(true),
		"allies": allies, "enemies": enemies}


func _log_match(row: Dictionary) -> void:
	var all: Dictionary = row.all
	var en: Dictionary = row.enemies
	var ttk := []
	for k: Dictionary in row.ttk:
		ttk.append("%.2f%s" % [float(k.s), "h" if bool(k.head) else ""])
	var ttd := []
	for k: Dictionary in row.ttd:
		ttd.append("%.2f%s" % [float(k.s), "h" if bool(k.head) else ""])
	var guns := []
	for r: Dictionary in row.rounds:
		guns.append("%s%s" % [String(r.gun), "+" if int(r.won) > 0 else ("-" if int(r.won) < 0 else "=")])
	at.log_line("MATCH %s level %d #%d: %s %s in %.0f s (x%.2f); rounds %s; player %d shots %d hits %d head (%.1f %% of hits), sloppy %d/%d with a head hit; ttk %s; killed in %s; enemies %d shots %d hits %d head (%.1f %%)"
		% [row.mode, int(row.level), int(row.match), "WON" if bool(row.won) else "LOST", str(row.score), float(row.game_s), float(row.speed),
		" ".join(guns), int(all.shots), int(all.hits), int(all.heads), 100.0 * int(all.heads) / maxf(int(all.hits), 1.0),
		int((_fam.get("sloppy", {"head1": 0}) as Dictionary).head1), int((_fam.get("sloppy", {"presses": 0}) as Dictionary).presses),
		",".join(ttk), ",".join(ttd), int(en.shots), int(en.hits), int(en.heads), 100.0 * int(en.heads) / maxf(int(en.hits), 1.0)])
