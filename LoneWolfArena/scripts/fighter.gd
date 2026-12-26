class_name Fighter
extends CharacterBody3D
## Shared combat logic for the player and bots: health/armour, the round's gun + fists,
## items, hitboxes, stances (stand / crouch / prone), movement and animation hookup.
## Subclasses implement _think().

signal died(victim: Fighter, killer: Fighter, headshot: bool)
signal damaged(amount: float, from_pos: Vector3, headshot: bool, attacker: Fighter)
signal hit_landed(target: Fighter, amount: float, headshot: bool, pos: Vector3, killed: bool)
signal fired(w: WeaponState)
signal weapon_switched
signal stance_changed(stance: int)
## A jump from a crouch or prone found no room to stand up (set_stance refused it; the stance
## buttons' own refusals come back from them): the HUD says so.
signal stance_refused(stance: int)
## DUO / SQUAD (TeamArena, PLAN_TEAMS): a fighter whose HP runs out while a teammate still stands is
## knocked down (on the floor, crawling at KNOCK_SPEED, no gun or items) with KNOCK_HP that runs out
## over BLEED_S, until a teammate revives it (REVIVE_S next to it, within REVIVE_RANGE: back up with
## REVIVE_HP) or it is finished. TeamReferee decides; team -1 (the 1 vs 1) never knocks.
@warning_ignore("unused_signal")
signal knocked_down(victim: Fighter, killer: Fighter, headshot: bool)
@warning_ignore("unused_signal")
signal revived(victim: Fighter, by: Fighter)
## Team modes: a KNOCKED fighter's knock HP ran out (finished off by a hit or the zone, or bled out:
## killer null, last_hit_cause "bleed"). It stays down until the referee's word (TeamArena).
signal knock_finished(victim: Fighter, killer: Fighter, headshot: bool)

enum Stance { STAND, CROUCH, PRONE }

const LAYER_WORLD := 1
const LAYER_BODY := 2
const LAYER_HITBOX := 4
const LAYER_SHIELD := 8
## The other phone's fighters (RemoteFighter): put where their states say, never moved by physics
## here. Not in any fighter's collision_mask: the engine would shove a body it overlaps out in one
## tick (a jerk); the fighters run here keep clear of them themselves (_keep_apart).
const LAYER_PUPPET := 32
const MASK_SHOT := LAYER_WORLD | LAYER_HITBOX | LAYER_SHIELD
const MASK_SIGHT := LAYER_WORLD | LAYER_SHIELD
## What a body may never be inside besides the other fighters: the map and the walls.
const MASK_ROOM := LAYER_WORLD | LAYER_SHIELD

const MAX_HP := 200.0
const GRAVITY := 22.0
const JUMP_V := 7.6              # apex ~1.3 m: a 1.2 m crate can be jumped onto
## Base speeds (m/s) with a rifle of `move` 1.0 in hand (the M4A1's is a little above); Weapons.move_mult
## scales them per weapon in hand (fists 1.2 x, each gun its own, none faster than 1.16 x).
const RUN_SPEED := 4.05
const SPRINT_SPEED := 5.65
const WALK_SPEED := 1.85
const WALK_DEFLECT := 0.22   # a lighter push of the stick walks, from here on he runs
const CROUCH_SPEED := 2.35
const PRONE_SPEED := 1.17
const ADS_MULT := 0.4
const HEAL_MULT := 0.6
const HEAL_WINDUP := 1.0
const HEAL_RATE := 25.0          # HP/s after the wind-up
const HEAL_AMOUNT := 75.0
const HEAL_TIME := HEAL_WINDUP + HEAL_AMOUNT / HEAL_RATE
const FALL_SAFE := 4.0
const FALL_DMG_PER_M := 12.0
const EYE_HEIGHT := 1.6
const CROUCH_EYE := 1.12
## A crouching man's hips are this much lower than in his clip, his hit zones with them (m, since
## Weapons.NUMBERS_V 4). The match server and the Unity game have it (tools/match/low_crouch.gd); this
## game's own model keeps the clip. The eye stays: the view over a crate is as it was.
const CROUCH_LOW := 0.15
const PRONE_EYE := 0.40
## 1/s: how fast the eye comes to its stance's height, for the camera and for the line the shots leave along alike
## (90 % of the way in 0.1 s).
const EYE_RATE := 22.0
const STAND_HEIGHT := 1.8
const CROUCH_HEIGHT := 1.25
const PRONE_HEIGHT := 0.7
const BODY_RADIUS := 0.36        # the movement capsule's radius standing and crouched ...
const PRONE_RADIUS := 0.32       # ... and prone (the pads below hold the rest of the lying body)
const STANCE_TIME := [0.0, 0.0, 0.45]
## Prone, the body lies along the floor, far past the round capsule (its hit zones reach 0.72 m
## ahead of the feet and 1.24 m behind, 0.51 m to the side): three pads of PRONE_PAD_R go with the
## capsule, at these points in the lying body's frame (x right, -z ahead, from the feet): the head
## and the arms with the gun, the hips, the legs. Their bottoms clear a flat floor by 2 cm, so on
## the flat the body moves as the capsule alone. They lie along prone_yaw (not the aim: the lying
## body turns at PRONE_TURN_RATE, only as far as it fits) and lean with the slope it lies on.
const PRONE_PAD_R := 0.28
const PRONE_PADS := [Vector3(0.25, 0.30, -0.37), Vector3(-0.02, 0.30, 0.44), Vector3(0.03, 0.30, 0.93)]
const PRONE_TURN_RATE := 3.5     # rad/s
## A stance change needs room for the new body (set_stance): it may overlap nothing by more than
## FIT_SLOP (contact noise), and where it would, the body is moved up to NUDGE_MAX to where it fits
## and stops there (the drawn body eases over: _ease_off); going prone it may lie turned off its
## facing by up to half a turn, the turns nearest its facing first (PRONE_TURNS). The match server
## does the same (server/match/src/core/bodies.js) and never moves a body faster than a sprint: a
## nudge and the tick's move from a stop stay within one tick of it. Knocked down (a forced lie-down)
## with no room within NUDGE_MAX, the body falls as far out as it must, along a clear way, the
## nearest of FORCE_REACH first (out of a tight corner), rather than lie inside the map.
const FIT_SLOP := 0.002
const NUDGE_MAX := 0.09
const PRONE_TURNS := [0.0, PI / 4.0, -PI / 4.0, PI / 2.0, -PI / 2.0, PI * 0.75, -PI * 0.75, PI]
const FORCE_REACH := [0.25, 0.5, 1.0, 1.5]
## Fighters never stay inside each other (_keep_apart, after each tick's move): a body takes back
## at once what its own move made of an overlap with another (against its side flat: nobody climbs
## a body), and what overlap is left (the other came into it: the other phone's fighter, a revive,
## a wall) eases out at half of it per tick, at most SOFT_PUSH m (a light push, no jerk; the other
## takes its half).
const SOFT_PUSH := 0.04
## The other phone's fighter is held back from where its phone has it now as taken here (a guess that
## errs long: NetSmoother.AHEAD_MARGIN_MS), and that phone holds this body back the same way: two
## players running at each other stop a little short. Each would then see the other at rest short of
## it and step in at once, both blind (neither sees the other's step for a trip): into each other. So
## a body held back by the other's body on its way (coming at it), once that body is seen at rest
## short of it, goes no further than halfway across the gap left (its phone does the same: they meet
## there), until the other is there, goes another way, or the newest state's age and
## STANDOFF_WAIT_S have gone by (put off while it still comes on): _standoff_with.
const STANDOFF_REST := 0.3       # m/s: the other moving slower than this is at rest
const STANDOFF_MIN := 0.02       # m: a gap this small is met as it is
const STANDOFF_HELD_S := 1.0     # s: a hold longer ago than this starts no standoff
const STANDOFF_WAIT_S := 0.15    # s: a standoff waits at most this past the newest state's age
const NEAR := 3.2                # m: feet farther apart than this (flat) never touch (a lying body reaches 1.26 m)
const EASE_S := 0.25             # s a nudged body's drawn offset takes to ease out (smoothstep: at most 0.54 m/s for a nudge)
const TILT_MIN := 0.0785         # rad (4.5 degrees): a slope under a prone body flatter than this: it lies level
const PRONE_FIRE_CONE := 0.6     # rad: lying, a shot goes once the body is within this of the aim
const MELEE_RANGE := 2.0
const THROW_RELEASE := 0.43      # s from the throw input to the grenade leaving the hand
const START_MEDKITS := 2         # the items every round starts with (the reference's Lone Wolf
const START_SHIELDS := 2         # kit: 2 med kits, 2 walls, a grenade; design/WEAPONS.txt)
const START_GRENADES := 1
const KNOCK_HP := 100.0
const BLEED_S := 30.0
const KNOCK_SPEED := 0.8
const REVIVE_S := 5.0
const REVIVE_HP := 50.0
const REVIVE_RANGE := 2.0

var display_name := "PLAYER"
var is_player := false
var hp: float:
	get:
		return _hp.value()
	set(v):
		_hp.set_value(v)
var alive := true
var weapons: Array[WeaponState] = []
var current := 0
var awaiting_pick := false        # a pick round before its pick: fists only (await_pick)
var stance := Stance.STAND
var crouching: bool:
	get:
		return stance == Stance.CROUCH
var prone: bool:
	get:
		return stance == Stance.PRONE
var sprinting := false
var ads := false
var medkits: int:
	get:
		return int(_medkits.value())
	set(v):
		_medkits.set_value(v)
var shields: int:
	get:
		return int(_shields.value())
	set(v):
		_shields.set_value(v)
var grenades: int:
	get:
		return int(_grenades.value())
	set(v):
		_grenades.set_value(v)
var healing := false
var heal_left := 0.0
var aim_yaw := 0.0
var aim_pitch := 0.0
## The drawn body's yaw off the aim (radians; the model turns by it): the player's body faces where
## it runs, or keeps its facing while it stands and the camera goes round (Player._update_body_turn);
## an online opponent's comes with its state (RemoteFighter); a bot's stays 0.
var body_turn := 0.0
## The next shot's pellets that leave along a line of their own (the player's drag headshot): the
## first focus_pellets of them go along focus_dir with focus_spread of the spread. perform_shot
## uses them for that one shot and clears them.
var focus_dir := Vector3.ZERO
var focus_pellets := 0
var focus_spread := 1.0
var move_dir := Vector2.ZERO
var want_jump := false
var frozen := false
var round_over := false        # the result is decided: no more shots or damage (a grenade in the air)
var endless_hp := false        # practice: hits land and show their damage, HP never drops
var stats := {"shots": 0, "hits": 0, "headshots": 0, "damage": 0.0, "kills": 0, "taken": 0.0, "healed": 0.0,
	"knocks": 0, "revives": 0}
var model: CharacterModel
var arena: Node
var hitboxes: Array[Area3D] = []
var rng := RandomNumberGenerator.new()
var bundle_id := "default"
var last_damage_time := -99.0
var last_attacked_time := -99.0   # last damage from the enemy (not the zone or a fall)
var last_shot_time := -99.0
var invulnerable := false
var stance_lock := 0.0           # s until the stance change finishes (can't fire meanwhile)
var hold_fire := false           # prep phase: may move, may not shoot or use items
var last_hit_cause := ""         # the last damage's cause when not a gun ("frag": see take_damage)
var team := -1                   # DUO / SQUAD: 0 or 1 (-1: no teams, the 1 vs 1)
var slot := -1                   # DUO / SQUAD: the roster slot (Game.team_match)
var knocked := false             # down on the floor, waiting for a revive (team modes only)
var knock_hp := 0.0              # what is left of KNOCK_HP while knocked
var knocked_by: Fighter          # who knocked it (the kill goes to them when nobody finishes it)
var reviving: Fighter            # the knocked teammate this fighter is reviving (null: none)
var revive_t := 0.0              # s of that revive done so far
## Run on this phone in an online team match (the player; on the host also the bots): its hits on a
## fighter the other phone runs (RemoteFighter) are sent there, and its shots, frags and walls go
## through arena.net_shot_by / net_grenade_by / net_wall_by (TeamArena) instead of the 1 vs 1 calls.
var net_local := false
var revived_by: Fighter          # the teammate reviving this knocked fighter now (null: nobody; it bleeds)
var last_attacker: Fighter       # the last enemy whose damage landed (bots in teams turn to it)
## The damage each other fighter dealt this one this round (attacker -> HP), for the ELIMINATED BY
## card; cleared by reset_for_round.
var round_taken := {}
## A custom room's rules (RoomRules, set by the arena; 1.0 / MAX_HP otherwise): the health a round
## starts with and heals stop at, and factors on the movement speed and the jump's take-off speed.
var hp_max := MAX_HP
var rule_speed := 1.0
var rule_jump := 1.0

# HP and item counts are kept masked in memory (see SecureNum / Guard).
var _hp := SecureNum.new(MAX_HP)
var _medkits := SecureNum.new(START_MEDKITS)
var _shields := SecureNum.new(START_SHIELDS)
var _grenades := SecureNum.new(START_GRENADES)
var _heal_t := 0.0
var _heal_used := false
var _throwing := false
var _throw_target := Vector3.INF
var _exclude: Array[RID] = []
var _collider: CollisionShape3D
var _heal_sound: AudioStreamPlayer3D
var _capsule: CapsuleShape3D
var _step_timer := 0.0
var _boxes := {}
var _was_air := false
var _peak_y := 0.0
## Prone: the yaw the lying body faces (world; the model is drawn so: body_turn follows it), and its
## lean on a slope (x and z angles in the lying body's frame; ZERO on the flat).
var prone_yaw := 0.0
var _prone_tilt := Vector3.ZERO
var _tilt_drawn := Vector2.ZERO  # the model's lean as drawn (eases to _prone_tilt, to 0 off prone)
var _floor_n := Vector3.UP       # the floor's normal under it, smoothed (the lean follows it)
var _pads: Array[CollisionShape3D] = []
## false: the engine's capsule step alone, as the match server's motion.js steps it (no pads, no
## room for a stance, no push out of the map or the other fighters: bodies.js adds those around
## it). The movement data tool records that step for the room to replay (make_match_data.gd).
var bodies_on := true
## How many times a body was taken out of the map after its move (_keep_out_of_room), all fighters.
static var room_fixes := 0
var _probe := {}                 # shapes for the room checks: stance -> capsule, -1 -> a pad
var _room_q: PhysicsShapeQueryParameters3D     # the room checks' query (_overlaps), made once
## Each fighter it touches (instance id): the flat way out of it at the first touch. A push out of it
## never goes toward that one's far side while they touch, nor does a move of its own (two bodies
## coming at each other are never pushed through; the other phone's fighter, drawn late, may come in
## deeper than its middle): _keep_apart.
var _touch_side := {}
## The other phone's fighters (instance id) whose body on its way, coming at this one, last held its
## move back: when (s, _tick_s); and the standoffs with them (_standoff_with): [where they meet (the
## other's feet), until when (s), the flat way from the other to this body].
var _held_ahead := {}
var _standoff := {}
## The group's fighters, fetched once a physics frame for all of them (_all_fighters).
static var _all_at := -1
static var _all: Array = []
## Where the drawn body is off the body (world): a stance change that moved the body for room
## (NUDGE_MAX; a knock out of a tight corner, FORCE_REACH) leaves the model where it was, and this
## eases it over in EASE_S (from _ease_from).
var _ease_off := Vector3.ZERO
var _ease_from := Vector3.ZERO
var _ease_t := 1.0


func setup_fighter(bundle: String, weapon_id := Weapons.DEFAULT_PICK) -> void:
	bundle_id = bundle
	rng.randomize()
	collision_layer = LAYER_BODY
	collision_mask = LAYER_WORLD | LAYER_BODY | LAYER_SHIELD
	floor_snap_length = 0.35
	floor_max_angle = deg_to_rad(50)
	_capsule = CapsuleShape3D.new()
	_capsule.radius = BODY_RADIUS
	_capsule.height = STAND_HEIGHT
	_collider = CollisionShape3D.new()
	_collider.shape = _capsule
	_collider.position.y = STAND_HEIGHT * 0.5
	add_child(_collider)
	# The prone pads: round (a capsule as tall as it is wide), off until the body lies down.
	_pads.clear()
	for i in PRONE_PADS.size():
		var pad_shape := CapsuleShape3D.new()
		pad_shape.radius = PRONE_PAD_R
		pad_shape.height = PRONE_PAD_R * 2.0
		var pad := CollisionShape3D.new()
		pad.name = "PronePad%d" % i
		pad.shape = pad_shape
		pad.disabled = true
		add_child(pad)
		_pads.append(pad)
	model = CharacterModel.new()
	model.name = "Model"
	add_child(model)
	model.setup(bundle)
	set_loadout(weapon_id)
	_build_hitboxes()
	_exclude = [get_rid()]
	for hb in hitboxes:
		_exclude.append(hb.get_rid())


## The kit, the same in every mode: the round's gun at Weapons.GUN (0), the fists at FISTS (1) and
## the sidearm at SIDE (2), all full, the gun in hand (Lone Wolf: both players get the same gun).
## It ends await_pick. The gun's model goes on the back while another weapon is in hand.
func set_loadout(weapon_id: String) -> void:
	if not Weapons.DEFS.has(weapon_id):
		weapon_id = Weapons.DEFAULT_PICK
	awaiting_pick = false
	weapons.clear()
	weapons.append(WeaponState.new(weapon_id))
	weapons.append(WeaponState.new("fists"))
	weapons.append(WeaponState.new(Weapons.SIDEARM))
	current = Weapons.GUN
	if model:
		model.back_model = String(weapons[0].def.model)
		model.equip_weapon(String(weapons[0].def.model))
	weapon_switched.emit()


# ---------------------------------------------------------------- hitboxes

## Hit zones that follow the skeleton: a sphere on the head and capsules along the bones
## (torso, shoulders, hips, arms with the hands, legs with the feet), so a shot that lands on any
## visible part of the body counts (spheres left gaps at the shoulders, hips, knees and limbs).
## Zones: "head", "body" (the arms too) and "limb" (legs and feet, less damage).
## Entry: zone, end A, end B ("" = a sphere at A), radius, extension past B (m).
## The head is a sphere of HEAD_RADIUS (the aim's head band too) HEAD_LIFT m above the head bone
## along the head's up, fitted to the head the mesh has: about 0.245 m from the chin to the crown
## with the hair, 0.19 m wide (tests/head_share_check.gd measures it). The earlier sphere (0.15 m,
## 0.07 m up) reached 6 cm past the head on either side and 8 cm over the hair: near misses counted
## as headshots.
const HEAD_RADIUS := 0.12
const HEAD_LIFT := 0.025
const HITBOX_DEFS := {
	"head": ["head", "head", "", HEAD_RADIUS, 0.0],
	"neck": ["body", "neck", "head", 0.075, 0.0],
	"chest": ["body", "spine2", "spine3", 0.18, 0.0],
	"belly": ["body", "spine1", "pelvis", 0.165, 0.0],
	"shoulders": ["body", "upperarm_l", "upperarm_r", 0.085, 0.0],
	"hips": ["body", "thigh_l", "thigh_r", 0.12, 0.0],
	"upperarm_l": ["body", "upperarm_l", "lowerarm_l", 0.062, 0.0],
	"upperarm_r": ["body", "upperarm_r", "lowerarm_r", 0.062, 0.0],
	"forearm_l": ["body", "lowerarm_l", "hand_l", 0.052, 0.09],
	"forearm_r": ["body", "lowerarm_r", "hand_r", 0.052, 0.09],
	"thigh_l": ["limb", "thigh_l", "calf_l", 0.088, 0.0],
	"thigh_r": ["limb", "thigh_r", "calf_r", 0.088, 0.0],
	"calf_l": ["limb", "calf_l", "foot_l", 0.066, 0.0],
	"calf_r": ["limb", "calf_r", "foot_r", 0.066, 0.0],
	"foot_l": ["limb", "foot_l", "ball_l", 0.055, 0.06],
	"foot_r": ["limb", "foot_r", "ball_r", 0.055, 0.06],
}


func _build_hitboxes() -> void:
	for key: String in HITBOX_DEFS:
		var d: Array = HITBOX_DEFS[key]
		var area := Area3D.new()
		area.name = "HB_" + key
		area.collision_layer = LAYER_HITBOX
		area.collision_mask = 0
		area.monitoring = false
		area.monitorable = true
		area.top_level = true
		var cs := CollisionShape3D.new()
		if String(d[2]) == "":
			var sph := SphereShape3D.new()
			sph.radius = d[3]
			cs.shape = sph
		else:
			# bone lengths are constant: the capsule is sized once from the current pose
			var cap := CapsuleShape3D.new()
			cap.radius = d[3]
			var length := model.bone_position(String(d[1])).distance_to(model.bone_position(String(d[2]))) + float(d[4])
			cap.height = length + 2.0 * float(d[3])
			cs.shape = cap
		area.add_child(cs)
		area.set_meta("fighter", self)
		area.set_meta("zone", d[0])
		add_child(area)
		hitboxes.append(area)
		_boxes[key] = area
	_update_hitboxes()


func _update_hitboxes() -> void:
	for key: String in _boxes:
		var d: Array = HITBOX_DEFS[key]
		var area: Area3D = _boxes[key]
		var a := model.bone_position(String(d[1]))
		if String(d[2]) == "":
			area.global_position = a + (model.head_up() * HEAD_LIFT if key == "head" else Vector3.ZERO)
			continue
		var b := model.bone_position(String(d[2]))
		var axis := b - a
		var length := axis.length()
		if length < 0.001:
			area.global_position = a
			continue
		axis /= length
		b += axis * float(d[4])
		# capsules run along local Y
		var side := axis.cross(Vector3.FORWARD if absf(axis.dot(Vector3.FORWARD)) < 0.9 else Vector3.RIGHT).normalized()
		area.global_transform = Transform3D(Basis(side, axis, side.cross(axis)), (a + b) * 0.5)


## The fighter a hit zone belongs to (null for anything else).
static func owner_of(o: Object) -> Fighter:
	return o.get_meta("fighter") as Fighter if o is Area3D and o.has_meta("fighter") else null


func head_position() -> Vector3:
	return (_boxes["head"] as Area3D).global_position


func chest_position() -> Vector3:
	return (_boxes["chest"] as Area3D).global_position


func eye_height() -> float:
	match stance:
		Stance.CROUCH:
			return CROUCH_EYE
		Stance.PRONE:
			return PRONE_EYE
	return EYE_HEIGHT


func eye_position() -> Vector3:
	return global_position + Vector3.UP * eye_height()


func aim_forward() -> Vector3:
	var b := Basis(Vector3.UP, aim_yaw) * Basis(Vector3.RIGHT, aim_pitch)
	return -b.z


## A 1 vs 1 pick round before its pick lands (Arena._start_prep): the fists in hand, and the gun
## still in slot 0 (the last pair's, or the last match's) neither held, holstered on the back nor
## drawable, so neither phone shows a gun that is not this pair's; set_loadout (the pick) ends it.
## The other phone's copy follows by the weapon index its state carries (1: the fists). The
## sidearm comes with the gun: until the pick only the fists can be in hand.
func await_pick() -> void:
	if weapons.size() > Weapons.FISTS:
		weapon().cancel_reload()
		current = Weapons.FISTS
	awaiting_pick = true
	if model:
		model.empty_hands()
	weapon_switched.emit()


func weapon() -> WeaponState:
	return weapons[current]


func gun() -> WeaponState:
	return weapons[0]


## Whether weapon `index` of the kit is in hand (RemoteFighter: or was, a moment ago).
func held_recently(index: int) -> bool:
	return index == current


## The weapons whose numbers bound this fighter's hits as the other phone reports them
## (TeamArenaNet.max_hit_by, _hit_rate_ok): its gun and the fists always, the sidearm while it
## is (or was a moment ago) in hand. A reported hit does not say which weapon made it.
func net_arms() -> Array:
	var out: Array = [gun().def, Weapons.DEFS.fists]
	if held_recently(Weapons.SIDE):
		out.append(Weapons.DEFS[Weapons.SIDEARM])
	return out


## The kit's sidearm (Weapons.SIDE); null on a fighter that has no kit yet.
func sidearm() -> WeaponState:
	return weapons[Weapons.SIDE] if weapons.size() > Weapons.SIDE else null


## The weapon SWITCH draws next (Weapons.CYCLE): gun -> sidearm -> fists -> gun, past what cannot
## be drawn now (the gun and the sidearm before the pick: then it stays on the fists).
func next_weapon() -> int:
	var at := Weapons.CYCLE.find(current)
	for k in range(1, Weapons.CYCLE.size() + 1):
		var i: int = Weapons.CYCLE[(at + k) % Weapons.CYCLE.size()]
		if can_draw(i):
			return i
	return current


## Whether weapon `index` of the kit may be taken in hand: before the pick (awaiting_pick) only
## the fists.
func can_draw(index: int) -> bool:
	return index >= 0 and index < weapons.size() and (not awaiting_pick or index == Weapons.FISTS)


# ---------------------------------------------------------------- damage

## cause: what dealt it when it was not the attacker's gun ("frag"); the kill feed names it.
## Returns the HP it really took (what the damage numbers, the stats and the results count): a hit
## after armour in whole points (hit_points), never more than the HP that was left.
func take_damage(amount: float, zone: String, attacker: Fighter, from_pos: Vector3, cause := "") -> float:
	if not alive or round_over or (invulnerable and not OS.has_feature("template")):     # invulnerable: a test switch only
		return 0.0
	if attacker != null and ally_of(attacker):
		return 0.0                       # friendly fire is off (a fighter's own frag still hurts it)
	if knocked:
		return _take_knock_damage(amount, zone, attacker, from_pos, cause)
	last_hit_cause = cause
	var dmg := clampf(hit_points(amount, zone), 0.0, INF if endless_hp else hp)
	if endless_hp:
		stats.taken += dmg
		last_damage_time = _now()
		damaged.emit(dmg, from_pos, zone == "head", attacker)
		if attacker != null and dmg > 0.0 and model:
			model.play_hit()
		return dmg
	hp -= dmg
	stats.taken += dmg
	last_damage_time = _now()
	if attacker != null:
		last_attacked_time = last_damage_time
		if attacker != self:
			last_attacker = attacker
			round_taken[attacker] = float(round_taken.get(attacker, 0.0)) + dmg
	if healing and zone != "zone":
		cancel_heal()
	damaged.emit(dmg, from_pos, zone == "head", attacker)
	if hp <= 0.001:
		hp = 0.0
		if team >= 0:
			knock(attacker, zone == "head")       # team modes: down first, the referee decides (TeamArena)
		else:
			die(attacker, zone == "head")
	elif attacker != null and dmg > 0.0 and model:
		model.play_hit()
	return dmg


## A hit on a KNOCKED fighter takes its knock HP; at 0 it is finished (knock_finished), and stays
## down until the referee's word.
func _take_knock_damage(amount: float, zone: String, attacker: Fighter, from_pos: Vector3, cause: String) -> float:
	if knock_hp <= 0.0:
		return 0.0
	last_hit_cause = cause
	var dmg := clampf(hit_points(amount, zone), 0.0, knock_hp)
	knock_hp -= dmg
	stats.taken += dmg
	last_damage_time = _now()
	damaged.emit(dmg, from_pos, zone == "head", attacker)
	if knock_hp <= 0.001:
		knock_hp = 0.0
		knock_finished.emit(self, attacker, zone == "head")
	return dmg


## Team modes: HP gone, down on the floor (prone, crawling at KNOCK_SPEED, no gun, items, jump or
## stance change) with KNOCK_HP that bleeds out over BLEED_S unless a teammate revives it.
## knocked_down tells the arena (which reports it to the referee). Also applied to the other phone's
## fighters by the referee's "ko" (TeamArena._apply_decision).
func knock(by: Fighter, headshot := false) -> void:
	if knocked or not alive:
		return
	hp = 0.0
	cancel_heal()
	ads = false
	sprinting = false
	want_jump = false
	_throwing = false
	if not weapons.is_empty():
		weapon().cancel_reload()
	if _capsule != null:
		set_stance(Stance.PRONE, true, true)     # (down where it fits best, wherever it is)
	else:
		stance = Stance.PRONE
	knocked = true
	knock_hp = KNOCK_HP
	knocked_by = by if by != self else null
	_stop_reviving()
	revived_by = null
	knocked_down.emit(self, by, headshot)


## Stops the revive this fighter was doing (knocked, out): the teammate bleeds again.
func _stop_reviving() -> void:
	if reviving != null and is_instance_valid(reviving) and reviving.revived_by == self:
		reviving.revived_by = null
	if reviving != null and model and not healing:
		model.play_heal(false)
	reviving = null
	revive_t = 0.0


## Revived: up again with `with_hp` HP (Fighter.REVIVE_HP), crouched (a stand needs head room).
func stand_up(with_hp: float, by: Fighter) -> void:
	if not knocked or not alive:
		return
	knocked = false
	knock_hp = 0.0
	knocked_by = null
	revived_by = null
	hp = clampf(with_hp, 1.0, hp_max)
	last_hit_cause = ""
	if _capsule != null and not set_stance(Stance.STAND, true):
		set_stance(Stance.CROUCH, true)
	revived.emit(self, by)


## Team modes: bullets and sight lines pass through these (teammates).
func ignore_fighters(others: Array) -> void:
	for o: Fighter in others:
		if o == null or o == self:
			continue
		for rid: RID in [o.get_rid()] + o.hitboxes.map(func(hb: Area3D) -> RID: return hb.get_rid()):
			if not rid in _exclude:
				_exclude.append(rid)


## What a hit of `amount` (before armour) takes in this zone: after the armour (armor_mult), and a
## bullet, pellet, punch or frag in whole points, so the numbers shown add up to the HP lost (the
## zone and falls keep their fractions: they hurt a little every frame).
func hit_points(amount: float, zone: String) -> float:
	var dmg := amount * armor_mult(zone)
	return dmg if zone == "zone" or zone == "fall" else roundf(dmg)


## The share of a hit's damage that gets through this fighter's armour in a zone. Lone Wolf gives
## both fighters level 2 helmet and vest every round; read from the constants (a per-fighter value
## could be frozen in memory). Tests override it for a fighter without armour.
func armor_mult(zone: String) -> float:
	return Weapons.after_armor(1.0, zone, Weapons.VEST_REDUCTION, Weapons.HELMET_REDUCTION)


## Set by the online paths that put a fighter down without a scene (a rejoin's or a restart's
## restore of who is already out): no ELIMINATED tag or burst then, and none for a player who LEFT.
var quiet_death := false


func die(killer: Fighter, headshot := false) -> void:
	if not alive:
		return
	alive = false
	healing = false
	_stop_heal_sound()
	ads = false
	sprinting = false
	velocity = Vector3(0, minf(velocity.y, 0.0), 0)
	# The body keeps resting on the floor (a disabled shape fell through it, and the death
	# camera with it); nothing collides with it any more.
	set_deferred("collision_layer", 0)
	set_deferred("collision_mask", LAYER_WORLD)
	for hb in hitboxes:
		hb.collision_layer = 0
	knocked = false
	knock_hp = 0.0
	_stop_reviving()
	revived_by = null
	if model:
		model.play_death()
	if is_inside_tree() and not quiet_death and last_hit_cause != "left":
		Effects.eliminated(self, global_position)
	died.emit(self, killer, headshot)


## Back on its feet at a spawn for the next round: full HP and items, the round's gun with a full
## magazine, collisions on again. The stats carry over (they are the match's).
func reset_for_round(pos: Vector3, yaw: float) -> void:
	alive = true
	round_over = false
	knocked = false                  # (before the stance: a knocked fighter may not change it)
	knock_hp = 0.0
	knocked_by = null
	_stop_reviving()
	revived_by = null
	last_attacker = null
	round_taken.clear()
	cancel_heal()
	_stop_heal_sound()
	healing = false
	_throwing = false
	_throw_target = Vector3.INF
	hp = hp_max
	medkits = START_MEDKITS
	shields = START_SHIELDS
	grenades = START_GRENADES
	ads = false
	sprinting = false
	move_dir = Vector2.ZERO
	want_jump = false
	velocity = Vector3.ZERO
	global_position = pos
	aim_yaw = yaw
	aim_pitch = 0.0
	body_turn = 0.0
	prone_yaw = yaw
	_prone_tilt = Vector3.ZERO
	_tilt_drawn = Vector2.ZERO
	_floor_n = Vector3.UP
	_ease_off = Vector3.ZERO
	_ease_from = Vector3.ZERO
	_ease_t = 1.0
	_held_ahead.clear()
	_standoff.clear()
	if model != null:
		model.rotation = Vector3.ZERO
		model.position = Vector3.ZERO
	set_stance(Stance.STAND, true, true)
	_pose_pads()
	collision_layer = LAYER_BODY
	collision_mask = LAYER_WORLD | LAYER_BODY | LAYER_SHIELD
	for hb in hitboxes:
		hb.collision_layer = LAYER_HITBOX
	model.revive()
	set_loadout(weapons[0].id if not weapons.is_empty() else Weapons.DEFAULT_PICK)
	last_damage_time = -99.0
	last_attacked_time = -99.0


## On the same team (team modes only; never itself).
func ally_of(other: Fighter) -> bool:
	return team >= 0 and other != null and other != self and other.team == team


func _now() -> float:
	return Time.get_ticks_msec() / 1000.0


# ---------------------------------------------------------------- shooting

func trace(from: Vector3, dir: Vector3, dist: float, mask := MASK_SHOT) -> Dictionary:
	var q := PhysicsRayQueryParameters3D.create(from, from + dir * dist, mask, _exclude)
	q.collide_with_areas = true
	q.collide_with_bodies = true
	return get_world_3d().direct_space_state.intersect_ray(q)


func can_see(point: Vector3, from := Vector3.INF) -> bool:
	var origin := eye_position() if from == Vector3.INF else from
	var dir := point - origin
	var dist := dir.length()
	if dist < 0.01:
		return true
	var res := trace(origin, dir / dist, dist - 0.05, MASK_SIGHT)
	return res.is_empty()


func horizontal_speed() -> float:
	return Vector2(velocity.x, velocity.z).length()


func current_spread() -> float:
	var w := weapon()
	var d := w.def
	var s: float = d.spread_ads if ads else d.spread_hip
	s += float(d.spread_move) * clampf(horizontal_speed() / RUN_SPEED, 0.0, 1.0)
	if not is_on_floor():
		s += float(d.spread_air)
	if crouching:
		s *= 0.75
	elif prone:
		s *= 0.6
	return s + w.bloom


func is_firing_recently() -> bool:
	return _now() - last_shot_time < 0.2


## Whether it may shoot along its aim: lying, only once the lying body (it turns toward the aim at
## PRONE_TURN_RATE while firing) is within PRONE_FIRE_CONE of it, so the gun, its muzzle and the
## tracer never point back along the body.
func prone_faces_aim() -> bool:
	return stance != Stance.PRONE or absf(wrapf(prone_yaw - aim_yaw, -PI, PI)) <= PRONE_FIRE_CONE


## Lying, how far the chest and the gun turn off the drawn lying body (body_turn off the aim) toward
## the aim: all the way within PRONE_FIRE_CONE, as far as that beyond it; none on its feet.
func prone_twist() -> float:
	return clampf(-body_turn, -PRONE_FIRE_CONE, PRONE_FIRE_CONE) if prone and alive else 0.0


## Fires the current weapon along base_dir. ray_origin is where the hit-scan starts
## (camera-aligned for the player, eyes for bots). Returns true if a shot happened.
func perform_shot(ray_origin: Vector3, base_dir: Vector3) -> bool:
	var w := weapon()
	var focus := focus_dir
	var focused := focus_pellets if focus != Vector3.ZERO else 0
	var focus_k := focus_spread
	focus_dir = Vector3.ZERO
	focus_pellets = 0
	focus_spread = 1.0
	if not w.can_fire() or healing or not alive or stance_lock > 0.0 or hold_fire or round_over or knocked or reviving != null:
		return false
	if not prone_faces_aim():
		return false
	if sprinting:
		sprinting = false
	if Weapons.is_melee(w.def):
		return _melee(w, base_dir)
	var spread := current_spread()      # before this shot's own bloom: a first shot goes true
	w.on_fire()
	stats.shots += 1
	last_shot_time = _now()
	var d := w.def
	var muzzle := model.muzzle_position()
	var tally := new_tally()
	var pellets := int(d.pellets)
	for i in pellets:
		var dir := Weapons.spread_dir(base_dir, spread, rng) if i >= focused else Weapons.spread_dir(focus, spread * focus_k, rng)
		var res := trace(ray_origin, dir, d.range * 1.6)
		var end_pos: Vector3 = ray_origin + dir * float(d.range) * 1.6
		if not res.is_empty():
			end_pos = res.position
			var to_end := end_pos - muzzle
			var md := to_end.length()
			if md > 0.3:
				# Cover between the gun and that point stops the shot; the target's own other hit
				# zones don't (the gun sits lower than the crosshair: a head on the crosshair is hit).
				var res2 := trace(muzzle, to_end / md, md - 0.12)
				if not res2.is_empty() and res2.collider != res.collider \
						and (owner_of(res2.collider) == null or owner_of(res2.collider) != owner_of(res.collider)):
					res = res2
					end_pos = res2.position
		if i == 0 or i % 3 == 0:
			Effects.tracer(self, muzzle, end_pos)
		if res.is_empty():
			continue
		var col: Object = res.collider
		var normal: Vector3 = res.get("normal", Vector3.UP)
		if col is Area3D and col.has_meta("fighter"):
			var target: Fighter = col.get_meta("fighter")
			var zone: String = col.get_meta("zone")
			var dist := ray_origin.distance_to(end_pos)
			var dmg := Weapons.damage_at(d, float(d.damage), dist) * Weapons.zone_mult(d, zone, dist) * Weapons.pen_mult(d, zone)
			land(tally, target, zone, dmg, end_pos)
			Effects.hit_spark(self, end_pos, -dir, zone == "head")
		elif col != null and col.has_method("take_bullet"):
			col.take_bullet(Weapons.damage_at(d, float(d.damage), ray_origin.distance_to(end_pos)), self)
			Effects.shield_hit(self, end_pos, normal)
		else:
			Effects.impact(self, end_pos, normal)
			if i == 0:
				Effects.impact_sound(self, end_pos, col)
	if not is_player and arena != null and arena.get("player") is Fighter:
		_near_miss(arena.get("player") as Fighter, ray_origin, base_dir, tally)
	_after_shot(w, tally)
	model.on_fire()
	Effects.muzzle_flash(self, muzzle, aim_forward(), int(d.pellets) > 1)
	var pitch := float(d.get("pitch", 1.0))
	if is_player:
		Audio.play(String(d.sound), -1.0, pitch * rng.randf_range(0.96, 1.04))
	else:
		Audio.play_at(String(d.sound), muzzle, 2.0, pitch * rng.randf_range(0.95, 1.05), 120.0)
	if arena and arena.has_method("on_gunshot"):
		arena.on_gunshot(self)
	return true


## One shot's (or punch's) damage so far: what its pellets took from the fighter they hit, the body
## part (arms and legs too) and the head part apart, where each part last landed, and whether the
## shot killed.
static func new_tally() -> Dictionary:
	return {"target": null, "body": 0.0, "head": 0.0, "body_pos": Vector3.ZERO, "head_pos": Vector3.ZERO, "killed": false}


## A pellet (bullet, punch) that met `target`: `amount` is its damage before armour; the tally gets
## what the target's HP really lost (take_damage). Returns that.
func land(tally: Dictionary, target: Fighter, zone: String, amount: float, pos: Vector3) -> float:
	var dealt := target.take_damage(amount, zone, self, global_position)
	if dealt > 0.0:
		var part := "head" if zone == "head" else "body"
		tally.target = target
		tally[part] = float(tally[part]) + dealt
		tally[part + "_pos"] = pos
		if not target.alive:
			tally.killed = true
	return dealt


## A shot's hits as [target, zone, damage before armour, point] (the screen-free path of a shot:
## the unit tests' way to land exactly these hits).
func land_hits(hits: Array) -> void:
	var tally := new_tally()
	for h: Array in hits:
		land(tally, h[0], String(h[1]), float(h[2]), h[3])
	_after_shot(weapon(), tally)


## Counts a shot and reports what it took: hit_landed once for its head part (shown orange-red,
## the headshot marker) and once for its body part, each the HP really lost, so a shotgun shell
## with one pellet on the head shows that pellet as the headshot and the rest as a body hit; the
## kill goes with the last report.
func _after_shot(w: WeaponState, tally: Dictionary) -> void:
	var target: Fighter = tally.target
	if target != null:
		var body := float(tally.body)
		var head := float(tally.head)
		var killed := bool(tally.killed)
		stats.hits += 1
		stats.damage += body + head
		if head > 0.0:
			stats.headshots += 1
		if killed and team < 0:
			stats.kills += 1             # (team modes: TeamArena counts the referee's eliminations)
		if head > 0.0:
			hit_landed.emit(target, head, true, tally.head_pos, killed and body <= 0.0)
		if body > 0.0:
			hit_landed.emit(target, body, false, tally.body_pos, killed)
	fired.emit(w)


## A shot of another fighter that passed within 1.5 m of the player's head without hitting it:
## the near-miss whiz there (round 8).
func _near_miss(me: Fighter, from: Vector3, dir: Vector3, tally: Dictionary) -> void:
	if not me.alive or not me.is_inside_tree() or tally.get("target") == me:
		return
	var at: Variant = whiz_point(me.head_position(), from, dir)
	if at != null:
		Audio.play_at("bullet_whiz", at as Vector3, -6.0, rng.randf_range(0.92, 1.1), 30.0)


## Where a shot from `from` along `dir` (unit) passes a head close enough to be heard (0.25 to 1.5 m
## beside it, at least 2 m down the barrel), or null.
static func whiz_point(head: Vector3, from: Vector3, dir: Vector3) -> Variant:
	var along := (head - from).dot(dir)
	if along < 2.0:
		return null
	var closest := from + dir * along
	var d := closest.distance_to(head)
	if d <= 1.5 and d > 0.25:
		return closest
	return null


func _melee(w: WeaponState, base_dir: Vector3) -> bool:
	w.on_fire()
	last_shot_time = _now()
	stats.shots += 1
	var origin := eye_position()
	var res := trace(origin, base_dir, MELEE_RANGE)
	var tally := new_tally()
	if not res.is_empty() and res.collider is Area3D and (res.collider as Area3D).has_meta("fighter"):
		var hit_target: Fighter = (res.collider as Area3D).get_meta("fighter")
		var zone: String = (res.collider as Area3D).get_meta("zone")
		var pos: Vector3 = res.position
		land(tally, hit_target, zone, float(w.def.damage) * Weapons.zone_mult(w.def, zone) * Weapons.pen_mult(w.def, zone), pos)
		Effects.hit_spark(self, pos, -base_dir, zone == "head")
	model.on_punch()
	Audio.play_at("punch_swish", global_position, -8.0, rng.randf_range(0.95, 1.08))
	if not res.is_empty() and res.collider is Area3D and (res.collider as Area3D).has_meta("fighter"):
		Audio.play_at("punch_hit", global_position, -4.0, rng.randf_range(0.95, 1.05))
	_after_shot(w, tally)
	return true


func start_reload() -> bool:
	if healing or not alive or knocked:
		return false
	var w := weapon()
	if w.start_reload():
		Audio.play_at("reload_mag" if int(w.def.pellets) == 1 else "reload_shell", global_position, -4.0 if is_player else -8.0)
		if model:
			model.play_reload(w.reload_takes())
		return true
	return false


func _on_reload_done() -> void:
	if int(weapon().def.pellets) > 1:
		Audio.play_at("pump", global_position, -5.0)


func switch_weapon(index: int) -> void:
	if index == current or not can_draw(index) or not alive or knocked:
		return
	weapon().cancel_reload()
	current = index
	var w := weapon()
	w.cooldown = maxf(w.cooldown, float(w.def.equip))
	if model:
		model.play_swap(String(w.def.model), float(w.def.equip))
	Audio.play_at("weapon_draw", global_position, -6.0 if is_player else -10.0)
	weapon_switched.emit()


# ---------------------------------------------------------------- items

func start_heal() -> bool:
	if healing or medkits <= 0 or hp >= hp_max or not alive or knocked or reviving != null:
		return false
	healing = true
	sprinting = false
	_heal_t = 0.0
	_heal_used = false
	heal_left = HEAL_TIME
	ads = false
	weapon().cancel_reload()
	model.play_heal(true)
	_heal_sound = Audio.play_at("heal", global_position, -6.0)
	return true


func cancel_heal() -> void:
	if healing:
		healing = false
		model.play_heal(false)
		_stop_heal_sound()


## The heal sound loops, so it never finishes on its own.
func _stop_heal_sound() -> void:
	if is_instance_valid(_heal_sound):
		_heal_sound.queue_free()
	_heal_sound = null


func _update_heal(delta: float) -> void:
	if not healing:
		return
	_heal_t += delta
	heal_left = maxf(HEAL_TIME - _heal_t, 0.0)
	if _heal_t >= HEAL_WINDUP:
		if not _heal_used:
			_heal_used = true
			medkits -= 1
		var add := minf(HEAL_RATE * delta, hp_max - hp)
		if add > 0.0:
			hp += add
			stats.healed += add
	if _heal_t >= HEAL_TIME or hp >= hp_max - 0.001:
		healing = false
		model.play_heal(false)
		_stop_heal_sound()
		Audio.play_at("heal_done", global_position, -4.0)


func heal_progress() -> float:
	return clampf(_heal_t / HEAL_TIME, 0.0, 1.0) if healing else 0.0


## Where a wall put down toward `toward` (flattened; default ahead) stands: [position, facing],
## `dist` m ahead or nearer when something is in the way; empty without a direction, or with a
## fighter so close in front that the wall would stand in their body. Never on the thrower's own
## lying body (the aim may point back over its legs: the lying body turns slower than the aim):
## past its pads as far as what is in the way lets it, else empty.
func shield_spot(toward := Vector3.ZERO, dist := 2.0) -> Array:
	var fwd := -global_basis.z if toward == Vector3.ZERO else toward
	fwd.y = 0.0
	if fwd.length() < 0.1:
		return []
	fwd = fwd.normalized()
	var right := Vector3(-fwd.z, 0.0, fwd.x)
	# the thrower's own pads (its capsule is at its feet, nearer than any spot)
	var least := 0.9
	var own := parts()
	for k in range(1, own.size()):
		var at := _wall_along(own[k], fwd, right)
		if not at.is_empty():
			least = maxf(least, at[0] + at[1])
	dist = maxf(dist, least)
	var res := trace(global_position + Vector3.UP * 1.0, fwd, dist + 0.6, LAYER_WORLD | LAYER_SHIELD)
	if not res.is_empty():
		var hit: Vector3 = res.position - global_position
		hit.y = 0.0
		dist = clampf(hit.length() - 0.7, 0.9, dist)
	if dist < least:
		return []
	# Never inside a fighter (any team): nearer, in front of one in the way.
	for f: Fighter in _other_bodies():
		for part: Array in f.parts():
			var a: Vector3 = part[0]
			var b: Vector3 = part[1]
			var r := float(part[2])
			if minf(a.y, b.y) - r > global_position.y + ShieldWall.SIZE.y or maxf(a.y, b.y) + r < global_position.y:
				continue
			var at := _wall_along(part, fwd, right)
			if at.is_empty():
				continue
			var along: float = at[0]
			var reach: float = at[1]
			if along - reach > dist or along + reach < least:
				continue
			if along - reach < least:
				return []
			dist = along - reach
	return [global_position + fwd * dist, fwd]


## A body part ([a, b, radius]) against a wall put down from here along fwd: [how far along fwd it
## is (the wall's face at its side bends toward the one who puts it down: ShieldWall.BEND), how
## near the wall's middle may come to it]; empty when it is off to the side of the wall
## (ShieldWall.part_along).
func _wall_along(part: Array, fwd: Vector3, right: Vector3) -> Array:
	return ShieldWall.part_along(part, global_position, fwd, right)


func deploy_shield(toward := Vector3.ZERO, dist := 2.0) -> bool:
	if shields <= 0 or not alive or hold_fire or knocked or reviving != null:
		return false
	var spot := shield_spot(toward, dist)
	if spot.is_empty():
		return false
	var pos: Vector3 = spot[0]
	var fwd: Vector3 = spot[1]
	var wall := ShieldWall.new()
	get_tree().current_scene.add_child(wall)
	wall.global_position = pos
	wall.look_at(pos + fwd, Vector3.UP)
	shields -= 1
	if net_local and arena and arena.has_method("net_wall_by"):
		arena.net_wall_by(self, pos, fwd)
	elif is_player and arena and arena.has_method("net_wall"):
		arena.net_wall(pos, fwd)
	return true


## Throws along the aim; with a target point (bots) the arc is solved to land there.
func throw_grenade(target := Vector3.INF) -> bool:
	if grenades <= 0 or not alive or healing or hold_fire or _throwing or knocked or reviving != null:
		return false
	grenades -= 1
	sprinting = false
	_throwing = true
	_throw_target = target
	model.play_throw()
	# The grenade leaves the hand at the release frame of the throw clip, aimed where the
	# thrower aims at that moment; a thrower killed during the wind-up drops nothing.
	get_tree().create_timer(THROW_RELEASE, false).timeout.connect(_release_grenade)
	return true


## Where a grenade thrown along the aim now would leave the hand, and how fast: [position, velocity].
func grenade_launch() -> Array:
	var dir := aim_forward()
	return [eye_position() + dir * 0.6 + global_basis.x * 0.25,
		dir * 17.0 + Vector3.UP * 4.0 + Vector3(velocity.x, 0, velocity.z) * 0.5]


func _release_grenade() -> void:
	_throwing = false
	if not alive or knocked or not is_inside_tree():
		return
	var g := Grenade.new()
	g.thrower = self
	get_tree().current_scene.add_child(g)
	var launch := grenade_launch()
	g.global_position = launch[0]
	g.linear_velocity = launch[1]
	if _throw_target != Vector3.INF:
		var to := _throw_target - g.global_position
		var flat := Vector2(to.x, to.z).length()
		var t := clampf(flat / 13.0, 0.5, 1.6)
		var grav := float(ProjectSettings.get_setting("physics/3d/default_gravity", 9.8)) * g.gravity_scale
		g.linear_velocity = (to / t + Vector3.UP * 0.5 * grav * t).limit_length(22.0)
	Audio.play_at("grenade_throw", global_position, -4.0)
	if net_local and arena and arena.has_method("net_grenade_by"):
		arena.net_grenade_by(self, g.global_position, g.linear_velocity)
	elif is_player and arena and arena.has_method("net_grenade"):
		arena.net_grenade(g.global_position, g.linear_velocity)


# ---------------------------------------------------------------- stances

## Takes stance `s` (instant: without the STANCE_TIME lock) if the body has room for it: a taller
## stance needs head room (a ray up from the capsule's top - 0.1 m to 0.15 m past the new height),
## and the new body room (stance_plan): moved up to NUDGE_MAX to where it fits, and lying down turned
## off its facing if it must; without room it stays as it was (false). `force` (knocked down, a new
## round, the other phone's fighter): taken anyway, where it fits (knocked down: as near as it can,
## out to FORCE_REACH), else where it is.
func set_stance(s: Stance, instant := false, force := false) -> bool:
	if s == stance:
		return true
	if not alive or knocked:
		return false
	var h := _stance_height(s)
	if not force and h > _capsule.height and not trace(global_position + Vector3.UP * (_capsule.height - 0.1), Vector3.UP, h - _capsule.height + 0.15, LAYER_WORLD).is_empty():
		return false
	var plan := stance_plan(s) if bodies_on else {"pos": global_position, "yaw": _lie_facing(), "tilt": Vector3.ZERO}
	if plan.is_empty() and force and s == Stance.PRONE:
		for reach: float in FORCE_REACH:
			plan = stance_plan(s, reach)
			if not plan.is_empty():
				break
	if plan.is_empty():
		if not force:
			return false
		plan = {"pos": global_position, "yaw": _lie_facing(), "tilt": Vector3.ZERO}
	var to: Vector3 = plan.pos
	if to != global_position:
		_ease_from = _ease_off + global_position - to      # (the drawn body eases over: no pop)
		_ease_off = _ease_from
		_ease_t = 0.0
		_nudged(to - global_position)
		global_position = to
		velocity.x = 0.0
		velocity.z = 0.0
	stance = s
	sprinting = sprinting and s == Stance.STAND
	prone_yaw = float(plan.yaw)
	_prone_tilt = plan.tilt if s == Stance.PRONE else Vector3.ZERO
	_capsule.radius = _stance_radius(s)
	_capsule.height = _stance_height(s)
	_collider.position.y = _capsule.height * 0.5
	_pose_pads()
	stance_lock = 0.0 if instant else float(STANCE_TIME[s])
	stance_changed.emit(s)
	return true


## Where and how the body can take stance `s` now: {pos: its feet (at most `most` from where they
## are, nothing of the map in between), yaw: the way it lies (prone), tilt: its lean (prone)}, or
## empty when there is no room for it anywhere so near. The other phone's fighter (_placed_by_net)
## is drawn where its states say: it takes any stance where it is.
func stance_plan(s: Stance, most := NUDGE_MAX) -> Dictionary:
	var face := _lie_facing()
	var pos := global_position
	if _capsule == null or not is_inside_tree() or _placed_by_net():
		return {"pos": pos, "yaw": face, "tilt": _tilt_for(face, _floor_n) if s == Stance.PRONE else Vector3.ZERO}
	var turns: Array = PRONE_TURNS if s == Stance.PRONE else [0.0]
	for turn: float in turns:
		var yaw := wrapf(face + turn, -PI, PI)
		var tilts: Array = [Vector3.ZERO]
		if s == Stance.PRONE:
			var lean := _tilt_for(yaw, _floor_n)
			if lean != Vector3.ZERO:
				tilts = [lean, Vector3.ZERO]
		for tilt: Vector3 in tilts:
			var at := _find_room(s, pos, yaw, tilt, most)
			if at != Vector3.INF:
				return {"pos": at, "yaw": yaw, "tilt": tilt}
	return {}


## The yaw a body lying down now lies facing: the way its body is drawn facing (prone: the way it lies).
func _lie_facing() -> float:
	return prone_yaw if stance == Stance.PRONE else wrapf(drawn_yaw(), -PI, PI)


## The feet nearest `pos` (at most `most` away, nothing of the map in between) where stance s's
## body fits (lying facing `yaw`, leaning by `tilt`), Vector3.INF if none: from `pos` it is moved
## out of what it overlaps, sideways (as the engine's recovery does, all of each overlap at once;
## from above or below there is no way out to the side).
func _find_room(s: int, pos: Vector3, yaw: float, tilt: Vector3, most := NUDGE_MAX) -> Vector3:
	var at := pos
	for i in 6:
		var push := Vector3.ZERO
		var deepest := 0.0
		for c: Array in _overlaps(s, at, yaw, tilt):
			var out: Vector3 = c[0]
			deepest = maxf(deepest, float(c[1]))
			var depth := float(c[1]) - out.dot(push)
			if depth <= FIT_SLOP * 0.5:
				continue
			var side := Vector3(out.x, 0.0, out.z)
			var k := side.length()
			if k < 0.25:
				continue
			push += side / k * ((depth + FIT_SLOP * 0.5) / k)
		if deepest <= FIT_SLOP:
			return at if at == pos or _way_clear(pos, at, s) else Vector3.INF
		if push.length() < 0.0005:
			return Vector3.INF
		at += push
		if Vector2(at.x - pos.x, at.z - pos.z).length() > most:
			return Vector3.INF
	return Vector3.INF


## Nothing of the map or a wall between the feet at `from` and at `to`, low, in the middle and high
## on the smaller of the two bodies (a nudge never goes through a wall).
func _way_clear(from: Vector3, to: Vector3, s: int) -> bool:
	var space := get_world_3d().direct_space_state
	var top := minf(_capsule.height, _stance_height(s))
	for y: float in [minf(0.3, top * 0.5), top * 0.5, maxf(top - 0.2, top * 0.5)]:
		var q := PhysicsRayQueryParameters3D.create(from + Vector3.UP * y, to + Vector3.UP * y, MASK_ROOM, [get_rid()])
		q.hit_from_inside = true
		if not space.intersect_ray(q).is_empty():
			return false
	return true


## The deepest overlap (m) stance s's body would have at feet `pos` (lying facing `yaw`, leaning by
## `tilt`) with the map, the walls and the other fighters; pads_only: its prone pads alone.
func room_depth(s: int, pos: Vector3, yaw: float, tilt := Vector3.ZERO, pads_only := false) -> float:
	var deepest := 0.0
	for c: Array in _overlaps(s, pos, yaw, tilt, pads_only):
		deepest = maxf(deepest, float(c[1]))
	return deepest


## The overlaps of stance s's body at feet `pos` (lying facing `yaw`, leaning by `tilt`; pads_only:
## the prone pads alone) with the map and the walls (the engine's contacts) and the other fighters
## as they are now (their shapes worked out here: the engine has the others where the last physics
## step left them, a tick behind a body that moved since): [the way out of it (unit), depth] each.
func _overlaps(s: int, pos: Vector3, yaw: float, tilt: Vector3, pads_only := false, fighters := true) -> Array:
	var out: Array = []
	var mine := _parts(s, pos, yaw, tilt)
	if pads_only:
		mine = mine.slice(1)
	if mine.is_empty() or not is_inside_tree():
		return out
	var space := get_world_3d().direct_space_state
	if _room_q == null:
		_room_q = PhysicsShapeQueryParameters3D.new()
		_room_q.collision_mask = MASK_ROOM
		_room_q.exclude = [get_rid()]
		_room_q.margin = 0.0
	var q := _room_q
	for part: Array in mine:
		var a: Vector3 = part[0]
		var b: Vector3 = part[1]
		q.shape = _probe_shape(s if a != b else -1)
		q.transform = Transform3D(Basis.IDENTITY, (a + b) * 0.5)
		var pts := space.collide_shape(q, 16)
		for k in range(0, pts.size() - 1, 2):
			var on_me: Vector3 = pts[k]
			var on_it: Vector3 = pts[k + 1]
			var d := on_me.distance_to(on_it)
			if d > 0.00001:
				out.append([(on_it - on_me) / d, d])
	if fighters:
		for f: Fighter in _other_bodies():
			_contacts_with(mine, f, out)
	return out


## A shape for the room checks: stance s's capsule (-1: a prone pad).
func _probe_shape(s: int) -> Shape3D:
	if not _probe.has(s):
		var cap := CapsuleShape3D.new()
		cap.radius = PRONE_PAD_R if s < 0 else _stance_radius(s)
		cap.height = PRONE_PAD_R * 2.0 if s < 0 else _stance_height(s)
		_probe[s] = cap
	return _probe[s]


## The fighters a body keeps clear of: alive, solid, in the tree, not itself.
func _other_bodies() -> Array:
	var out: Array = []
	if not is_inside_tree():
		return out
	for n in _all_fighters(get_tree()):
		if not is_instance_valid(n):
			continue
		var f := n as Fighter
		if f != null and f != self and f.alive and f.collision_layer != 0 and f._capsule != null and f.is_inside_tree():
			out.append(f)
	return out


## The other bodies near enough to `pos` to touch a body there (_contacts_in's reach), as they are
## or anywhere on their way ahead (ahead_motion): the way can be longer than twice that reach (a second
## on the way at a sprint: 7 m), with its start still short of `pos` and its end past it already. Asked
## at its two ends alone, such a one was near nobody just as the two were about to meet.
func _near_bodies(pos: Vector3) -> Array:
	var out: Array = []
	for f: Fighter in _other_bodies():
		var at := [f.global_position]
		var motion := f.ahead_motion()
		if not motion.is_empty():
			var newest: Vector3 = motion[0]
			at.append(Geometry3D.get_closest_point_to_segment(pos, newest, newest + (motion[1] as Vector3) * float(motion[2])))
		for fp: Vector3 in at:
			if Vector2(fp.x - pos.x, fp.z - pos.z).length() <= NEAR + 0.2 and absf(fp.y - pos.y) <= 3.0:
				out.append(f)
				break
	return out


## The fighters in the tree (the group, fetched once a physics frame for everyone: the bodies ask for
## it several times a tick each).
static func _all_fighters(tree: SceneTree) -> Array:
	var frame := Engine.get_physics_frames()
	if frame != _all_at or _all.is_empty():
		_all_at = frame
		_all = tree.get_nodes_in_group("fighters")
	return _all


## Where its phone has it now: [its newest state's feet, its movement (m/s, flat), for how long (s)]
## to be carried on from (_ahead_of). The other phone's fighter (RemoteFighter) is drawn a little in
## the past; the fighters run here are where they are (empty).
func ahead_motion() -> Array:
	return []


## Where fighter f's phone has it now as this body (its feet at `me`) takes it: its newest state
## carried on (ahead_motion), as far as where it would touch this body on the way (its phone stops
## it there too: _keep_apart, so a guess is never run through), the capsules' reach apart.
func _ahead_of(motion: Array, f: Fighter, me: Vector3) -> Vector3:
	var p0: Vector3 = motion[0]
	var vel: Vector3 = motion[1]
	var t: float = motion[2]
	var d := Vector2(p0.x - me.x, p0.z - me.z)
	var v := Vector2(vel.x, vel.z)
	var reach := _stance_radius(stance) + f._stance_radius(f.stance)
	var a := v.dot(v)
	var b := 2.0 * d.dot(v)
	var c := d.dot(d) - reach * reach
	if c <= 0.0:
		t = 0.0                          # its newest state touches this body already
	elif a > 0.000001 and b < 0.0:
		var disc := b * b - 4.0 * a * c
		if disc >= 0.0:
			t = clampf((-b - sqrt(disc)) / (2.0 * a), 0.0, t)
	return p0 + vel * t


## Stance s's solid body at feet `pos` (lying facing `yaw`, leaning by `tilt`), world space: the
## capsule's axis, then the prone pads (points), each [end, end, radius].
func _parts(s: int, pos: Vector3, yaw: float, tilt: Vector3) -> Array:
	var r := _stance_radius(s)
	var out: Array = [[pos + Vector3.UP * r, pos + Vector3.UP * (_stance_height(s) - r), r]]
	if s == Stance.PRONE:
		var b := Basis(Vector3.UP, yaw) * Basis.from_euler(tilt)
		for c: Vector3 in PRONE_PADS:
			var at := pos + b * c
			out.append([at, at, PRONE_PAD_R])
	return out


## The body as it is now (_parts).
func parts() -> Array:
	return _parts(stance, global_position, prone_yaw, _prone_tilt)


## Appends the overlaps of `mine` (_parts) with fighter f's body as it is now to `out`:
## [the way out of f (unit), depth] each.
func _contacts_with(mine: Array, f: Fighter, out: Array) -> void:
	_contacts_in(mine, f.parts(), f, out)


## Appends the overlaps of `mine` with `theirs` (fighter f's parts, as it is or ahead) to `out`:
## [the way out of it (unit), depth] each.
func _contacts_in(mine: Array, theirs: Array, f: Fighter, out: Array) -> void:
	var fp: Vector3 = theirs[0][0]
	var at: Vector3 = mine[0][0]
	if Vector2(fp.x - at.x, fp.z - at.z).length() > NEAR or absf(fp.y - at.y) > 3.0:
		return
	for pb: Array in theirs:
		for pa: Array in mine:
			var cp := closest_points(pa[0], pa[1], pb[0], pb[1])
			var v: Vector3 = cp[0] - cp[1]
			var dist := v.length()
			var depth := float(pa[2]) + float(pb[2]) - dist
			if depth > 0.0:
				out.append([v / dist if dist > 0.0001 else _apart_from(f), depth])


## The deepest overlap of `mine` with fighter f now: [the way out (unit), depth], or empty.
func _deepest_with(mine: Array, f: Fighter) -> Array:
	return _deepest_in(mine, f.parts(), f)


## The deepest overlap of `mine` with `theirs` (fighter f's parts): [the way out, depth], or empty.
func _deepest_in(mine: Array, theirs: Array, f: Fighter) -> Array:
	var found: Array = []
	_contacts_in(mine, theirs, f, found)
	var best: Array = []
	for c: Array in found:
		if best.is_empty() or float(c[1]) > float(best[1]):
			best = c
	return best


## Away from f, flat (a fixed side per fighter when right on top of it).
func _apart_from(f: Fighter) -> Vector3:
	var v := global_position - f.global_position
	v.y = 0.0
	if v.length() > 0.001:
		return v.normalized()
	return Vector3.RIGHT.rotated(Vector3.UP, float(get_instance_id() % 6283) * 0.001)


## The closest points [on p1-q1, on p2-q2] of two segments (either may be a point).
static func closest_points(p1: Vector3, q1: Vector3, p2: Vector3, q2: Vector3) -> Array:
	var d1 := q1 - p1
	var d2 := q2 - p2
	var r := p1 - p2
	var a := d1.dot(d1)
	var e := d2.dot(d2)
	var f := d2.dot(r)
	var s := 0.0
	var t := 0.0
	if a <= 1e-9 and e <= 1e-9:
		return [p1, p2]
	if a <= 1e-9:
		t = clampf(f / e, 0.0, 1.0)
	else:
		var c := d1.dot(r)
		if e <= 1e-9:
			s = clampf(-c / a, 0.0, 1.0)
		else:
			var b := d1.dot(d2)
			var denom := a * e - b * b
			s = clampf((b * f - c * e) / denom, 0.0, 1.0) if denom > 1e-9 else 0.0
			t = (b * s + f) / e
			if t < 0.0:
				t = 0.0
				s = clampf(-c / a, 0.0, 1.0)
			elif t > 1.0:
				t = 1.0
				s = clampf((b - c) / a, 0.0, 1.0)
	return [p1 + d1 * s, p2 + d2 * t]


## The lean (x, 0, z in the lying body's frame) that lays a body facing `yaw` on a floor of normal
## n; none on a floor flatter than TILT_MIN.
static func _tilt_for(yaw: float, n: Vector3) -> Vector3:
	if n.y >= cos(TILT_MIN) or n.y <= 0.1:
		return Vector3.ZERO
	var l := Basis(Vector3.UP, -yaw) * n.normalized()
	return Vector3(atan2(l.z, l.y), 0.0, asin(clampf(-l.x, -1.0, 1.0)))


## The lying body's frame: facing prone_yaw, leaning with its slope (PRONE_PADS are in it).
func prone_basis() -> Basis:
	return Basis(Vector3.UP, prone_yaw) * Basis.from_euler(_prone_tilt)


## Puts the prone pads where the lying body is (they hang off the body, which turns with the aim);
## off unless prone. Called in the tick (before the move) and on a stance change, not where the
## player's body turns with the aim between ticks: the physics server moves a body only at its step,
## and pads posed for a turn it does not have yet would stand turned by that much there until then.
func _pose_pads() -> void:
	if _pads.is_empty():
		return
	var on := stance == Stance.PRONE and bodies_on
	var rel := Basis.IDENTITY
	if on:
		rel = (global_basis if is_inside_tree() else basis).orthonormalized().inverse() * prone_basis()
	for i in _pads.size():
		var pad := _pads[i]
		if pad.disabled == on:
			pad.disabled = not on
		if on:
			pad.position = rel * (PRONE_PADS[i] as Vector3)


## Prone, the lying body turns toward _prone_goal_yaw() at PRONE_TURN_RATE, as far as its pads fit
## (never into a wall or a fighter: then it stays turned as it is).
func _turn_prone(delta: float) -> void:
	var diff := wrapf(_prone_goal_yaw() - prone_yaw, -PI, PI)
	if absf(diff) < 0.001:
		return
	var now := -1.0                      # (its pads' depth as it lies: looked up only when a turn is in something)
	var step := clampf(diff, -PRONE_TURN_RATE * delta, PRONE_TURN_RATE * delta)
	for k: float in [1.0, 0.5, 0.25]:
		var yaw := wrapf(prone_yaw + step * k, -PI, PI)
		var d := room_depth(Stance.PRONE, global_position, yaw, _prone_tilt, true)
		if d > FIT_SLOP and now < 0.0:
			now = room_depth(Stance.PRONE, global_position, prone_yaw, _prone_tilt, true)
		if d <= maxf(FIT_SLOP, now):
			prone_yaw = yaw
			return


## The yaw the lying body turns to (_turn_prone): a bot's, its aim.
func _prone_goal_yaw() -> float:
	return aim_yaw


## The floor under it (smoothed), and prone the lean that lays the body on it, as far as its pads fit.
func _update_lean(delta: float) -> void:
	var n := get_floor_normal() if is_on_floor() else Vector3.UP
	_floor_n = _floor_n.lerp(n, 1.0 - exp(-12.0 * delta)).normalized()
	if stance != Stance.PRONE:
		return
	var want := _tilt_for(prone_yaw, _floor_n)
	if want.distance_to(_prone_tilt) < 0.002:
		return
	var next := _prone_tilt.move_toward(want, 2.0 * delta)
	var d := room_depth(Stance.PRONE, global_position, prone_yaw, next, true)
	if d <= FIT_SLOP or d <= room_depth(Stance.PRONE, global_position, prone_yaw, _prone_tilt, true):
		_prone_tilt = next
		_pose_pads()


## After the tick's move: never inside another fighter. What the move made of an overlap with one
## (the depth beyond the one it had where it started, with the other where it is now) is taken
## back at once: against the other's side flat (a body is a wall: nobody climbs it; it slides
## along, never through), on top of it or under it along the way out; where a third body or the
## map blocks that, back along its own move as far as that frees it (the velocity along it goes;
## where the sweep back is stopped short by the map, _put_back).
## The other phone's fighter is drawn a little in the past: it is kept out of also where its phone
## has it now (_ahead_of), which only holds a move back, never pushes (two players running at each
## other stop where they really touch or a little short of it, not where one is drawn; held back so,
## they meet halfway: _standoff_with). What was there before (the
## other came into it: the other phone's fighter, a revive, a wall) eases out at half its depth a
## tick, at most SOFT_PUSH (a light push), to the side (off a head too), never toward the far side
## of the first touch (_touch_side): one that came in deeper than its middle is never pushed
## through, and no move of its own goes that way while they touch. The velocity into the other
## goes. Its own moves are swept against the map and the walls alone (_apart_move). The match
## server does the same (bodies.js keepApart: it has every body where it is).
func _keep_apart(from: Vector3) -> void:
	var near := _near_bodies(from)
	if near.is_empty():
		_touch_side.clear()
		_held_ahead.clear()
		_standoff.clear()
		return
	# what it keeps out of: [fighter, its parts, ahead (where its phone has it, or where they meet in a
	# standoff: holds back, no push), coming (its body on its way, coming at this one: a hold by it
	# starts a standoff)]
	var now := _tick_s()
	var ids := {}
	var solids: Array = []
	for f: Fighter in near:
		ids[f.get_instance_id()] = true
		solids.append([f, f.parts(), false, false])
		var motion := f.ahead_motion()
		var meet := _standoff_with(f, motion, from, now)
		if meet != Vector3.INF:
			solids.append([f, f._parts(f.stance, meet, f.prone_yaw, f._prone_tilt), true, false])
		if not motion.is_empty():
			var ahead_at := _ahead_of(motion, f, from)
			if ahead_at.distance_to(f.global_position) > 0.01:
				var p0: Vector3 = motion[0]
				var to_me := Vector3(from.x - p0.x, 0.0, from.z - p0.z)
				var coming := (motion[1] as Vector3).dot(to_me.normalized()) > STANDOFF_REST
				solids.append([f, f._parts(f.stance, ahead_at, f.prone_yaw, f._prone_tilt), true, coming])
	for d: Dictionary in [_held_ahead, _standoff]:
		for id: int in d.keys():
			if not ids.has(id):
				d.erase(id)
	var start := _parts(stance, from, prone_yaw, _prone_tilt)
	var was: Array[float] = []
	for e: Array in solids:
		var c := _deepest_in(start, e[1], e[0])
		was.append(float(c[1]) if not c.is_empty() else 0.0)
	var wall_y := cos(floor_max_angle)
	var sides := {}
	var through: Array[bool] = []        # in deeper than the other's middle (its way out flipped)
	through.resize(solids.size())
	var touched := false
	for pass_i in 2:
		var mine := parts()
		var push := Vector3.ZERO
		for i in solids.size():
			var f: Fighter = solids[i][0]
			var ahead: bool = solids[i][2]
			var c := _deepest_in(mine, solids[i][1], f)
			if c.is_empty():
				continue
			var out: Vector3 = c[0]
			var depth := float(c[1]) - out.dot(push)
			if depth <= 0.0005:
				continue
			touched = true
			var flat := Vector3(out.x, 0.0, out.z)
			var side := flat.length()
			# (one it was in deeper than the middle of: the push took it out through that middle,
			# none of the depth is its own move's)
			var made := 0.0 if through[i] else clampf(depth - was[i], 0.0, depth)
			if made > 0.0005 and solids[i][3]:
				_held_ahead[f.get_instance_id()] = now
			var soft := minf((depth - made) * 0.5, SOFT_PUSH) if pass_i == 0 and not ahead else 0.0
			var id := f.get_instance_id() * (-1 if ahead else 1)
			var keep: Vector3 = sides.get(id, _touch_side.get(id, Vector3.ZERO))
			if keep == Vector3.ZERO:
				keep = flat / side if side >= 0.3 else _apart_from(f)
			sides[id] = keep
			if side >= 0.3 and flat.dot(keep) < 0.0:
				# the other came in deeper than this one's middle: out toward the side of the first
				# touch, softly, and this tick's move toward the far side taken back (what the push
				# so far leaves of it: the other's two solids hold back one move once)
				through[i] = true
				var went := -(global_position + push - from).dot(keep)
				push += keep * (maxf(went, 0.0) + soft)
				var back := -velocity.dot(keep)
				if back > 0.0:
					velocity += keep * back
				continue
			if absf(out.y) < wall_y:
				var h := flat / side
				push += h * (made / side) + _keep_side(h, keep) * soft
				var into := -velocity.dot(h)
				if into > 0.0:
					velocity += h * into
			else:
				push += out * made
				push += _keep_side(flat / side if side >= 0.3 else _apart_from(f), keep) * soft
				var into := -velocity.dot(out)
				if into > 0.0:
					velocity += out * into
		if push.y < 0.0 and is_on_floor():
			push.y = 0.0                 # (the floor holds it: the push to the side stays)
		if push.length() < 0.0001:
			break
		_apart_move(push)
	_touch_side = sides
	if not touched:
		return
	# Squeezed: back the way it came, as far as that frees it (where it started it was free of this
	# move's overlaps).
	if _made_at(global_position, solids, was, through) > FIT_SLOP:
		var way := global_position - from
		var lo := 0.0
		var hi := 1.0
		for i in 10:
			var t := (lo + hi) * 0.5
			if _made_at(from + way * t, solids, was, through) > FIT_SLOP:
				hi = t
			else:
				lo = t
		var to := from + way * lo
		_apart_move(to - global_position)
		if global_position.distance_to(to) > 0.001:
			_put_back(from, way, lo, solids, was, through)
		if way.length() > 0.000001:
			var u := way.normalized()
			var along := velocity.dot(u)
			if along > 0.0:
				velocity -= u * along


## The way back (to `lo` of the move `way` from `from`) stopped short by the map: a straight sweep
## back can clip what the move went over or round (the edge of a floor it stepped down from into
## another, a corner it slid past). The body is put there, else nearer where it started (3/4, 1/2
## and 1/4 of that, then the start): the first spot where it fits the map no worse than where it is
## (or within FIT_SLOP), the move's overlaps are gone and nothing of the map is in between
## (_way_clear). None: it stays.
func _put_back(from: Vector3, way: Vector3, lo: float, solids: Array, was: Array[float], through: Array[bool]) -> void:
	var here := _map_depth(global_position)
	for k in 5:
		var at := from + way * (lo * (1.0 - k * 0.25))
		if _map_depth(at) <= maxf(FIT_SLOP, here) and _made_at(at, solids, was, through) <= FIT_SLOP \
				and _way_clear(global_position, at, stance):
			global_position = at
			return


## The deepest overlap (m) of this body with its feet at `pos` with the map and the walls alone.
func _map_depth(pos: Vector3) -> float:
	var deepest := 0.0
	for c: Array in _overlaps(stance, pos, prone_yaw, _prone_tilt, false, false):
		deepest = maxf(deepest, float(c[1]))
	return deepest


## One of _keep_apart's own moves (`by`), swept against the map and the walls alone: the fighters
## are its business, worked out where they are now. The engine has them where the last physics step
## left them (a tick behind one that moved since), and one this body touches stops at once any move
## with the least part toward it: squeezed between two (sliding along one as a third ran into it
## from behind), the way out of the one it was pushed into was stopped by the other, and so was the
## way back, which left it inside (the TRAINING SQUAD's pile-up, tests/collide_check.gd).
func _apart_move(by: Vector3) -> void:
	var mask := collision_mask
	collision_mask = MASK_ROOM
	move_and_collide(by)
	collision_mask = mask


## Where this body (its feet at `from`) meets fighter f in a standoff (f's feet; INF: none), see
## STANDOFF_REST. One starts when f, whose body on its way held this one back while coming at it
## (_held_ahead), is seen at rest (its newest state, `motion`: ahead_motion) short of it: halfway
## across the gap left. It is over once f is there (at rest within reach), goes another way, or the
## newest state's age and STANDOFF_WAIT_S have gone by (put off while f still comes on).
func _standoff_with(f: Fighter, motion: Array, from: Vector3, now: float) -> Vector3:
	var id := f.get_instance_id()
	if motion.is_empty():
		_standoff.erase(id)
		return Vector3.INF
	var newest: Vector3 = motion[0]
	var vel: Vector3 = motion[1]
	var until := now + float(motion[2]) + STANDOFF_WAIT_S
	var moving := vel.length() > STANDOFF_REST
	var reach := _stance_radius(stance) + f._stance_radius(f.stance)
	var to_me := Vector3(from.x - newest.x, 0.0, from.z - newest.z)
	if _standoff.has(id):
		var so: Array = _standoff[id]
		if moving and vel.dot(so[2] as Vector3) > STANDOFF_REST:
			so[1] = maxf(float(so[1]), until)        # it still comes on
		elif moving or now > float(so[1]) or to_me.length() <= reach + 0.05:
			_standoff.erase(id)
			return Vector3.INF
		return so[0]
	if moving or not _held_ahead.has(id) or now - float(_held_ahead[id]) > STANDOFF_HELD_S:
		return Vector3.INF
	_held_ahead.erase(id)
	var gap := to_me.length() - reach
	if gap <= STANDOFF_MIN:
		return Vector3.INF
	var u := to_me / to_me.length()
	_standoff[id] = [newest + u * (gap * 0.5), until, u]
	return newest + u * (gap * 0.5)


## The physics ticks' clock (s): a standoff's times (it runs with the game's steps, a check's fixed
## steps too).
static func _tick_s() -> float:
	return float(Engine.get_physics_frames()) / float(Engine.physics_ticks_per_second)


## Direction h with no part toward the far side of a touch whose way out was `keep` at the first
## touch (ZERO: any way).
static func _keep_side(h: Vector3, keep: Vector3) -> Vector3:
	var k := h.dot(keep)
	if k >= 0.0:
		return h
	var v := h - keep * k
	return v.normalized() if v.length() > 0.1 else keep


## The deepest overlap of this body with its feet at `pos` with any of `solids` (_keep_apart's)
## beyond what it had where its move began (`was`); one it is in deeper than the middle of
## (`through`) is left to the soft push out.
func _made_at(pos: Vector3, solids: Array, was: Array[float], through: Array[bool]) -> float:
	var mine := _parts(stance, pos, prone_yaw, _prone_tilt)
	var worst := 0.0
	for i in solids.size():
		if through[i]:
			continue
		var c := _deepest_in(mine, solids[i][1], solids[i][0])
		if not c.is_empty():
			worst = maxf(worst, float(c[1]) - was[i])
	return worst


## After the tick's move: out of anything of the map or a wall the body is in. The engine's sweeps
## keep it out, all but very rarely: a snap down onto the floor from a hair above it can miss the
## floor and sink the body into it (seen after brushing a lying body). Each overlap deeper than
## FIT_SLOP is taken out along its own way out (as the engine's recovery, all of it at once), and
## the velocity into it goes; room_fixes counts them (the checks show it). Never across a wall
## (_way_clear) and only further out (a pad pressed through a thin wall points out of its far
## side: it would go through, or back and forth), else it stays.
func _keep_out_of_room() -> void:
	var push := Vector3.ZERO
	var before := 0.0
	for i in 3:
		var step := Vector3.ZERO
		for c: Array in _overlaps(stance, global_position + push, prone_yaw, _prone_tilt, false, false):
			var out: Vector3 = c[0]
			if i == 0:
				before = maxf(before, float(c[1]))
			var depth := float(c[1]) - out.dot(step)
			if depth > FIT_SLOP:
				step += out * depth
		if step.length() < 0.0005:
			break
		push += step
	if push == Vector3.ZERO:
		return
	if (push.x != 0.0 or push.z != 0.0) and not _way_clear(global_position, global_position + Vector3(push.x, 0.0, push.z), stance):
		return
	var after := 0.0
	for c: Array in _overlaps(stance, global_position + push, prone_yaw, _prone_tilt, false, false):
		after = maxf(after, float(c[1]))
	if after > before - 0.0005:
		return
	room_fixes += 1
	global_position += push
	var n := push.normalized()
	var into := -velocity.dot(n)
	if into > 0.0:
		velocity += n * into


## A stance change moved the body by `by` for room (the player's drawn tick follows: Player).
func _nudged(_by: Vector3) -> void:
	pass


## Whether the body is put where another phone's states say (RemoteFighter): it takes any stance
## where it is, and the fighters run here keep clear of it.
func _placed_by_net() -> bool:
	return false


func _stance_radius(s: int) -> float:
	return PRONE_RADIUS if s == Stance.PRONE else BODY_RADIUS


func _stance_height(s: int) -> float:
	match s:
		Stance.CROUCH:
			return CROUCH_HEIGHT
		Stance.PRONE:
			return PRONE_HEIGHT
	return STAND_HEIGHT


## Crouch on/off (the bot's cover logic).
func set_crouch(on: bool) -> void:
	set_stance(Stance.CROUCH if on else Stance.STAND)


# ---------------------------------------------------------------- movement / tick

func _think(_delta: float) -> void:
	pass


func move_speed() -> float:
	if knocked:
		return KNOCK_SPEED               # crawling, whatever the gun
	var deflect := clampf(move_dir.length(), 0.0, 1.0)
	var speed := RUN_SPEED
	match stance:
		Stance.CROUCH:
			speed = CROUCH_SPEED
		Stance.PRONE:
			speed = PRONE_SPEED
		_:
			if sprinting and move_dir.y > 0.3:
				speed = SPRINT_SPEED
			elif deflect < WALK_DEFLECT:
				speed = WALK_SPEED * deflect / WALK_DEFLECT      # a light push walks, a normal push runs
	var d := weapon().def
	speed *= Weapons.move_mult(d)
	if ads:
		speed *= ADS_MULT
	if is_firing_recently():
		speed *= float(d.get("fire_move", 0.85))
	if healing:
		speed *= HEAL_MULT
	if reviving != null:
		speed = 0.0                      # a revive is done standing still (moving cancels it)
	return speed * rule_speed


func _physics_process(delta: float) -> void:
	if not alive:
		velocity.x = 0.0
		velocity.z = 0.0
		if not is_on_floor():
			velocity.y -= GRAVITY * delta
		_pose_pads()
		move_and_slide()
		return
	stance_lock = maxf(stance_lock - delta, 0.0)
	if knocked and not frozen and revived_by == null and knock_hp > 0.0:
		# Bleeding out: KNOCK_HP over BLEED_S while nobody revives it.
		knock_hp = maxf(knock_hp - KNOCK_HP / BLEED_S * delta, 0.0)
		if knock_hp <= 0.0:
			last_hit_cause = "bleed"
			knock_finished.emit(self, null, false)
	if not frozen:
		_think(delta)
	else:
		move_dir = Vector2.ZERO
	var w := weapon()
	if w.tick(delta):
		_on_reload_done()
	_update_heal(delta)
	rotation.y = aim_yaw
	if stance == Stance.PRONE:
		_turn_prone(delta)
	if not is_player:
		# A bot's body faces its aim; lying, the way it lies (it turns over at PRONE_TURN_RATE).
		var turn := wrapf(prone_yaw - aim_yaw, -PI, PI) if stance == Stance.PRONE else 0.0
		if turn != body_turn:
			body_turn = turn
			model.rotation.y = turn
	_pose_pads()
	var flat := Basis(Vector3.UP, aim_yaw)
	var dir2 := move_dir.limit_length(1.0)
	var wish := flat * Vector3(dir2.x, 0.0, -dir2.y)
	if wish.length() > 0.001:
		wish = wish.normalized()
	if sprinting and (dir2.length() < 0.3 or dir2.y < 0.3 or stance != Stance.STAND or ads or healing):
		sprinting = false
	var target_v := wish * (move_speed() if dir2.length() > 0.08 else 0.0)
	var on_floor := is_on_floor()
	var accel := 38.0 if on_floor else 9.0
	velocity.x = move_toward(velocity.x, target_v.x, accel * delta)
	velocity.z = move_toward(velocity.z, target_v.z, accel * delta)
	if on_floor:
		if want_jump and not healing and not knocked:
			if stance != Stance.STAND:
				if not set_stance(Stance.STAND):
					stance_refused.emit(Stance.STAND)
			else:
				velocity.y = JUMP_V * rule_jump
				_peak_y = global_position.y
				Audio.play_at("jump", global_position, -9.0)
				model.on_jump()
	else:
		velocity.y -= GRAVITY * delta
		_peak_y = maxf(_peak_y, global_position.y)
	want_jump = false
	var from := global_position
	move_and_slide()
	if bodies_on:
		_keep_apart(from)
		_keep_out_of_room()
	_update_lean(delta)
	var now_floor := is_on_floor()
	if _was_air and now_floor:
		_land()
	if now_floor:
		_peak_y = global_position.y
	_was_air = not now_floor
	_footsteps(delta, now_floor)
	var local_v := Basis(Vector3.UP, drawn_yaw()).inverse() * velocity
	model.sprint = sprinting
	model.aiming = ads
	model.update_locomotion(Vector2(local_v.x, -local_v.z), stance, now_floor, delta)
	_set_model_aim()


## The yaw the model is drawn at (locomotion plays relative to it, so a body that faces where it
## runs plays the forward run): the aim's plus body_turn.
func drawn_yaw() -> float:
	return aim_yaw + body_turn


## The model's aim: along the aim. A body turned off it (body_turn) points its gun the way it faces
## (along the aim the gun would stick out sideways or through the chest), and the chest's bend after
## the pitch fades out with the turn (with the aim behind it, it would bend backwards). Lying, the
## chest and the gun turn toward the aim as far as PRONE_FIRE_CONE (prone_twist): within that, the
## gun is along the aim (the only time a lying body shoots: prone_faces_aim).
func _set_model_aim() -> void:
	var off := body_turn + prone_twist()
	if not is_player and model.aim_mod:
		model.aim_mod.twist = prone_twist()     # (the player's eases there: Player._update_body_turn)
	if absf(off) <= 0.01:
		model.set_aim(aim_pitch, aim_forward())
		return
	var pitch := aim_pitch * maxf(cos(off), 0.0)
	model.set_aim(pitch, -(Basis(Vector3.UP, aim_yaw + off) * Basis(Vector3.RIGHT, pitch)).z)


func _land() -> void:
	var drop := _peak_y - global_position.y
	Audio.play_at("land", global_position, -9.0)
	if drop > FALL_SAFE:
		take_damage((drop - FALL_SAFE) * FALL_DMG_PER_M, "fall", null, global_position, "fall")


func _process(delta: float) -> void:
	_draw_offsets(delta)
	_update_hitboxes()


## The drawn body: the offset a nudge for room left (_ease_off) eases out, and the model leans with
## the slope a prone body lies on. (The player's model is placed by Player._process.)
func _draw_offsets(delta: float) -> void:
	if _ease_t < 1.0:
		_ease_t = minf(_ease_t + delta / EASE_S, 1.0)
		_ease_off = _ease_from * (1.0 - smoothstep(0.0, 1.0, _ease_t))
	if model == null:
		return
	if not is_player and (_ease_off != Vector3.ZERO or model.position != Vector3.ZERO):
		model.position = global_basis.inverse() * _ease_off if is_inside_tree() else Vector3.ZERO
	var want := Vector2(_prone_tilt.x, _prone_tilt.z) if stance == Stance.PRONE else Vector2.ZERO
	if want != _tilt_drawn:
		_tilt_drawn = _tilt_drawn.lerp(want, 1.0 - exp(-8.0 * delta)) if _tilt_drawn.distance_to(want) > 0.001 else want
		model.rotation = Vector3(_tilt_drawn.x, model.rotation.y, _tilt_drawn.y)


## Step sounds (and, for anyone but this phone's player, the minimap's footprints) at the pace of
## the horizontal speed; on_floor: the fighter stands on something (an online opponent's comes
## with its state, it never runs move_and_slide here).
func _footsteps(delta: float, on_floor: bool) -> void:
	if not on_floor:
		return
	var hs := horizontal_speed()
	if hs < 1.4:
		_step_timer = 0.0
		return
	_step_timer += delta * (hs / RUN_SPEED)
	var interval := 0.3 if stance == Stance.STAND else 0.5      # half a run cycle (runx_*) at RUN_SPEED
	if _step_timer >= interval:
		_step_timer = 0.0
		var quiet := stance != Stance.STAND or hs < WALK_SPEED + 0.3
		# Someone else's run is loud and carries (it gives them away); a walk or a crouch only
		# close by. Your own steps stay soft.
		var vol := -12.0 if is_player else (1.0 if not quiet else -11.0)
		var reach := 40.0 if is_player else (48.0 if not quiet else 16.0)
		Audio.play_at("footstep_%d" % (rng.randi() % 4 + 1), global_position, vol, rng.randf_range(0.9, 1.1), reach)
		if arena and arena.has_method("on_footstep") and not quiet:
			arena.on_footstep(self)
