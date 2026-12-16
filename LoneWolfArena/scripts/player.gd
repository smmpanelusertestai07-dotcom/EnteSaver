class_name Player
extends Fighter
## Local player: over-the-shoulder camera, touch look / drag-fire, scopes, recoil and aim assist.

const CAM_HEIGHT := 1.62
## Over the right shoulder: the camera's pivot steps CAM_SHOULDER right of the head and CAM_RAISE
## up (in the view's own axes), so the crosshair's ray passes clear of the own body and the head
## sits below and left of the crosshair, never on it; the camera then hangs CAM_DIST behind.
const CAM_SHOULDER := 0.55
const CAM_RAISE := 0.2
const CAM_DIST := 3.25
## The camera's collision: a sphere this big is swept from the head to the pivot (a container at
## the right side, a low roof) and the spring arm sweeps it behind (a wall at the back), against
## the map and the deployed walls, so the view never cuts into a wall.
const CAM_RADIUS := 0.18
const CAM_MASK := LAYER_WORLD | LAYER_SHIELD
## Nearer than this to the head the own model is hidden (no view from inside it); nearer than
## FADE_DIST, or with the body within COVER_GAP of the crosshair's ray, it is see-through.
const HEAD_CLEAR := 0.45
const FADE_DIST := 0.95
const COVER_GAP := 0.06
const ADS_DIST := 1.5
const FOV_HIP := 68.0
const PITCH_MIN := -70.0
const PITCH_MAX := 62.0

## Aim assist tuning. The feel being matched: the crosshair slows down and "sticks" to an enemy
## it is over and follows them when they strafe; firing pulls it sideways onto the body and holds
## it on the BODY against the recoil (part of the climb shows: recoil_show, SHOW_TOP_F): on the
## chest after a plain press, and once the thumb has dragged, at the height the drag left it,
## however slowly or unevenly the thumb moved. Headshots come from a drag: an upward drag from the
## body meets the head as a "stop" that takes a fixed share of the screen in thumb travel at any
## distance (head_drag), with a lip over it (lip_drag) that still slows the drag and pulls a short
## overshoot back onto the head; only a very long drag goes over it (and misses over the head). A
## quick upward drag (a flick) toward a body's head arms a DRAG HEADSHOT (DRAG_HEAD_*): ONE shot
## per flick, the first fired while it lasts (or the first shot of a press that comes within
## DRAG_HEAD_WINDOW of it), goes to the head (a shotgun's centre pellets). Firing then holds the body
## again (HEAD_AFTER_F): no lasting head lock, so holding FIRE on a body lands on the body and
## headshots come only from drags, the spread and the recoil; another headshot needs another flick.
## The first shot waits a moment for a drag that starts with the press.
const ASSIST := {
	"strength": 0.9,            # overall assist; each gun scales it by its "assist" factor
	"range_hip": 30.0,          # metres, hip fire / red dot
	"range_scope": 80.0,        # metres, sniper scope
	"cone_deg": 9.0,            # acquisition cone half-angle at 10 m (wider up close)
	"cone_scope_deg": 2.5,
	"bubble_deg": 1.2,          # angular margin around the body that still counts as "on target"
	"track_deg": 3.0,           # tracking keeps following while the crosshair is this close to the body
	"friction": 0.4,            # look sensitivity multiplier on the body (lower = stickier)
	"head_band": HEAD_RADIUS,   # m around the head centre that counts as the head: its hit zone
	"neck_drag": 0.075,         # screen heights of drag from the chest up to the head band: less stays on the body
	"head_drag": 0.18,          # screen heights of drag the head band takes up: the head "stop" ...
	"lip": 0.3,                 # m over the head band that still slows a drag, pulls back onto the head
	                            # and counts for a drag headshot (1.25 head heights; over it: a miss)
	"lip_drag": 0.06,           # ... and the lip; a longer drag goes over the head
	"drag_dead": 0.006,         # screen heights the thumb must travel up or down after the press before
	                            # it counts as a drag (a resting thumb's jitter stays inside it)
	"drag_side": 0.35,          # sideways share an upward drag on the target keeps (the body lock)
	"track": 1.0,               # share of the target's angular motion the aim follows on target
	"pull_rate": 20.0,          # 1/s exponential pull toward the aim point while firing (body lock)
	"pull_max_deg": 160.0,      # deg/s cap of that pull (a fast drag still breaks away)
	"on_target_spread": 0.35,   # spread multiplier while the crosshair is on the target (full strength)
	"recoil_show": 0.6,         # share of the gun's climb the body hold lets show (up to SHOW_TOP_F)
}
## The drag headshot (see ASSIST). A look drag (FIRE's or the look area's) arms it while the thumb
## moves up at DRAG_HEAD_SPEED or faster, mostly upward, after DRAG_HEAD_MIN (x the gun's assist, as
## the drag regions) of upward travel in that movement: a flick shorter than that is too little
## wherever it starts (at the press the neck's own share stops it too; in the middle of a burst,
## with the climb's crosshair near the head, only this does), with the crosshair on the assist
## target's body, its head or the lip over it; it
## stays armed DRAG_HEAD_WINDOW s after the last such movement (so a press within that time counts:
## a flick on the look area, then FIRE). The first shot fired while armed (or the first shot of a
## press that was armed) goes to the head's centre when the crosshair is level with the target's
## column and between DRAG_HEAD_REACH m under the head band (the top of the neck: a drag that stops
## lower stays on the body) and the top of the lip: a single bullet with DRAG_HEAD_SPREAD of its
## spread, a shotgun's DRAG_HEAD_PELLETS share of its pellets (the centre ones; the rest spread round
## the crosshair).
## That shot spends the flick: the drag headshot is over, and the same upward movement arms no
## other (an automatic gun's next bullets are the body hold's), until the thumb stops or goes down
## and flicks again. A drag that goes over the lip misses over the head. The sniper scope gets none
## (like the magnet).
const DRAG_HEAD_SPEED := 0.3     # screen heights per second of upward thumb movement
const DRAG_HEAD_MIN := 0.06      # screen heights (x the gun's assist) of upward travel one movement needs before it counts
const DRAG_HEAD_WINDOW := 0.15   # s it stays armed after the last upward movement
const DRAG_HEAD_REACH := 0.06    # m under the head band a shot is still taken up to the head
const DRAG_HEAD_SPREAD := 0.2    # share of the spread a drag headshot keeps
const DRAG_HEAD_PELLETS := 0.375 # share of a shotgun's pellets that go to the head (3 of 8)
const HEAD_AFTER_F := 0.6        # where firing holds once the drag headshot is over (0 the chest, 1 the head band's bottom),
                                 # and the highest a drag that stops under the head makes it hold
## Recoil, per gun (Weapons: recoil_v degrees a shot, x (1 + recoil_ramp x the shots of the burst so
## far, up to 14), x 0.8 through a sight, x 0.75 crouched, x 0.6 prone; recoil_h the random sideways
## part). Each shot:
## - kicks the view up by that much (_punch: drawn only, the bullets and the assist keep the aim's
##   line), back in about 0.15 s (PUNCH_RECOVER): the kick you see and feel on every shot;
## - adds CLIMB_SHARE of it to the climb (recoil_pitch, and the sideways part to recoil_yaw: the
##   camera and the aim's line, so the bullets climb with the crosshair). The climb builds over a
##   burst (it eases off at CLIMB_EASE while the gun fires on, a shot at most CLIMB_GAP s after the
##   last) and comes back down between bursts (CLIMB_RECOVER): without the assist the thumb pulls
##   down against it. The assist's body hold takes in all but recoil_show of the climb while it
##   holds a target (the thumb still or dragging, not over the head) and never lets the climb take
##   the crosshair over the top (_climb_top: SHOW_TOP_F of the way from the chest to the head band,
##   the shoulders, and at range lower, so that the gun's spread round it reaches at most SHOW_HEAD
##   of the head band up), nor more than that much over the hold, so held FIRE stays on the body:
##   the crosshair creeps up a little over a long burst (the spread then finds the head now and
##   then, at any range), and settles back onto the hold after it. A hold the thumb raised (small
##   flicks or a slow drag in the middle of a burst) gets only what is left up to that top, taken
##   off as soon as the thumb stops (_update_aim_assist), so a flick's crosshair never stays over
##   the top with the climb still on it. On a body whose head is not over its chest on screen
##   (prone, knocked) the climb does not show at all;
## - RECOIL_KEEP of it stays in the aim when no assist holds a target (the crosshair returns only
##   partly; _assist_engaged).
const PUNCH_RECOVER := 20.0      # 1/s
const CLIMB_SHARE := 0.6
const CLIMB_EASE := 0.8          # 1/s while the gun fires on
const CLIMB_RECOVER := 7.0       # 1/s between bursts
const CLIMB_GAP := 0.2           # s after a shot the gun still counts as firing on
const SHOW_TOP_F := 0.8          # the highest the climb takes a held crosshair (0 the chest, 1 the head band's bottom) ...
const SHOW_HEAD := 0.5           # ... and the most of the head band's height the spread round it may reach up into (its middle)
const RECOIL_KEEP := 0.1
## Where the drawn body faces (Fighter.body_turn, its yaw off the aim), each frame (facing_mode):
## - "aim": firing, aiming down a sight, an item in hand or thrown, knocked, the victory pose, and
##   moving within FACE_RUN_DELAY s after any of those: the body faces the crosshair and strafes.
##   Firing, the sight and an item turn it there at once (face_aim: the shots leave where the
##   crosshair is, the camera stays put). On the move the legs play the run's sideways and back
##   clips (the strafe). Turning the hips toward the run instead, the chest twisted back onto the
##   crosshair, was tried: on a straight sideways run the planted foot slid about twice as much
##   (the forward and sideways clips mixed), so the whole body keeps to the crosshair;
## - "run": moving otherwise (the stick, or the auto sprint): the body turns to where it moves,
##   camera-relative (stick up: away from the camera; sideways: to that side; down: round, running
##   toward the camera), at BODY_TURN_RATE and at most BODY_TURN_MAX, on the floor and in the air,
##   and plays the forward run (no strafing legs). A look drag turns the camera and the run together:
##   the body keeps its angle to the camera (stick up: its back stays to it);
## - "hold": standing still (the free look with no button, the default camera): a look drag turns
##   the camera and the aim round the character while its body keeps facing where it stood, so the
##   camera can go all the way round to its face; its head looks toward the camera's look.
## The eye button (setting Free look button) still turns only the camera, also while running.
const BODY_TURN_RATE := 14.0     # 1/s: the turn toward where the body should face (exponential) ...
const BODY_TURN_MAX := 14.0      # ... at most this fast (rad/s: half a turn in about a quarter second)
const FACE_RUN_DELAY := 0.45     # s the moving body keeps facing the crosshair after a shot, the sight or an item
const MOVE_FACE_MIN := 0.12      # stick deflection from which the body counts as moving (the HUD's dead zone)
const HEAD_FOLLOW := 0.9         # rad the held body's head turns at most toward the camera's look
const DRAG_SHOT_WINDOW := 0.15   # s the first shot may wait for a drag that starts with the press
const DRAG_SHOT_START := 0.04    # no drag by then (or the drag paused): it fires
const HOLD_F_MIN := -3.0         # the lowest height firing holds on a body (0 the chest, 1 the head band's bottom): the feet
## The look response, measured on the reference with the same strokes on both games (design/
## STYLE_SPEC "Look response"). The view turns with the finger's place from where it went down,
## not with its speed: bringing the finger back turns the view back. `yaw` is the full rate in
## degrees per screen height of drag at sensitivity 0; each 100 of sensitivity (the settings run
## 0..200) adds `per_100` of that: 200 turns twice as fast as 0, the default 65 about a third
## faster. Pitch turns at `pitch` of the yaw's rate. `curve` gives the rate as a share of the full
## one at each distance (screen heights) of the finger from where it went down, straight lines
## between: a slow first stretch (fine aim, and a thumb settling on FIRE does not shake the
## view), the full rate from there, and faster and faster past a third of the screen (a long
## swipe turns right round). Through a sight the rate follows the zoom (the same speed across
## the screen).
const LOOK := {"yaw": 136.0, "per_100": 0.5, "pitch": 0.72,
	"curve": [[0.0, 0.26], [0.0833, 0.26], [0.0833, 1.0], [0.347, 1.0], [0.521, 1.8], [0.729, 2.32]]}

var rig: Node3D
var yaw_node: Node3D
var pitch_node: Node3D
var spring: SpringArm3D
var camera: Camera3D
var firing := false
var recoil_pitch := 0.0
var recoil_yaw := 0.0
var _punch := 0.0                     # the view's kick of the last shots (degrees up, drawn only: see RECOIL_KEEP)
var shake := 0.0
var assist_target: Fighter
var assist_on := true                 # tests compare the aim with and without the assist
var room_assist := true               # a custom room's AIM ASSIST rule (RoomRules.aim_assist, set by the arena)
var aim_zone := ""                    # crosshair on the assist target: "head", "body" or ""
var _shot_wait := -1.0                # s since the press while the first shot waits (-1: not waiting)
var _stroke := [Vector2.ZERO, Vector2.ZERO]   # the finger from where it went down (screen heights): a look stroke, FIRE's drag
var _stroke_plain := [false, false]           # that stroke turns at the full rate all along (a test's plain turn)
var _v_drag := 0.0                    # vertical look drag since the last physics tick (screen heights)
var _v_travel := 0.0                  # the thumb's net vertical travel since FIRE went down (+ = up)
var _v_moved := false                 # the thumb moved up or down in this tick
var _hold_f := 0.0                    # the height firing holds on the body: 0 the chest, 1 the head band's bottom
var _since_v_move := 99.0             # s since the last vertical movement at all (the first shot)
var _on_column := false               # crosshair level with the target (the drag regions apply)
var _chest_p := 0.0                   # aim pitch of the chest, the head band's bottom and top and
var _head_lo := 0.0                   # the lip's top (the drag regions' edges)
var _head_hi := 0.0
var _lip_hi := 0.0
var _spread_scale := 1.0               # the target's distance from where the shots start over its distance from the camera
var _x_drag := 0.0                    # sideways look drag since the last physics tick (screen heights, absolute)
var _up_run := 0.0                    # upward thumb travel in the movement going on (screen heights)
var _since_up := 99.0                 # s since the thumb last moved up
var _drag_head_left := 0.0            # s the drag headshot stays armed (DRAG_HEAD_*)
var _flick_spent := false             # the upward movement going on has had its drag headshot (one per flick)
var _drag_target: Fighter             # whose head it is armed for
var _press_drag := false              # this press's first shot is still to come and the drag headshot was armed for it
var drag_shots := 0                   # shots taken to the head by the drag headshot (the checks read it)
var _col_yaw := 0.0                   # aim yaw of the target's column and the half width counted on it
var _col_tol := 0.0
var _head_yaw := 0.0                  # aim yaw of the target's head (the column's top)
var _anchor := ""                     # what firing holds since the thumb last moved: "head", "body" (at _hold_f), "over"
## The match won: the own character plays its victory pose; the camera stays where it is (no orbit
## to the front: the reference shows no camera move after the last kill) and the controls stay off.
var victory_cam := false
var free_look := false                # eye button held: the camera turns around you, the aim stays
var _free := Vector2.ZERO             # the free look's camera yaw / pitch offset (radians)
## The run's free look (air_look_allowed): with run mode TAP or DRAG (not MIXED), a look stroke
## that starts to move while the body sprints, or runs in the air (a running jump), turns only the
## camera round the character (all the way to its face); the aim, so the run's direction and the
## body's facing, stays. Letting go eases the camera back behind the run in about AIR_LOOK_RETURN's
## 0.3 s, and so does the end of the sprint (the stick let go, pulled back, a shot, the sight) with
## the finger still down; a jump's stroke still held after the landing keeps the view until it is
## let go. FIRE turns the aim to the camera's crosshair at once (the shots go where it shows).
const AIR_LOOK_RETURN := 10.0         # 1/s: the camera's way back behind the run
var _air_look := false                # the look stroke going on is the run's free look
var _free_air := false                # _free comes from the run's free look (not the eye button)
var _look_sprint := false             # the run's free look going on has seen a sprint (it ends with it)
var _look_held := false               # a look stroke (the look area, not FIRE) is down
var _turn_aim := INF                  # aim_yaw when body_turn was last updated
var _since_aim := 99.0                # s since the body last had to face the crosshair (facing_mode)
var spectating: Fighter               # eliminated: whose view the camera follows (the killer)
var _spectate_wait := 0.0             # s left on the own fall before the camera goes to them
var _watched: Fighter                 # whom the camera followed last frame (a new one: a cut, no sweep)
## What this player still carried when eliminated ({"walls", "frags", "medkits"}; {} while alive):
## the SPECTATING card shows it.
var kit_at_death := {}
var crosshair_on_target := false      # HUD: crosshair turns red
var _red_target: Fighter              # whom it is red on (a shot then goes to them)
var _track_dir := Vector3.ZERO        # last camera->target chest direction (for tracking)
var _track_target: Fighter
var _faded := false
var _hidden_close := false            # the camera is at the head: the own model is hidden
var _cam_query: PhysicsShapeQueryParameters3D
var _cam_y := CAM_HEIGHT
var _fov := FOV_HIP
var _scope_hold := false              # "hold fire to scope" for snipers: fire on release
var ready_item := ""                  # "wall" or "grenade" in hand: FIRE puts it down / throws it
var _item_held := false               # FIRE is down with an item in hand (it goes on the release)
var _wall_ghost: MeshInstance3D       # where the wall in hand would stand
var arc_normal := Vector3.UP          # the surface the last grenade_arc() ends on
var _tick_from := Vector3.INF         # the body's place before and after the last physics tick: at
var _tick_to := Vector3.INF           # 90 or 120 frames a second the camera and the model are drawn between


func _ready() -> void:
	is_player = true
	add_to_group("fighters")
	_build_camera()


func _build_camera() -> void:
	rig = Node3D.new()
	rig.name = "CameraRig"
	rig.top_level = true
	add_child(rig)
	yaw_node = Node3D.new()
	rig.add_child(yaw_node)
	pitch_node = Node3D.new()
	yaw_node.add_child(pitch_node)
	spring = SpringArm3D.new()
	spring.spring_length = CAM_DIST
	spring.collision_mask = CAM_MASK
	spring.margin = 0.08
	spring.position = Vector3(CAM_SHOULDER, CAM_RAISE, 0)
	var sph := SphereShape3D.new()
	sph.radius = CAM_RADIUS
	spring.shape = sph
	pitch_node.add_child(spring)
	camera = Camera3D.new()
	camera.fov = FOV_HIP
	camera.near = 0.06
	camera.far = 600.0
	spring.add_child(camera)
	camera.current = true
	spring.add_excluded_object(get_rid())
	rig.global_position = global_position + Vector3.UP * CAM_HEIGHT


# ---------------------------------------------------------------- input API (called by HUD)

func scope_type() -> String:
	return String(weapon().def.get("scope", "none"))


func is_scoped() -> bool:
	return ads and scope_type() == "sniper"


## The sight a gun aims through: "sniper" (the full scope), "2x" (a red-dot gun that lists a SCOPE
## 2X: it aims at twice the hip view's zoom, see Weapons), "reddot", or "none" (iron sights, fists).
static func sight_of(def: Dictionary) -> String:
	var s := String(def.get("scope", "none"))
	if s == "reddot" and "SCOPE 2X" in (def.get("attach", []) as Array):
		return "2x"
	return s


## The sensitivity setting that turns the view: General from the hip, the sight's own while aiming
## (Red Dot also for iron sights).
static func sens_key(def: Dictionary, aiming: bool) -> String:
	if not aiming:
		return "sens_general"
	match sight_of(def):
		"sniper":
			return "sens_sniper"
		"2x":
			return "sens_2x"
	return "sens_reddot"


## How much a sensitivity setting (0..200) speeds the look up: 1 at 0, 2 at 200 (LOOK).
static func sens_gain(value: float) -> float:
	return 1.0 + clampf(value, 0.0, 200.0) / 100.0 * float(LOOK.per_100)


## Degrees of yaw one pixel of drag gives at the full rate (LOOK), for the view as it is: the
## hip's or the sight's sensitivity, and through a sight the zoom (the same speed across the screen).
func look_deg_per_px() -> float:
	var vh := get_viewport().get_visible_rect().size.y
	var rate := float(LOOK.yaw) / maxf(vh, 1.0) * sens_gain(float(Game.settings.get(sens_key(weapon().def, ads), 65)))
	if ads:
		rate *= tan(deg_to_rad(_fov) * 0.5) / tan(deg_to_rad(FOV_HIP) * 0.5)
	return rate


## A look stroke starts: the finger went down on the look area (FIRE's own drag starts with
## set_firing). plain: the stroke turns at the full rate all along (a test that wants a plain
## turn; a player's stroke follows LOOK.curve).
func look_begin(from_fire_button := false, plain := false) -> void:
	var k := 1 if from_fire_button else 0
	_stroke[k] = Vector2.ZERO
	_stroke_plain[k] = plain
	if k == 0:
		_look_held = true
		_air_look = false
		_look_sprint = false


## The look area's finger is up: the run's free look ends (the camera eases back behind the run).
func look_end() -> void:
	_look_held = false
	_air_look = false
	_look_sprint = false


## Whether a look stroke that starts to move now is the run's free look: run mode TAP or DRAG (not
## MIXED), alive, running (the stick or the auto sprint) and sprinting or in the air, with nothing
## that faces the crosshair (firing, a sight, an item) and not the eye button's free look.
func air_look_allowed() -> bool:
	return int(Game.settings.get("run_mode", 2)) != 2 and alive and not knocked and stick_moves() \
		and (sprinting or not is_on_floor()) and not acts_along_aim() and not free_look and not victory_cam


## LOOK.curve summed up from 0 to d (screen heights from where the finger went down): the drag at
## the full rate that turns the view as far.
static func look_travel(d: float) -> float:
	var curve: Array = LOOK.curve
	var sum := 0.0
	for i in curve.size() - 1:
		var a: Array = curve[i]
		var b: Array = curve[i + 1]
		if d <= float(a[0]):
			return sum
		if float(b[0]) > float(a[0]):
			var x := minf(d, float(b[0]))
			var at_x := lerpf(float(a[1]), float(b[1]), (x - float(a[0])) / (float(b[0]) - float(a[0])))
			sum += (x - float(a[0])) * (float(a[1]) + at_x) * 0.5
	var last: Array = curve[curve.size() - 1]
	return sum + maxf(d - float(last[0]), 0.0) * float(last[1])


## The rate (a share of the full one) of a move (screen heights) of stroke k, which takes the
## finger from one distance from where it went down to another: exact for any size of move.
func _stroke_rate(k: int, move: Vector2) -> float:
	if _stroke_plain[k]:
		return 1.0
	var from: Vector2 = _stroke[k]
	var to := from + move
	_stroke[k] = to
	var d0 := from.length()
	var d1 := to.length()
	if absf(d1 - d0) < 1e-5:
		return (look_travel(d0 + 0.001) - look_travel(maxf(d0 - 0.001, 0.0))) / (0.001 + minf(d0, 0.001))
	return (look_travel(d1) - look_travel(d0)) / (d1 - d0)


func reset_for_round(pos: Vector3, yaw: float) -> void:
	super(pos, yaw)
	firing = false
	_shot_wait = -1.0
	_v_drag = 0.0
	_v_travel = 0.0
	_v_moved = false
	_hold_f = 0.0
	_anchor = ""
	_x_drag = 0.0
	_up_run = 0.0
	_drag_head_left = 0.0
	_flick_spent = false
	_drag_target = null
	_press_drag = false
	_scope_hold = false
	recoil_pitch = 0.0
	recoil_yaw = 0.0
	_punch = 0.0
	shake = 0.0
	victory_cam = false
	_watched = null
	free_look = false
	_free = Vector2.ZERO
	_air_look = false
	_free_air = false
	_look_sprint = false
	_look_held = false
	face_aim()
	_since_aim = FACE_RUN_DELAY
	_track_target = null
	spectating = null
	put_away_item()


## Whom the camera follows now (null: the own character): the killer, once the fall was shown.
func spectating_now() -> Fighter:
	if alive or spectating == null or not is_instance_valid(spectating) or not spectating.alive or _spectate_wait > 0.0:
		return null
	return spectating


## Eliminated: after a moment on the fall the camera follows whoever made the kill, from behind
## their shoulder, like the reference's spectating view (until the next round).
func die(killer: Fighter, headshot := false) -> void:
	put_away_item()
	if alive:
		kit_at_death = {"walls": shields, "frags": grenades, "medkits": medkits}
	spectating = killer if killer != null and killer != self else null
	_spectate_wait = 1.0
	super(killer, headshot)


## Team modes: knocked down (Fighter.knock): the item in hand goes away, FIRE lets go.
func knock(by: Fighter, headshot := false) -> void:
	put_away_item()
	firing = false
	_shot_wait = -1.0
	_scope_hold = false
	super(by, headshot)


## The aim was set directly (not dragged): firing decides afresh what to hold.
func forget_aim_hold() -> void:
	_anchor = ""
	_v_travel = 0.0
	_hold_f = 0.0


func _assist_active() -> bool:
	return assist_on and room_assist and not is_free_looking() and assist_allowed(int(Game.settings.get("aim_precision", 0)), ads)


## The Aim precision setting: 0 assisted (the assist always works), 1 manual while aiming down a
## sight (assisted from the hip), 2 fully manual. The red crosshair shows either way.
static func assist_allowed(precision: int, aiming: bool) -> bool:
	return precision <= 0 or (precision == 1 and not aiming)


## Free look (the eye button): while it is held a drag turns the camera all the way around the
## character (its face too) without turning the character or the aim, at the Free Look
## sensitivity.
func start_free_look() -> void:
	free_look = alive and not firing
	if free_look:
		_air_look = false
		_free_air = false
		_look_sprint = false


func add_free_look(rel: Vector2) -> void:
	if not free_look:
		return
	var deg_per_px := float(LOOK.yaw) / maxf(get_viewport().get_visible_rect().size.y, 1.0) * sens_gain(float(Game.settings.sens_freelook))
	_free.x -= deg_to_rad(rel.x * deg_per_px)
	_free.y = clampf(_free.y - deg_to_rad(rel.y * deg_per_px * float(LOOK.pitch)), deg_to_rad(-55.0), deg_to_rad(35.0))


## What makes the body face the crosshair: firing, aiming down a sight (or the held sniper
## scope), an item in hand or a throw on its way.
func acts_along_aim() -> bool:
	return firing or ads or _scope_hold or ready_item != "" or _item_held or _throwing


## The stick (or the auto sprint) moves the body.
func stick_moves() -> bool:
	return move_dir.length() > MOVE_FACE_MIN


## How the drawn body faces now (see BODY_TURN_RATE): "aim", "run" or "hold"; "" once eliminated
## (the fall plays where the body faced).
func facing_mode() -> String:
	if not alive:
		return ""
	if knocked or victory_cam or acts_along_aim() or (stick_moves() and _since_aim < FACE_RUN_DELAY):
		return "aim"
	return "run" if stick_moves() else "hold"


## Whether the body keeps its facing while the camera and the aim turn (standing still: the free
## look), on its feet or crouched / prone.
func body_holds() -> bool:
	return facing_mode() == "hold"


## The yaw off the aim the running body turns to: where the stick points, camera-relative (0 stick
## up, +PI/2 left, -PI/2 right, PI down).
func run_turn() -> float:
	return atan2(-move_dir.x, move_dir.y)


## The body faces the aim again at once (firing, aiming, an item in hand, a new round). Lying, it
## turns over to it at its own pace instead (Fighter._turn_prone: only as far as it fits), its chest
## and gun turned toward the aim as far as Fighter.PRONE_FIRE_CONE (it fires only within that).
func face_aim() -> void:
	body_turn = wrapf(prone_yaw - aim_yaw, -PI, PI) if prone and alive else 0.0
	_turn_aim = aim_yaw
	if alive:
		rotation.y = aim_yaw     # (an aim turned since the last tick: the body faces it now too)
	if model != null:
		model.rotation.y = body_turn
		if model.aim_mod:
			model.aim_mod.twist = prone_twist()
		if model.is_inside_tree():
			_set_model_aim()
			model.place_gun()    # (a shot this frame leaves from the muzzle on the crosshair)


## Each frame, the facing (facing_mode): holding, the aim's turn since the last frame goes into
## body_turn (the body stays, the camera goes round); otherwise body_turn goes to its goal, 0 (the
## crosshair) or run_turn() (where it runs), quickly but not at once. Relative to the aim, so a look
## drag turns a running body with the camera.
func _update_body_turn(delta: float) -> void:
	if _turn_aim == INF:
		_turn_aim = aim_yaw
	var d := wrapf(aim_yaw - _turn_aim, -PI, PI)
	_turn_aim = aim_yaw
	var mode := facing_mode()
	_since_aim = 0.0 if mode != "" and acts_along_aim() else _since_aim + delta
	if prone and alive:
		# Lying, the body faces the way it lies (Fighter._turn_prone turns it after the facing).
		body_turn = wrapf(prone_yaw - aim_yaw, -PI, PI)
	elif mode == "hold":
		body_turn = wrapf(body_turn - d, -PI, PI)
	elif mode != "":                 # (eliminated: the fall plays where the body faced, no turn)
		var goal := run_turn() if mode == "run" else 0.0
		var step := wrapf(goal - body_turn, -PI, PI) * (1.0 - exp(-BODY_TURN_RATE * delta))
		body_turn = wrapf(body_turn + clampf(step, -BODY_TURN_MAX * delta, BODY_TURN_MAX * delta), -PI, PI)
		if absf(wrapf(goal - body_turn, -PI, PI)) < 0.003:
			body_turn = goal
	if model != null:
		model.rotation.y = body_turn
		if model.aim_mod:
			# The held body looks where the camera looks (the head and a little of the chest),
			# up to HEAD_FOLLOW; with the camera round at its face it looks ahead again. Running it
			# looks where it runs.
			var want := clampf(-body_turn, -HEAD_FOLLOW, HEAD_FOLLOW) if mode == "hold" and absf(body_turn) < 1.9 else 0.0
			if prone and alive:
				want = prone_twist()      # lying: the chest toward the aim, as far as it turns (the gun with it)
			model.aim_mod.twist = lerpf(model.aim_mod.twist, want, 1.0 - exp(-6.0 * delta))


## Lying, the body turns over (at Fighter.PRONE_TURN_RATE, as far as it fits) to where it would face
## on its feet: the crosshair ("aim"), where it crawls ("run"), or it stays ("hold").
func _prone_goal_yaw() -> float:
	match facing_mode():
		"aim":
			return aim_yaw
		"run":
			return wrapf(aim_yaw + run_turn(), -PI, PI)
	return prone_yaw


## Letting go eases the camera back behind the shoulder.
func end_free_look() -> void:
	free_look = false


func is_free_looking() -> bool:
	return free_look or _free.length() > 0.02


## A look drag of rel pixels: 130 degrees per screen height at sensitivity 100 (x the zoom while
## aiming). A drag on the right fire button (from_fire_button) turns at Fire Button Drag percent of
## that; the head "stop" keeps its share of the screen in thumb travel at any sensitivity.
func add_look(rel: Vector2, from_fire_button := false) -> void:
	if not alive:
		return
	var vh := get_viewport().get_visible_rect().size.y
	var deg_per_px := look_deg_per_px()
	if not from_fire_button and _look_held and (_air_look or air_look_allowed()):
		# The run's free look: the camera goes round, the aim (the run) stays.
		_air_look = true
		_free_air = true
		_look_sprint = _look_sprint or sprinting
		var r := _stroke_rate(0, rel / maxf(vh, 1.0))
		_free.x -= deg_to_rad(rel.x * deg_per_px * r)
		_free.y = clampf(_free.y - deg_to_rad(rel.y * deg_per_px * float(LOOK.pitch) * r), deg_to_rad(-55.0), deg_to_rad(35.0))
		return
	if from_fire_button:
		deg_per_px *= maxf(float(Game.settings.sens_fire), 1.0) / 100.0
	# The rate follows the finger's distance from where it went down (LOOK.curve); the drag
	# regions on a target's column below have their own shares of the screen instead.
	var rate := _stroke_rate(1 if from_fire_button else 0, rel / maxf(vh, 1.0))
	var fx := rate
	if aim_zone != "" and _assist_active():
		fx = lerpf(1.0, float(ASSIST.friction), _assist_strength())
	var upward := assist_target != null and _assist_active() and rel.y < 0.0 and absf(rel.x) < absf(rel.y) * 2.0
	# A mostly upward drag on the target (a drag shot is never quite straight) keeps to its column.
	if upward and _on_column:
		fx *= float(ASSIST.drag_side)
	aim_yaw -= deg_to_rad(rel.x * deg_per_px * fx)
	# ... and one that starts beside it slides onto it: by the time the drag has covered the
	# neck share of the screen the crosshair is on the column, so the head stop catches it.
	var per := float(ASSIST.neck_drag) * deg_to_rad(deg_per_px * vh)
	var share := clampf(deg_to_rad(-rel.y * deg_per_px) / maxf(per, 1e-5), 0.0, 1.0) * clampf(_assist_strength(), 0.0, 1.0)
	if upward and not _on_column:
		aim_yaw += wrapf(_col_yaw - aim_yaw, -PI, PI) * share
		_on_column = absf(wrapf(_col_yaw - aim_yaw, -PI, PI)) <= _col_tol
	var pitch_per_px := deg_per_px * float(LOOK.pitch)
	var dy := -deg_to_rad(rel.y * pitch_per_px)
	if _on_column and assist_target != null and _assist_active():
		aim_pitch = _slowed_pitch(aim_pitch, dy, deg_to_rad(pitch_per_px * vh))
	else:
		aim_pitch += dy * rate
	aim_pitch = clampf(aim_pitch, deg_to_rad(PITCH_MIN), deg_to_rad(PITCH_MAX))
	# On the column the drag follows the body up to the head, which an aiming stance holds off to
	# one side of the chest (straight up from the chest would graze the side of the head).
	if upward and _on_column:
		aim_yaw += wrapf(_column_yaw(aim_pitch) - aim_yaw, -PI, PI) * share
	_v_drag += rel.y / maxf(vh, 1.0)
	_x_drag += absf(rel.x) / maxf(vh, 1.0)


## Aim yaw of the target's column at pitch p: the chest's up to the chest, turning to the head's
## over the neck.
func _column_yaw(p: float) -> float:
	var t := clampf((p - _chest_p) / maxf(_head_lo - _chest_p, 1e-4), 0.0, 1.0)
	return _col_yaw + wrapf(_head_yaw - _col_yaw, -PI, PI) * t


## Moves the pitch by dy (radians, + = up) through the target's regions. per_screen is the raw
## pitch one screen height of drag gives; each region takes its share of the screen in drag
## whatever the distance (scaled by the assist): the neck from where the crosshair rests on the
## body (the chest, lifted by what the thumb did not drag: _rest_lift) to the head band, the head
## band (the stop), the lip over it. The body below has the plain friction and free air is above
## the lip. Exact for any event size: one big touch event can't skip the head.
func _slowed_pitch(p: float, dy: float, per_screen: float) -> float:
	var k := clampf(_assist_strength(), 0.0, 1.0)
	if k <= 0.0:
		return p + dy
	var f_body := lerpf(1.0, float(ASSIST.friction), k)
	var edges := [minf(_chest_p + _rest_lift(), _head_lo - 1e-4), _head_lo, _head_hi, _lip_hi]
	var shares := [float(ASSIST.neck_drag), float(ASSIST.head_drag), float(ASSIST.lip_drag)]
	var f := [f_body, 1.0, 1.0, 1.0, 1.0]       # below the chest, the neck, the head band, the lip, above
	for i in 3:
		var budget := float(shares[i]) * k * per_screen
		f[i + 1] = clampf((float(edges[i + 1]) - float(edges[i])) / maxf(budget, 1e-6), 0.02, f_body if i < 2 else 1.0)
	var left := dy
	for step in 6:
		if absf(left) < 1e-7:
			break
		var probe := p + signf(left) * 1e-6
		var region := 0
		while region < 4 and probe > float(edges[region]):
			region += 1
		var fr: float = f[region]
		var edge := INF if left > 0.0 else -INF
		if left > 0.0 and region < 4:
			edge = float(edges[region])
		elif left < 0.0 and region > 0:
			edge = float(edges[region - 1])
		if is_inf(edge) or absf(left * fr) <= absf(edge - p):
			return p + left * fr
		left -= (edge - p) / fr
		p = edge
	return p


## How far over the chest (radians of aim) the crosshair rests: the gun's climb, and while firing the
## height the body hold keeps (_hold_f: where the thumb last stopped, or the top of the body after a
## drag headshot). The drag regions start there (_slowed_pitch), so from wherever the crosshair
## rests the head band takes the neck's share of the screen in thumb travel: a short flick in the
## middle of a burst stays on the body like one at the press, however near the climb has taken the
## crosshair to the head (each small flick moves it a little of the way that is left, and the hold
## takes it back to the top of the body). A slow or stepped drag still adds up (each pause holds
## the height it reached, and the next movement goes on from there).
func _rest_lift() -> float:
	var lift := deg_to_rad(maxf(recoil_pitch, 0.0))
	if firing:
		lift += maxf(_hold_f, 0.0) * maxf(_head_lo - _chest_p, 0.0)
	return lift


func _assist_strength() -> float:
	return float(ASSIST.strength) * float(weapon().def.get("assist", 1.0))


## Firing with the assist on a target, not dragged over its head (the thumb still or moving): the
## assist takes in most of the climb (_apply_recoil: also while the thumb drags, so the climb never
## carries a drag onto the head by itself), and the part of each kick that would stay in the aim
## (RECOIL_KEEP) goes into the hold instead, so a drag made while firing moves the aim by the
## thumb's travel alone.
func _assist_engaged() -> bool:
	return firing and assist_target != null and _anchor != "over" and _assist_active() and _assist_strength() > 0.0


## The highest the climb may take a held crosshair over the chest (radians of aim): SHOW_TOP_F of
## the way to the head band, and never so high that the gun's spread round it (the next shot's, as
## the camera sees it: _spread_scale) reaches more than SHOW_HEAD of the head band up. The spread
## is an angle while the head shrinks with the distance, so at range the line keeps lower (up
## close the shoulders limit it) and the spread finds the head now and then at any distance, never
## most of the time. 0 when the head band is not over the chest on screen (a prone or knocked
## body): the climb then never shows, and never pushes the line down either.
func _climb_top() -> float:
	var neck := maxf(_head_lo - _chest_p, 0.0)
	var reach := _head_lo + SHOW_HEAD * (_head_hi - _head_lo) - _chest_p - deg_to_rad(current_spread()) * _spread_scale
	return clampf(reach, 0.0, SHOW_TOP_F * neck)


## Bullets stay on a target the crosshair is locked on (the reference's bullet magnetism): the
## spread shrinks with the aim assist strength while the crosshair is on the body or head.
func current_spread() -> float:
	var s := super()
	var w := weapon()
	# On target (or held on it while the kick throws the camera about) the spray's growth counts
	# a quarter, so a held trigger keeps to the body.
	if (crosshair_on_target or (_on_column and (_anchor == "body" or _anchor == "head"))) and _assist_active():
		s = (s - w.bloom * 0.75) * lerpf(1.0, float(ASSIST.on_target_spread), _assist_strength())
	if int(w.def.pellets) == 1 and w.since_shot > 0.35:
		s *= 0.5                 # the first bullet after a pause goes where the crosshair is
	return s


## Lets go of FIRE without the release shooting (pause, end of the round): a held sniper scope
## closes instead of firing.
func cancel_input() -> void:
	if _scope_hold:
		_scope_hold = false
		ads = false
	firing = false
	_item_held = false


func set_firing(on: bool) -> void:
	if on:
		look_begin(true)        # FIRE's drag is a stroke of its own (LOOK)
	# A wall or grenade in hand: FIRE puts it down / throws it when it is let go (a hold aims it
	# first, the fire button's drag still turns the view).
	if ready_item != "" or _item_held:
		if on and alive:
			_item_held = true
		elif not on and _item_held:
			_item_held = false
			_use_ready_item()
		return
	if on and reviving != null and arena and arena.has_method("cancel_revive"):
		arena.cancel_revive(self)        # firing cancels a revive
	var was := firing
	firing = on and alive and not knocked
	if firing and not was:
		forget_aim_hold()        # a new press: the chest (or the head it is on) until the thumb drags
		_press_drag = _drag_head_left > 0.0      # (a flick just before the press: its first shot)
		var w := weapon()
		if not Weapons.is_melee(w.def) and not w.infinite() and w.ammo <= 0:
			Audio.play("dry_click", -6.0)        # (an empty magazine: the click, then the reload)
	# (a sniper waits too when its press fires from the hip; through the scope it fires at once)
	var hip_sniper := scope_type() == "sniper" and not ads and not bool(Game.settings.hold_fire_scope)
	if firing and not was and (scope_type() != "sniper" or hip_sniper) and not Weapons.is_melee(weapon().def):
		_shot_wait = 0.0
	elif not firing and was and _shot_wait >= 0.0:
		_shot_wait = -1.0
		_fire_once()          # a quick tap still fires
	if firing and healing:
		cancel_heal()
	if firing:
		sprinting = false
		if _free_air:
			# The run's free look: the aim turns to where the camera's crosshair is (the view stays).
			aim_yaw += _free.x
			aim_pitch = clampf(aim_pitch + _free.y, deg_to_rad(PITCH_MIN), deg_to_rad(PITCH_MAX))
			_air_look = false
			_free_air = false
			_look_sprint = false
		free_look = false        # shots go where you aim: the camera snaps back first
		_free = Vector2.ZERO
		face_aim()               # (and a body turned away, standing or running, faces the crosshair at once)
	# Snipers: holding FIRE scopes in, releasing shoots (setting "hold fire to scope").
	if scope_type() == "sniper" and Game.settings.hold_fire_scope:
		if firing and not was and not ads:
			ads = true
			_scope_hold = true
			firing = false
		elif not on and _scope_hold:
			_scope_hold = false
			_fire_once()
			ads = false


func _fire_once() -> void:
	if weapon().can_fire():
		_try_fire()


func toggle_ads() -> void:
	if not alive or healing or knocked or ready_item != "" or Weapons.is_melee(weapon().def):
		return
	ads = not ads
	sprinting = false
	_scope_hold = false
	face_aim()
	Audio.play("ui_select", -10.0)


func do_jump() -> void:
	want_jump = not knocked


## Crouch button: toggles stand <-> crouch (from prone it goes to crouch), like the reference mode.
## False when the body has no room for the new stance (Fighter.set_stance): the HUD says so.
func toggle_crouch() -> bool:
	return _stance_or_no_room(Stance.STAND if stance == Stance.CROUCH else Stance.CROUCH)


func toggle_prone() -> bool:
	return _stance_or_no_room(Stance.STAND if stance == Stance.PRONE else Stance.PRONE)


func _stance_or_no_room(s: Stance) -> bool:
	return set_stance(s) or not alive or knocked


## Sprint on or off (the HUD asks every frame while the stick is pushed past the ring): never
## while aiming, healing or firing, so firing keeps its slowdown; it comes back once FIRE is let go.
func set_sprint(on: bool) -> void:
	sprinting = on and stance == Stance.STAND and not ads and not healing and not firing


func do_reload() -> void:
	put_away_item()
	start_reload()


func select_weapon(i: int) -> void:
	put_away_item()
	switch_weapon(i)
	ads = false


func use_medkit() -> void:
	put_away_item()
	if healing:
		cancel_heal()
	else:
		start_heal()


## The wall and grenade buttons take the item in hand (like the reference mode: nothing is
## thrown yet, a preview shows where it goes); FIRE then uses it, the same button again or a
## weapon puts it away.
## WALL. With QUICK WALL on (setting wall_quick, the default) one tap places the shield wall at
## once where the ghost would show it (ahead along the aim, wall_distance()) and the gun stays in
## hand; off, the tap readies it and FIRE places it. Online both send the same "wall" event.
func use_shield() -> void:
	if bool(Game.settings.get("wall_quick", true)) and ready_item != "wall":
		quick_wall()
		return
	_take_item("wall")


## QUICK WALL: places a wall now (one charge). False when it could not (none left, out, busy).
func quick_wall() -> bool:
	if not alive or hold_fire or knocked or reviving != null or shields <= 0:
		return false
	if ready_item != "":
		put_away_item()
	if healing:
		cancel_heal()
	var f := aim_forward()
	if not deploy_shield(Vector3(f.x, 0.0, f.z), wall_distance()):
		return false
	face_aim()                      # (the toss goes where the wall stands, ahead along the aim)
	_since_aim = 0.0
	if model:
		model.play_throw()          # the toss; the foam sets at once
	Game.mark("player wall")
	return true


func use_grenade() -> void:
	_take_item("grenade")


func _take_item(item: String) -> void:
	if ready_item == item:
		put_away_item()
		return
	if not alive or hold_fire or knocked or reviving != null or _item_count(item) <= 0 or (item == "grenade" and _throwing):
		return
	if healing:
		cancel_heal()
	ready_item = item
	face_aim()
	_item_held = false
	firing = false
	_shot_wait = -1.0
	_scope_hold = false
	ads = false
	sprinting = false
	Audio.play("ui_select", -10.0)


func put_away_item() -> void:
	ready_item = ""
	_item_held = false
	if _wall_ghost:
		_wall_ghost.visible = false


func _item_count(item: String) -> int:
	return shields if item == "wall" else grenades


func _use_ready_item() -> void:
	var item := ready_item
	put_away_item()
	if not alive:
		return
	match item:
		"wall":
			var f := aim_forward()
			if deploy_shield(Vector3(f.x, 0.0, f.z), wall_distance()):
				model.play_throw()          # the toss; the foam sets at once
				Game.mark("player wall")
		"grenade":
			if throw_grenade():
				Game.mark("player grenade")


## How far ahead the wall in hand goes: nearer looking down, farther looking up.
func wall_distance() -> float:
	return clampf(2.2 + rad_to_deg(aim_pitch) * 0.05, 1.2, 3.4)


## The path a grenade thrown now would fly until it first lands (for the HUD's arc); the last
## point is where it lands.
func grenade_arc() -> PackedVector3Array:
	var pts := PackedVector3Array()
	var launch := grenade_launch()
	var p: Vector3 = launch[0]
	var v: Vector3 = launch[1]
	var g := Vector3.DOWN * float(ProjectSettings.get_setting("physics/3d/default_gravity", 9.8))
	var damp := float(ProjectSettings.get_setting("physics/3d/default_linear_damp", 0.1))
	var dt := 1.0 / 30.0
	var space := get_world_3d().direct_space_state
	pts.append(p)
	arc_normal = Vector3.UP
	for i in 90:
		v = (v + g * dt) * maxf(1.0 - damp * dt, 0.0)
		var q := PhysicsRayQueryParameters3D.create(p, p + v * dt, LAYER_WORLD | LAYER_SHIELD)
		var res := space.intersect_ray(q)
		if not res.is_empty():
			pts.append(res.position)
			arc_normal = res.normal
			break
		p += v * dt
		pts.append(p)
	return pts


func _update_item_preview() -> void:
	if ready_item != "" and (not alive or hold_fire or _item_count(ready_item) <= 0):
		put_away_item()
	var want_ghost := ready_item == "wall"
	if want_ghost and _wall_ghost == null:
		_wall_ghost = MeshInstance3D.new()
		_wall_ghost.mesh = ShieldWall.wall_mesh()
		_wall_ghost.material_override = ShieldWall.ghost_material()
		_wall_ghost.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		_wall_ghost.layers = CharacterModel.LAYER_ACTORS
		_wall_ghost.top_level = true
		add_child(_wall_ghost)
	if _wall_ghost == null:
		return
	var spot := shield_spot(aim_forward(), wall_distance()) if want_ghost else []
	_wall_ghost.visible = not spot.is_empty()
	if not spot.is_empty():
		var pos: Vector3 = spot[0]
		var fwd: Vector3 = spot[1]
		_wall_ghost.global_transform = Transform3D(Basis.looking_at(fwd, Vector3.UP), pos)


# ---------------------------------------------------------------- tick

func _think(delta: float) -> void:
	_keyboard_fallback()
	if move_dir.length() > 0.5:
		Game.mark("player moved")
	# Vertical drag: the thumb's net travel since the press decides whether it has dragged (a
	# resting thumb's jitter stays inside the deadband; a slow or uneven drag adds up all the
	# same); any quick movement delays the first shot.
	var up := -_v_drag
	var side := _x_drag
	_v_travel -= _v_drag
	_v_moved = _v_drag != 0.0
	_since_v_move = 0.0 if absf(_v_drag) > 0.004 else _since_v_move + delta
	_v_drag = 0.0
	_x_drag = 0.0
	_update_aim_assist(delta)
	_update_drag_head(up, side, delta)
	if firing and _shot_wait >= 0.0:
		# The first shot leaves when the drag that began with the press stops (or never came);
		# manual aim (Aim precision) fires it at once.
		_shot_wait += delta
		_press_drag = _press_drag or _drag_head_left > 0.0
		# just beside a target: the pull puts the crosshair on it first (at most DRAG_SHOT_WINDOW)
		var settling := assist_target != null and aim_zone == "" and not _on_column and _shot_wait < DRAG_SHOT_WINDOW
		if not _assist_active() or ((_shot_wait >= DRAG_SHOT_WINDOW or (_shot_wait >= DRAG_SHOT_START and _since_v_move >= 0.03)) and not settling):
			_shot_wait = -1.0
			_try_fire()
	elif firing:
		_try_fire()
	elif not weapon().infinite() and weapon().ammo <= 0 and not weapon().reloading:
		start_reload()


func _keyboard_fallback() -> void:
	if OS.has_feature("mobile"):
		return
	var k := Vector2.ZERO
	if Input.is_key_pressed(KEY_W):
		k.y += 1
	if Input.is_key_pressed(KEY_S):
		k.y -= 1
	if Input.is_key_pressed(KEY_A):
		k.x -= 1
	if Input.is_key_pressed(KEY_D):
		k.x += 1
	if k != Vector2.ZERO:
		move_dir = k.normalized()
		sprinting = Input.is_key_pressed(KEY_SHIFT)


func _try_fire() -> void:
	var w := weapon()
	if w.reloading or w.cooldown > 0.0 or stance_lock > 0.0:
		return
	if not w.infinite() and w.ammo <= 0:
		start_reload()
		return
	if not prone_faces_aim():
		return                 # lying turned away: the body turns over to the aim first (a drag waits)
	_sync_aim_rig()
	var ray := _shot_ray()
	var start: Vector3 = ray[0]
	var fwd := _magnet_dir(start, ray[1])
	var head_dir := _drag_head_dir(start)
	_press_drag = false
	if head_dir != Vector3.ZERO:
		# A drag headshot: a bullet goes to the head, a shotgun's centre pellets do (focus_*).
		var pellets := int(w.def.pellets)
		focus_dir = head_dir
		focus_pellets = 1 if pellets <= 1 else maxi(1, roundi(pellets * DRAG_HEAD_PELLETS))
		focus_spread = DRAG_HEAD_SPREAD
		if pellets <= 1:
			fwd = head_dir
	if perform_shot(start, fwd):
		if head_dir != Vector3.ZERO:
			drag_shots += 1
			_drag_head_left = 0.0          # one per flick: the next bullets are the body hold's
			_flick_spent = true
		Game.mark("player fired")
		if net_local and arena and arena.has_method("net_shot_by"):
			arena.net_shot_by(self, start, fwd)
		elif arena and arena.has_method("net_shot"):
			arena.net_shot(start, fwd)
		_apply_recoil(w)
		if scope_type() == "sniper" and ads and not _scope_hold:
			ads = false        # bolt action: the scope drops after each shot


func _apply_recoil(w: WeaponState) -> void:
	var d := w.def
	var k := 1.0
	if ads:
		k *= 0.8
	if crouching:
		k *= 0.75
	elif prone:
		k *= 0.6
	var ramp := 1.0 + float(d.recoil_ramp) * minf(w.burst, 14)
	var kick := float(d.recoil_v) * ramp * k
	_punch = minf(_punch + kick, 8.0)
	# The climb; the assist on a target (the thumb still or dragging) takes in all but recoil_show of
	# it, and on the body (not while a drag headshot holds the head) never more than up to the top
	# (_climb_top) over the hold.
	var climb := kick * CLIMB_SHARE
	var side := rng.randf_range(-float(d.recoil_h), float(d.recoil_h)) * k
	var held := _assist_engaged()
	if held:
		climb *= float(ASSIST.recoil_show)
		side *= float(ASSIST.recoil_show)
	recoil_pitch += climb
	recoil_yaw += side
	if held and _anchor != "head":
		var neck := maxf(_head_lo - _chest_p, 0.0)
		recoil_pitch = minf(recoil_pitch, rad_to_deg(maxf(_climb_top() - maxf(_hold_f, 0.0) * neck, 0.0)))
	if not held:
		aim_pitch = clampf(aim_pitch + deg_to_rad(kick * RECOIL_KEEP), deg_to_rad(PITCH_MIN), deg_to_rad(PITCH_MAX))
	shake = minf(shake + (0.35 if int(d.pellets) > 1 else 0.1), 0.7)
	if int(d.pellets) > 1 or String(d["class"]) == "SNIPER":
		Game.vibrate(25, "shooting")


## Yaw/pitch (radians) the aim needs so the camera's crosshair (including recoil) points at p.
func _aim_angles_for(p: Vector3) -> Vector2:
	var d := (p - camera.global_position).normalized()
	return Vector2(atan2(-d.x, -d.z) - deg_to_rad(recoil_yaw), asin(clampf(d.y, -1.0, 1.0)) - deg_to_rad(recoil_pitch))


## Point of the segment a..b closest to the line from o along dir.
static func _closest_on_segment(o: Vector3, dir: Vector3, a: Vector3, b: Vector3) -> Vector3:
	var seg := b - a
	var w := a - o
	var aa := seg.dot(seg)
	var ab := seg.dot(dir)
	var cc := dir.dot(dir)
	var d := seg.dot(w)
	var e := dir.dot(w)
	var den := aa * cc - ab * ab
	var t := clampf((ab * e - cc * d) / den, 0.0, 1.0) if absf(den) > 1e-6 else 0.0
	return a + seg * t


## Angular distance (radians) between the crosshair ray and the target's body, a capsule from
## the feet to the top of the head with the body's half width. 0 = the crosshair is on them.
func _body_miss_angle(f: Fighter) -> float:
	var xf := camera.global_transform
	var o := xf.origin
	var dir := -xf.basis.z
	# Head top to the feet (behind the body when prone).
	var top := f.head_position() + f.model.head_up() * 0.12
	var bottom := (f.model.bone_position("foot_l") + f.model.bone_position("foot_r")) * 0.5 + Vector3.UP * 0.08
	var p := _closest_on_segment(o, dir, bottom, top)
	var dist := o.distance_to(p)
	var ang := dir.angle_to((p - o) / maxf(dist, 0.01))
	var radius := atan(0.32 / maxf(dist, 0.5))
	return maxf(ang - radius, 0.0)


## The line a shot leaves along before spread: the crosshair's ray from level with the eyes.
func _shot_ray() -> Array:
	var xf := camera.global_transform
	var fwd := -xf.basis.z
	return [xf.origin + fwd * maxf((eye_position() - xf.origin).dot(fwd), 0.0), fwd]


## True when that line meets f before any cover, within the gun's reach.
func _crosshair_meets(f: Fighter) -> bool:
	var ray := _shot_ray()
	var res := trace(ray[0], ray[1], float(weapon().def.range) * 1.6)
	return not res.is_empty() and owner_of(res.collider) == f


## The reference's bullet magnetism: a shot fired while the crosshair is red goes into the torso
## (within MAGNET_KEEP of its line, the pelvis to between the shoulders, on the side the crosshair
## is); on the head it goes where the crosshair is (a headshot needs the head). The line ends a
## head's height under the head's zone (up to the neck it bent shots from beside the head into it).
## Spread and cover still apply; the sniper scope gets none.
const MAGNET_KEEP := 0.1
func _magnet_dir(start: Vector3, fwd: Vector3) -> Vector3:
	var f := _red_target
	if f == null or not f.alive or not _assist_active() or is_scoped() or _zone_on(f) == "head":
		return fwd
	var top := (f.model.bone_position("upperarm_l") + f.model.bone_position("upperarm_r")) * 0.5
	var a := _closest_on_segment(start, fwd, f.model.bone_position("pelvis"), top)
	var off := start + fwd * maxf((a - start).dot(fwd), 0.0) - a       # the crosshair's ray beside it
	if off.length() <= MAGNET_KEEP:
		return fwd
	return (a + off.normalized() * MAGNET_KEEP - start).normalized()


## The camera turns with the aim in _process; physics (shots, the assist) first turns it to the
## aim of this very moment, so a drag that ended since the last frame still counts.
func _sync_aim_rig() -> void:
	if yaw_node == null or victory_cam or not alive:
		return
	yaw_node.rotation.y = aim_yaw + _free.x + deg_to_rad(recoil_yaw)
	pitch_node.rotation.x = clampf(aim_pitch + _free.y, deg_to_rad(PITCH_MIN), deg_to_rad(PITCH_MAX)) + deg_to_rad(recoil_pitch)


func _update_aim_assist(delta: float) -> void:
	_sync_aim_rig()
	assist_target = null
	crosshair_on_target = false
	_red_target = null
	aim_zone = ""
	_on_column = false
	if arena == null or camera == null:
		return
	var xf := camera.global_transform
	var scoped := is_scoped()
	var max_range := float(ASSIST.range_scope if scoped else ASSIST.range_hip)
	var best_score := INF
	var best_miss := PI
	for f: Fighter in arena.fighters:
		if f == self or not f.alive or ally_of(f):
			continue                     # (teammates: no assist, no red crosshair, no magnet)
		var chest := f.chest_position()
		var dist := xf.origin.distance_to(chest)
		var miss := _body_miss_angle(f)
		var zone := _zone_on(f)
		# The red crosshair: on them or just beside them (the on-target margin) in the gun's reach
		# and in sight, at any range; a shot fired then goes to them (_magnet_dir). The assist works
		# only inside max_range.
		if zone != "" and dist <= float(weapon().def.range) * 1.6 and (can_see(chest) or can_see(f.head_position())):
			crosshair_on_target = true
			_red_target = f
		if dist > max_range:
			continue
		var cone := deg_to_rad(float(ASSIST.cone_scope_deg if scoped else ASSIST.cone_deg))
		if not scoped:
			cone *= clampf(10.0 / maxf(dist, 1.0), 0.6, 3.0)
		if miss > cone or not (can_see(chest) or can_see(f.head_position())):
			continue
		if miss < best_score:
			best_score = miss
			best_miss = miss
			assist_target = f
			aim_zone = zone      # the aim works the same at any range; the red crosshair only in range
	if assist_target == null:
		_track_target = null
		_anchor = ""
		return
	if not _assist_active():
		_track_target = null
		_anchor = ""
		return
	var strength := _assist_strength()
	var head := assist_target.head_position()
	var band := float(ASSIST.head_band)
	var chest_aim := _aim_angles_for(assist_target.chest_position())
	_chest_p = chest_aim.y
	_head_lo = _aim_angles_for(head - Vector3.UP * band).y
	_head_hi = _aim_angles_for(head + Vector3.UP * band).y
	_lip_hi = _aim_angles_for(head + Vector3.UP * (band + float(ASSIST.lip))).y
	var d := xf.origin.distance_to(head)
	# (the shots start level with the eyes on the crosshair's ray, _shot_ray: nearer the target than
	# the camera, so their spread looks this much smaller from the camera)
	_spread_scale = clampf(1.0 - maxf((eye_position() - xf.origin).dot(-xf.basis.z), 0.0) / maxf(d, 0.5), 0.0, 1.0)
	_col_yaw = chest_aim.x
	_head_yaw = _aim_angles_for(head).x
	_col_tol = atan(0.35 / maxf(d, 0.5)) + deg_to_rad(float(ASSIST.bubble_deg) + 1.5)
	_on_column = absf(wrapf(_col_yaw - aim_yaw, -PI, PI)) <= _col_tol
	var on_body := best_miss <= deg_to_rad(float(ASSIST.track_deg))
	# Tracking: follow the target's angular motion while on (or right next to) them.
	var chest_dir := (assist_target.chest_position() - xf.origin).normalized()
	if _track_target == assist_target and on_body:
		var prev := Vector2(atan2(-_track_dir.x, -_track_dir.z), asin(clampf(_track_dir.y, -1.0, 1.0)))
		var now := Vector2(atan2(-chest_dir.x, -chest_dir.z), asin(clampf(chest_dir.y, -1.0, 1.0)))
		var k := clampf(float(ASSIST.track) * strength, 0.0, 1.0)
		aim_yaw += wrapf(now.x - prev.x, -PI, PI) * k
		aim_pitch += (now.y - prev.y) * k
	if _track_target != assist_target:
		_anchor = ""
	_track_target = assist_target
	_track_dir = chest_dir
	# The drag decides what firing holds, where the aim is whenever the thumb is still: the head
	# with the crosshair on it or on the target's column up to the lip's top (a short overshoot is
	# pulled back down); over the lip nothing (no pull down onto the head); anything else the body
	# at the height where it is (from the feet up; beside the head too). A plain press holds the
	# chest. The choice stays until the thumb moves again, so a gun's kick throwing the camera off
	# for a moment can't switch it; and a slow or uneven drag keeps every bit of height it gains
	# (each pause holds where it is, not the chest). The head is no lasting lock: it is held only
	# while a drag headshot is armed (DRAG_HEAD_*); without one, a crosshair put on the head is
	# left where it is up to the press's first shot, and after that (or once the drag headshot is
	# over) firing holds the top of the body (HEAD_AFTER_F).
	var dragged := absf(_v_travel) > float(ASSIST.drag_dead)
	var neck := maxf(_head_lo - _chest_p, 1e-4)
	if _v_moved and dragged:                              # the thumb is moving: undecided
		_anchor = ""
	elif _anchor == "":
		if aim_zone == "head" or (_on_column and aim_pitch >= _head_lo and aim_pitch <= _lip_hi):
			_anchor = "head"
		elif aim_pitch > _head_hi and (dragged or _on_column):
			_anchor = "over"
		else:
			_anchor = "body"
			# (the aim's own height, without the gun's climb: the hold lets the climb show on top of
			# it, so a slow thumb's many pauses never stack the climb into the hold)
			_hold_f = clampf((aim_pitch - _chest_p - deg_to_rad(recoil_pitch)) / neck, HOLD_F_MIN, HEAD_AFTER_F) if dragged else 0.0
	var drag_live := _drag_head_left > 0.0 or _press_drag
	if _anchor == "head" and firing and not drag_live and _shot_wait < 0.0:
		_anchor = "body"
		_hold_f = HEAD_AFTER_F
	# A thumb that stopped on the body (a small flick in the middle of a burst too) has the climb
	# over the top taken off at once, not at the next shot (_apply_recoil): that shot leaves from
	# the top of the body, not from where the flick took the crosshair with the climb still on it.
	if _anchor == "body" and _assist_engaged():
		var over := recoil_pitch - rad_to_deg(maxf(_climb_top() - maxf(_hold_f, 0.0) * maxf(_head_lo - _chest_p, 0.0), 0.0))
		if over > 0.0:
			recoil_pitch -= over
			var dr := deg_to_rad(over)            # (the aim's angles for the target: the camera's less the climb)
			_chest_p += dr
			_head_lo += dr
			_head_hi += dr
			_lip_hi += dr
	# Pull while firing: sideways onto the body always; the height only while the thumb is still,
	# onto what it chose (the head while the drag headshot lasts, or the body at the height it
	# left, with the climb the hold lets show: _apply_recoil) against the recoil; never down from
	# over the head.
	if firing and strength > 0.0:
		var want := _aim_angles_for(head)
		if _anchor != "head":
			want = Vector2(chest_aim.x + deg_to_rad(recoil_yaw), _chest_p + _hold_f * neck + deg_to_rad(recoil_pitch))
		var err := Vector2(wrapf(want.x - aim_yaw, -PI, PI), want.y - aim_pitch)
		if _anchor == "" or _anchor == "over" or (_anchor == "head" and not drag_live):
			err.y = 0.0
		var rate := float(ASSIST.pull_rate) * strength
		var cap := deg_to_rad(float(ASSIST.pull_max_deg)) * strength * delta
		var step := err * (1.0 - exp(-rate * delta))
		aim_yaw += clampf(step.x, -cap, cap)
		aim_pitch += clampf(step.y, -cap, cap)


## Each tick after the assist (DRAG_HEAD_*): `up` and `side` are this tick's thumb movement (screen
## heights; up and sideways). A quick, mostly upward movement with the crosshair on the target's
## body, head or lip arms the drag headshot for DRAG_HEAD_WINDOW s; otherwise it runs out. A
## movement whose drag headshot was fired (_flick_spent) arms nothing more until it ends.
func _update_drag_head(up: float, side: float, delta: float) -> void:
	_since_up = 0.0 if up > 1e-5 else _since_up + delta
	if up > 1e-5:
		_up_run += up
	elif up < -float(ASSIST.drag_dead) * 0.5 or _since_up > 0.1:
		_up_run = 0.0                  # (the thumb went down, or stopped: the next flick starts afresh)
		_flick_spent = false
	_drag_head_left = maxf(_drag_head_left - delta, 0.0)
	if _drag_target != null and (_drag_target != assist_target or not _drag_target.alive):
		_drag_head_left = 0.0
	if _flick_spent or up / maxf(delta, 1e-4) < DRAG_HEAD_SPEED or side > up * 2.0 \
			or _up_run < DRAG_HEAD_MIN * clampf(_assist_strength(), 0.0, 1.0):
		return
	if assist_target == null or not _assist_active() or is_scoped() or Weapons.is_melee(weapon().def):
		return
	if aim_pitch > _lip_hi or not (aim_zone != "" or _on_column):
		return
	_drag_head_left = DRAG_HEAD_WINDOW
	_drag_target = assist_target


## A drag headshot's line from `start` to the head of the target it is armed for, if the shot
## fired now gets one (armed, or the press's first shot was; the crosshair level with the
## target's column, from DRAG_HEAD_REACH under the head band to the lip's top); else ZERO.
func _drag_head_dir(start: Vector3) -> Vector3:
	if not (_drag_head_left > 0.0 or _press_drag) or _drag_target == null or _drag_target != assist_target:
		return Vector3.ZERO
	if not _drag_target.alive or not _assist_active() or is_scoped() or Weapons.is_melee(weapon().def):
		return Vector3.ZERO
	var head := _drag_target.head_position()
	var lo := maxf(_aim_angles_for(head - Vector3.UP * (float(ASSIST.head_band) + DRAG_HEAD_REACH)).y, minf(_chest_p, _head_lo))
	var side_tol := atan((float(ASSIST.head_band) + 0.15) / maxf(camera.global_position.distance_to(head), 0.5)) + deg_to_rad(1.0)
	var side_ok := aim_zone == "head" or absf(wrapf(_column_yaw(aim_pitch) - aim_yaw, -PI, PI)) <= side_tol
	if aim_pitch < lo or aim_pitch > _lip_hi or not side_ok or not can_see(head):
		return Vector3.ZERO
	return (head - start).normalized()


## Where the crosshair is on f: "head" (within the head band), "" over the head or off them,
## "body" anywhere else on them (with the on-target margin).
func _zone_on(f: Fighter) -> String:
	var xf := camera.global_transform
	var dir := -xf.basis.z
	var band := float(ASSIST.head_band)
	var to_head := f.head_position() - xf.origin
	var hd := to_head.length()
	if dir.angle_to(to_head / maxf(hd, 0.01)) <= atan(band / maxf(hd, 0.3)):
		return "head"
	var top := (f.head_position() + Vector3.UP * band - xf.origin).normalized()
	if dir.y > top.y and dir.angle_to(to_head / maxf(hd, 0.01)) < deg_to_rad(25.0):
		return ""
	return "body" if _body_miss_angle(f) <= deg_to_rad(float(ASSIST.bubble_deg)) else ""


## The body moves in physics ticks (60 a second). The tick's start and end are kept, so frames in
## between (90 or 120 FPS) draw the camera and the own model where the body is at that moment, not
## where the last tick left it (which held still for a frame and then jumped: judder at 90 FPS).
func _physics_process(delta: float) -> void:
	_tick_from = global_position
	super(delta)
	_tick_to = global_position


## Where the body is drawn this frame: at more frames than ticks a second, between the last tick's
## start and end; else (and when it was moved outside a tick: a new round's spawn) where it is.
## Plus the offset a stance change's nudge for room left, easing out (Fighter._ease_off).
func drawn_position() -> Vector3:
	if Engine.max_fps <= Engine.physics_ticks_per_second or _tick_to != global_position or _tick_from == Vector3.INF:
		return global_position + _ease_off
	return _tick_from.lerp(_tick_to, clampf(Engine.get_physics_interpolation_fraction(), 0.0, 1.0)) + _ease_off


## A nudge for room within a tick: the tick's start goes with it (the drawn body is eased over by
## _ease_off, not drawn there twice).
func _nudged(by: Vector3) -> void:
	if _tick_from != Vector3.INF:
		_tick_from += by


func _process(delta: float) -> void:
	if alive:
		# The body faces the aim on every frame, not only at the physics tick (Fighter sets it
		# there too): body_turn below is taken against this frame's aim, so at 90 / 120 FPS a
		# frame without a tick drew the held body one frame's drag off (a wobble while the camera
		# went round it) and the turning body stepped at the ticks.
		rotation.y = aim_yaw
	if model != null:
		model.position = global_basis.inverse() * (drawn_position() - global_position)
	super._process(delta)
	if rig == null:
		return
	_update_body_turn(delta)
	_update_item_preview()
	var w := weapon()
	var rec := 1.0 - exp(-(CLIMB_EASE if w.since_shot < CLIMB_GAP else CLIMB_RECOVER) * delta)
	recoil_pitch = lerpf(recoil_pitch, 0.0, rec)
	recoil_yaw = lerpf(recoil_yaw, 0.0, rec)
	_punch = lerpf(_punch, 0.0, 1.0 - exp(-PUNCH_RECOVER * delta))
	shake = maxf(shake - delta * 2.5, 0.0)
	var target_y := eye_height() + 0.02 if alive else 0.6
	_spectate_wait = maxf(_spectate_wait - delta, 0.0)
	var watch := spectating_now()
	if watch:
		target_y = watch.eye_height() + 0.02
	# The view goes to the player watched in one cut (the reference's spectate, no sweep across the
	# map), then follows them smoothly.
	var cut := watch != null and watch != _watched
	_watched = watch
	_cam_y = target_y if cut else lerpf(_cam_y, target_y, 1.0 - exp(-10.0 * delta))
	if watch:
		var to := watch.global_position + Vector3.UP * _cam_y
		rig.global_position = to if cut else rig.global_position.lerp(to, 1.0 - exp(-8.0 * delta))
	else:
		rig.global_position = drawn_position() + Vector3.UP * _cam_y
	var sx := (randf() - 0.5) * shake * 0.6
	var sy := (randf() - 0.5) * shake * 0.6
	if victory_cam:
		pass                         # (the view stays as it was at the last kill)
	elif not alive:
		# Look down at the body (eliminated), then follow the player watched (cut to them).
		var want_yaw := aim_yaw
		var want_pitch := deg_to_rad(-38.0)
		var k := 1.0 - exp(-2.5 * delta)
		if watch:
			want_yaw = watch.aim_yaw
			want_pitch = clampf(watch.aim_pitch * 0.6, deg_to_rad(-25.0), deg_to_rad(15.0)) - deg_to_rad(6.0)
			k = 1.0 if cut else 1.0 - exp(-6.0 * delta)
		yaw_node.rotation.y = lerp_angle(yaw_node.rotation.y, want_yaw, k)
		pitch_node.rotation.x = lerpf(pitch_node.rotation.x, want_pitch, k)
	else:
		if _air_look:
			# A sprint's free look lasts while the sprint does (a jump's until the finger is up).
			if sprinting:
				_look_sprint = true
			elif _look_sprint:
				_air_look = false
				_look_sprint = false
		if not free_look and not _air_look:
			_free = Vector2(wrapf(_free.x, -PI, PI), _free.y).lerp(Vector2.ZERO, 1.0 - exp(-(AIR_LOOK_RETURN if _free_air else 12.0) * delta))
			if _free_air and _free.length() < 0.005:
				_free = Vector2.ZERO
				_free_air = false
		yaw_node.rotation.y = aim_yaw + _free.x + deg_to_rad(recoil_yaw + sx)
		pitch_node.rotation.x = clampf(aim_pitch + _free.y, deg_to_rad(PITCH_MIN), deg_to_rad(PITCH_MAX)) + deg_to_rad(recoil_pitch + sy + _punch)
	var scoped := is_scoped()
	var dist := ADS_DIST if ads else CAM_DIST
	if scoped:
		dist = 0.05                  # the scope view is first person
	elif prone:
		dist *= 0.9
	if not alive:
		dist = CAM_DIST if watch else 4.5
	spring.spring_length = dist if cut else lerpf(spring.spring_length, dist, 1.0 - exp(-(30.0 if scoped else 12.0) * delta))
	var fov_target := float(w.def.ads_fov) if ads else FOV_HIP
	_fov = lerpf(_fov, fov_target, 1.0 - exp(-14.0 * delta))
	camera.fov = _fov
	var pivot := Vector3.ZERO if scoped else (Vector3(0.42, CAM_RAISE * 0.5, 0) if ads else Vector3(CAM_SHOULDER, CAM_RAISE, 0))
	# Keep the step to the pivot out of walls (the right side against a container, a low roof):
	# the spring arm only guards the line behind the pivot, not the step to it.
	var walled := false
	if pivot != Vector3.ZERO:
		var safe := _sweep(pitch_node.global_position, pitch_node.global_basis * pivot)
		if safe < 1.0:
			pivot *= safe
			walled = true
	if walled and pivot.length() < spring.position.length():
		spring.position = pivot             # pull in at once, ease back out
	else:
		spring.position = spring.position.lerp(pivot, 1.0 - exp(-(30.0 if scoped else 12.0) * delta))
	_update_fade(scoped)


## How far (0..1) a sphere the camera's size gets along `motion` from `from` before it would touch
## the map or a deployed wall (1: all the way).
func _sweep(from: Vector3, motion: Vector3) -> float:
	if _cam_query == null:
		_cam_query = PhysicsShapeQueryParameters3D.new()
		var sph := SphereShape3D.new()
		sph.radius = CAM_RADIUS
		_cam_query.shape = sph
		_cam_query.collision_mask = CAM_MASK
		_cam_query.exclude = [get_rid()]
	_cam_query.transform = Transform3D(Basis.IDENTITY, from)
	_cam_query.motion = motion
	var r := get_world_3d().direct_space_state.cast_motion(_cam_query)
	return r[0] if r.size() == 2 else 1.0


## The own model: hidden in the scope (a first-person view: head, hair and gun would fill it) and
## with the camera pushed to the head (a wall behind and beside it); see-through while the camera
## is close, or while the body would cover what the crosshair is on (the right side against a
## container pulls the camera in behind the head).
func _update_fade(scoped := false) -> void:
	var own_view := alive                # (dead: the camera is on the fall, then on the player watched)
	var cam := camera.global_position
	var head := head_position()
	_hidden_close = own_view and cam.distance_to(head) < (HEAD_CLEAR + (0.05 if _hidden_close else 0.0))
	var gone := scoped or _hidden_close
	if model.visible == gone:
		model.visible = not gone
	var close := own_view and not gone and (cam.distance_to(head) < FADE_DIST or covers_crosshair(COVER_GAP + (0.06 if _faded else 0.0)))
	if close == _faded:
		return
	_faded = close
	for mi in model.find_children("*", "MeshInstance3D", true, false):
		(mi as MeshInstance3D).transparency = 0.75 if close else 0.0


## True when the own body (any hit zone: head, torso, arms, legs) or the gun in hand comes within
## `gap` m of the crosshair's ray between the camera and a little past the body: it would hide
## what the crosshair is on.
func covers_crosshair(gap := COVER_GAP) -> bool:
	var xf := camera.global_transform
	var from := xf.origin
	var to := from - xf.basis.z * (from.distance_to(head_position()) + 1.2)
	for hb: Area3D in hitboxes:
		var cs := hb.get_child(0) as CollisionShape3D
		var c := hb.global_position
		var a := c
		var b := c
		var r := 0.0
		if cs.shape is SphereShape3D:
			r = (cs.shape as SphereShape3D).radius
		elif cs.shape is CapsuleShape3D:
			var cap := cs.shape as CapsuleShape3D
			r = cap.radius
			var half := hb.global_basis.y.normalized() * maxf(cap.height * 0.5 - r, 0.0)
			a = c - half
			b = c + half
		var pts := Geometry3D.get_closest_points_between_segments(from, to, a, b)
		if pts[0].distance_to(pts[1]) < r + gap:
			return true
	var hand := model.bone_position("hand_r")
	var pts2 := Geometry3D.get_closest_points_between_segments(from, to, hand, model.muzzle_position())
	return pts2[0].distance_to(pts2[1]) < 0.05 + gap


func add_shake(amount: float) -> void:
	shake = minf(shake + amount, 1.5)
