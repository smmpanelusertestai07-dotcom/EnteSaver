extends SceneTree
## unity/arena STEP 1a: the goldens of the TRAINING GROUND, made by the real Godot game at the pin 19eeff1
## (the worktree's own LoneWolfArena: player.gd, fighter.gd, map_builder.gd and arena.gd run as they are).
## Five files, read by the arena lane's Unity tests:
##   motion_vectors.json  fighter.gd's movement: its constants, the body's CharacterBody3D settings, the
##                    stage's boxes, and a Player driven by fixed input (walk, run, sprint, crouch, prone,
##                    jumps, a stop, a turn, a wall slide, an inside corner, a wall's end, a stand-up under
##                    a low roof, steps up and down) on a flat floor: its feet, velocity, floor contact,
##                    stance and sprint after every physics tick (60 a second). The inputs are data: a test
##                    replays them. THE SAME VECTORS check the Unity client's engine-free FighterMotion (C#)
##                    and the match server's port of it (JS): both step from each run's "first" row with its
##                    inputs ("input_kinds" says what each one does) and compare every tick's row.
##                    Each run's "expect" (here only) asserts what the run was built to show: a stage or
##                    input that no longer meets it stops the script instead of writing a golden that
##                    shows nothing.
##   motion_turned.json  the same movement against turned and leaning boxes, on a stage of its own (made
##                    after the four others, which it leaves as they were): a wall turned about Y, and
##                    map_builder.gd's leaning colliders, a steel ramp up to a 20 ft container (_ramp) and a
##                    20 ft container lying tilted (_tilted), with runs up, down, across and off them. Its
##                    boxes carry their axes (the basis's columns, the engine's own float values).
##   camera.json      player.gd's camera and look: its constants, the LOOK table with look_travel() and
##                    sens_gain() samples, and where the camera stands for known poses (yaw, pitch, stance,
##                    a pitch past the limits, the spring arm against the floor, ADS); the camera's pull-in
##                    against walls (the pivot's sweep, the spring arm) with the own model hidden at the head
##                    (HEAD_CLEAR); the free look (the eye button) held and let go; and look strokes through
##                    add_look (LOOK.curve's rate along each stroke, the look area's and FIRE's).
##   greybox.json     map_builder.gd's shell as the box colliders it makes (the floor, the outer walls, the
##                    spawn alcoves' walls, ceilings and the lintels over their mouths), the spawns and their
##                    yaws, the map's name, rect and zone, the sun and the background colour.
##   dummy_spot.json  arena.gd's dummy_spot() for spawn A (DUMMY_DISTS, DUMMY_SIDES): on the real map, and on
##                    the greybox shell alone (what the Unity greybox must give until the real map comes); and
##                    on the shell before any navigation is baked (closest_nav_point(p) is p, arena.gd's own
##                    fallback: the Unity arena's until the bots bring the navigation), alone and with boxes
##                    that turn the first candidates down (SPOT_CASES: the search's order, the floor and the
##                    sight checks, the centre bay when nothing is in sight).
## Godot space throughout: right-handed, -Z forward, Y up, radians (GodotSpace converts in the tests).
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves
## there), and when that folder already holds settings.json: camera.json records a new install's settings, at
## which its look strokes are measured.
## The output folder is the only argument: no machine path is written into a committed file. Always with
## --fixed-fps 60 (the committed goldens were made so; every such run gives the same bytes): the motion is
## recorded per physics tick and comes out the same without it, but the camera rig's lerps settle over
## frames, and with other frame times their last float bits differ (by under 0.01 mm).
## The game's scripts are loaded only at run time (load(), and make_motion_shell.gd / make_motion_spot.gd):
## a -s script is compiled before the autoloads exist, and the game's code names them (Game, Audio, Guard).

const PIN := "19eeff1"
const TICKS := 60                       # one second of physics ticks per run
const SETTLE := 10                      # idle ticks after each reset: every run starts on its floor, at rest
const YAW := 0.6                        # a yaw off the axes: a swapped sign shows in x and in z
const START := Vector3(-30.0, 0.0, 30.0)        # the open runs (well away from the wall and the steps)
const CAM_AT := Vector3(-30.0, 0.0, -30.0)      # the camera poses (open floor all round)
const ROW_COLUMNS := ["x", "y", "z", "vx", "vy", "vz", "floor", "stance", "sprint"]

## The flat floor and the pieces the wall, corner, roof and step runs meet: [name, centre, size] (boxes on
## LAYER_WORLD, far enough apart that no run meets a piece meant for another).
const STAGE := [
	["floor", Vector3(0.0, -1.0, 0.0), Vector3(200.0, 2.0, 200.0)],
	["wall", Vector3(20.5, 1.5, 0.0), Vector3(1.0, 3.0, 20.0)],
	["step_0.10", Vector3(5.0, 0.05, -30.0), Vector3(6.0, 0.1, 3.0)],
	["step_0.12", Vector3(5.0, 0.06, -35.0), Vector3(6.0, 0.12, 3.0)],
	["step_0.14", Vector3(5.0, 0.07, -40.0), Vector3(6.0, 0.14, 3.0)],
	["step_0.25", Vector3(5.0, 0.125, -45.0), Vector3(6.0, 0.25, 3.0)],
	["ledge_0.30", Vector3(5.0, 0.15, -55.0), Vector3(6.0, 0.3, 3.0)],
	["ledge_1.00", Vector3(5.0, 0.5, -60.0), Vector3(6.0, 1.0, 3.0)],
	# an inside corner: two walls that overlap where they meet, as the map's walls do
	["corner_x", Vector3(40.0, 1.5, 40.5), Vector3(10.0, 3.0, 1.0)],
	["corner_z", Vector3(45.5, 1.5, 35.5), Vector3(1.0, 3.0, 11.0)],
	# a low roof, 1.4 m clear: a crouch (1.25 m) goes under it, a stand-up there is refused (set_stance)
	["roof", Vector3(-51.0, 1.55, 0.0), Vector3(2.0, 0.3, 4.0)],
]

## The runs: inputs are [tick, kind, args...], applied just before that tick's _physics_process, in order:
## "move" x y (move_dir), "sprint" 0/1 (set_sprint), "jump" (do_jump), "crouch" (toggle_crouch),
## "prone" (toggle_prone), "yaw" a (aim_yaw: the look). "start" and "yaw" default to START and YAW.
## "expect" (not written out): [tick, column, low, high], what the run must show (a row's value in range).
const RUNS := [
	{"name": "walk", "inputs": [[0, "move", 0.0, 0.4]]},            # a light push walks: WALK_SPEED * 0.4 / 0.45
	{"name": "walk_diagonal", "inputs": [[0, "move", 0.25, 0.25]]},
	{"name": "creep", "inputs": [[0, "move", 0.0, 0.1]]},           # just past the 0.08 dead zone
	{"name": "dead_zone", "inputs": [[0, "move", 0.0, 0.06]]},      # inside it: no motion
	{"name": "run", "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "run_spawn_a_yaw", "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},   # spawn A's yaw: along +X
	{"name": "strafe_left", "inputs": [[0, "move", -1.0, 0.0]]},
	{"name": "run_back", "inputs": [[0, "move", 0.0, -1.0]]},
	{"name": "run_overlong", "inputs": [[0, "move", 0.9, 0.9]]},    # a stick past 1: limit_length
	{"name": "sprint", "inputs": [[0, "sprint", 1], [0, "move", 0.0, 1.0]]},
	{"name": "sprint_sideways", "inputs": [[0, "sprint", 1], [0, "move", 1.0, 0.0]]},  # sprint drops: a run
	{"name": "crouch", "inputs": [[0, "crouch"], [0, "move", 0.0, 1.0]]},
	{"name": "prone", "inputs": [[0, "prone"], [0, "move", 0.0, 1.0]]},
	{"name": "stop", "inputs": [[0, "move", 0.0, 1.0], [30, "move", 0.0, 0.0]]},
	{"name": "jump", "inputs": [[0, "jump"]]},
	{"name": "run_jump", "inputs": [[0, "move", 0.0, 1.0], [20, "jump"]]},
	{"name": "air_turn", "inputs": [[0, "move", 0.0, 1.0], [20, "jump"], [21, "move", 1.0, 0.0]]},
	{"name": "jump_from_crouch", "inputs": [[0, "crouch"], [5, "jump"], [10, "jump"]]},   # the first stands up
	# a quarter turn left while running: the stick goes with the look, the velocity follows by move_toward
	{"name": "turn", "inputs": [[0, "move", 0.0, 1.0], [30, "yaw", YAW + PI * 0.5]],
		"expect": [[59, "vx", -3.81, -3.78], [59, "vz", 2.58, 2.61]]},
	{"name": "wall_slide", "start": Vector3(18.5, 0.0, 4.0), "yaw": -PI * 0.25, "inputs": [[0, "move", 0.0, 1.0]]},
	# 30 degrees into the corner's x wall: it slides along that wall into the z wall and stays in the corner
	{"name": "corner_inside", "start": Vector3(42.5, 0.0, 39.2), "yaw": -PI * 2.0 / 3.0, "inputs": [[0, "move", 0.0, 1.0]],
		"expect": [[20, "z", 39.62, 39.645], [20, "x", 43.3, 44.3], [59, "x", 44.62, 44.645], [59, "z", 39.62, 39.645]]},
	# 20 degrees into the wall's face, along it past its end: it slides along the face, then round the end
	{"name": "wall_end", "start": Vector3(19.4, 0.0, -8.0), "yaw": -0.35, "inputs": [[0, "move", 0.0, 1.0]],
		"expect": [[20, "x", 19.62, 19.645], [20, "z", -9.8, -8.8], [59, "x", 20.1, 21.0], [59, "z", -13.0, -11.5]]},
	# crouched under the roof, then a stand-up and a jump (which stands up first) are refused: no head room
	{"name": "stand_blocked", "start": Vector3(-52.9, 0.0, 0.0), "yaw": -PI * 0.5,
		"inputs": [[0, "crouch"], [0, "move", 0.0, 1.0], [42, "move", 0.0, 0.0], [42, "crouch"], [50, "jump"]],
		"expect": [[41, "stance", 1, 1], [41, "x", -52.0, -51.5], [59, "stance", 1, 1], [59, "x", -52.0, -51.5],
			[59, "y", -0.01, 0.01], [59, "floor", 1, 1]]},
	{"name": "step_0.10", "start": Vector3(0.0, 0.0, -30.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "step_0.12", "start": Vector3(0.0, 0.0, -35.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "step_0.14", "start": Vector3(0.0, 0.0, -40.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "step_0.25", "start": Vector3(0.0, 0.0, -45.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "ledge_0.30", "start": Vector3(6.0, 0.3, -55.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "ledge_1.00", "start": Vector3(6.0, 1.0, -60.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
]

## The turned stage (motion_turned.json): the floor, a wall turned 0.5 rad about Y, map_builder.gd's steel ramp from
## RAMP_A up to a 20 ft container's roof (_ramp: a 3.2 m thick box along the slope, its top face the deck) with the
## container behind its top edge, and a 20 ft container tilted 27 degrees from its low end at TILT_LOW toward +Z
## (_tilted: the container's box and the wedge's box under it, both on the slope's axes).
const TURNED_TICKS := 90                # a second and a half: the runs reach the boxes and ride them
const TURNED_WALL_AT := Vector3(60.0, 1.5, -20.0)
const RAMP_A := Vector3(-20.0, 0.0, -80.0)
const TILT_LOW := Vector3(30.0, 0.0, -80.0)
const TILT_DEG := 27.0
const TURNED_RUNS := [
	# straight up the ramp, and the same stopping halfway up (it stays on the slope)
	{"name": "ramp_up", "start": Vector3(-22.0, 0.0, -80.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]],
		"expect": [[89, "y", 1.0, 2.6], [89, "floor", 1, 1]]},
	{"name": "ramp_stop", "start": Vector3(-21.0, 0.0, -80.0), "yaw": -PI * 0.5,
		"inputs": [[0, "move", 0.0, 1.0], [25, "move", 0.0, 0.0]], "expect": [[89, "y", 0.3, 2.0], [89, "floor", 1, 1]]},
	# from the roof down the ramp to the floor
	{"name": "ramp_down", "start": Vector3(-12.0, 2.7, -80.0), "yaw": PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]],
		"expect": [[89, "x", -21.0, -17.5], [89, "floor", 1, 1]]},
	# across the slope, off its side
	{"name": "ramp_across", "start": Vector3(-17.6, 1.6, -79.2), "yaw": 0.0, "inputs": [[0, "move", 0.0, 1.0]],
		"expect": [[89, "y", -0.01, 0.01], [89, "z", -87.0, -82.0]]},
	{"name": "ramp_jump", "start": Vector3(-21.0, 0.0, -80.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0], [30, "jump"]]},
	# sprinting up it at an angle, and crouched
	{"name": "ramp_diag_sprint", "start": Vector3(-21.5, 0.0, -81.0), "yaw": -PI * 0.5 + 0.35,
		"inputs": [[0, "sprint", 1], [0, "move", 0.0, 1.0]]},
	{"name": "ramp_crouch", "start": Vector3(-21.0, 0.0, -80.0), "yaw": -PI * 0.5, "inputs": [[0, "crouch"], [0, "move", 0.0, 1.0]]},
	# into the tilted container's low end (too steep to walk: a wall that leans), and up and down its roof
	{"name": "tilted_up", "start": Vector3(30.0, 0.0, -82.0), "yaw": PI, "inputs": [[0, "move", 0.0, 1.0]],
		"expect": [[89, "z", -81.5, -80.5], [89, "floor", 1, 1]]},
	{"name": "tilted_roof_up", "start": Vector3(30.0, 3.8, -78.48), "yaw": PI, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "tilted_roof_down", "start": Vector3(30.0, 3.8, -78.48), "yaw": 0.0, "inputs": [[0, "move", 0.0, 1.0]],
		"expect": [[89, "y", -0.01, 0.01], [89, "floor", 1, 1]]},
	# into the turned wall, 0.5 rad off its face: it slides along it
	{"name": "turned_wall", "start": TURNED_WALL_AT + Vector3(-3.5, -1.5, 0.0), "yaw": -PI * 0.5,
		"inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "turned_wall_sprint", "start": TURNED_WALL_AT + Vector3(-3.5, -1.5, 3.0), "yaw": -PI * 0.5 - 0.3,
		"inputs": [[0, "sprint", 1], [0, "move", 0.0, 1.0]]},
]

## The camera poses: [name, stance (Fighter.Stance key), yaw, pitch, ads]. aim_pitch is set as it is; the rig
## clamps it.
const POSES := [
	["stand_level", "STAND", -PI * 0.5, 0.0, false],
	["stand_up", "STAND", 0.6, 0.35, false],
	["crouch_down", "CROUCH", -2.4, -0.5, false],
	["prone", "PRONE", 1.9, -0.2, false],
	["pitch_past_min", "STAND", 0.0, -1.5, false],
	["spring_on_floor", "STAND", 0.0, 1.2, false],       # past PITCH_MAX; the spring arm meets the floor
	["ads", "STAND", 0.3, 0.1, true],
]

## The camera's pull-in (unity/arena STEP 1e): [name, stance, yaw, pitch, walls], the feet at WALL_AT, each wall
## [its centre - WALL_AT, its size] (a box on LAYER_WORLD, not turned), placed before the pose and taken away after
## it. Each wall's face stands clear of the body's capsule (0.36 m) and its sphere sweeps' contact lies more than a
## millimetre from cast_motion's probe points, so a test's engine finds the same safe fraction.
const WALL_AT := Vector3(-30.0, 0.0, -60.0)
const WALL_POSES := [
	# a wall 0.484 m right of the feet: the step to the pivot pulls in, the spring arm runs clear past it
	["wall_right", "STAND", 0.0, 0.0, [[Vector3(0.984, 1.5, 0.0), Vector3(1.0, 3.0, 6.0)]]],
	# a wall 1.7 m behind: the spring arm stops short of it
	["wall_behind", "STAND", 0.0, 0.0, [[Vector3(0.0, 1.5, 2.2), Vector3(6.0, 3.0, 1.0)]]],
	# walls 0.383 m right and 0.435 m behind: the camera ends at the head, the own model is hidden (HEAD_CLEAR)
	["boxed_in", "STAND", 0.0, 0.0, [[Vector3(0.883, 1.5, 0.0), Vector3(1.0, 3.0, 6.0)],
		[Vector3(0.0, 1.5, 0.935), Vector3(6.0, 3.0, 1.0)]]],
	# the same corner crouched, turned a quarter (right is -Z, behind +X) and looking down
	["crouch_turned_corner", "CROUCH", PI * 0.5, -0.3, [[Vector3(0.0, 1.5, -0.883), Vector3(6.0, 3.0, 1.0)],
		[Vector3(0.935, 1.5, 0.0), Vector3(1.0, 3.0, 6.0)]]],
]

## The free look (the eye button, start_free_look / add_free_look / end_free_look): from the pose [stance, yaw,
## pitch] at CAM_AT, the drags (pixels), held 2.5 s, then let go for 2.5 s. The second drag runs past the free
## look's 35 degrees up. Held, the camera stays clear of the floor: from pitch 0.1 the same drags put it on the
## floor, where Godot's sweep against the stage's 200 m floor box let the camera's sphere 5 cm into it (an exact
## sweep stops short of it; spring_on_floor shows the spring arm's stop on the floor).
const FREE_LOOK := {"stance": "STAND", "yaw": 0.4, "pitch": -0.2, "drags": [[150.0, -80.0], [40.0, -300.0]]}

## Look strokes through add_look (LOOK.curve: the rate follows the finger's distance from where it went down),
## each from yaw YAW and pitch 0 after look_begin(from_fire): [name, from_fire, [[dx, dy] pixels, ...]].
const LOOK_STROKES := [
	["creep", false, [[3.0, 1.0], [3.0, 1.0], [3.0, 1.0], [3.0, 1.0], [3.0, 1.0], [3.0, 1.0], [3.0, 1.0], [3.0, 1.0]]],
	["swipe", false, [[24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0],
		[24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0],
		[24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0], [24.0, -7.0],
		[24.0, -7.0]]],
	["out_and_back", false, [[18.0, 0.0], [18.0, 0.0], [18.0, 0.0], [18.0, 0.0], [18.0, 0.0], [18.0, 0.0], [18.0, 0.0],
		[18.0, 0.0], [18.0, 0.0], [18.0, 0.0], [-18.0, 0.0], [-18.0, 0.0], [-18.0, 0.0], [-18.0, 0.0], [-18.0, 0.0],
		[-18.0, 0.0], [-18.0, 0.0], [-18.0, 0.0], [-18.0, 0.0], [-18.0, 0.0]]],
	["mixed", false, [[50.0, 0.0], [0.0, 50.0], [-30.0, -30.0], [5.0, 120.0], [0.0, 0.0], [-200.0, 10.0]]],
	["pitch_floor", false, [[0.0, 120.0], [0.0, 120.0], [0.0, 120.0], [0.0, 120.0], [0.0, 120.0], [0.0, 120.0],
		[0.0, 120.0], [0.0, 120.0], [0.0, 120.0], [0.0, 120.0]]],     # down past PITCH_MIN
	["fire_drag", true, [[10.0, -4.0], [10.0, -4.0], [10.0, -4.0], [10.0, -4.0], [10.0, -4.0], [10.0, -4.0],
		[10.0, -4.0], [10.0, -4.0], [10.0, -4.0], [10.0, -4.0], [10.0, -4.0], [10.0, -4.0]]],
]

var fighter_gd                          # the game's scripts (untyped: their constants and static functions are
var player_gd                           # read by name)
var weapons_gd
var map_gd
var arena_gd
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why == "" and FileAccess.file_exists("user://settings.json"):
		why = "the user folder already holds settings.json (camera.json records a new install's settings)"
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_motion: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_motion FAIL: ", why)


func _here(file_name: String) -> String:
	return (get_script() as Script).resource_path.get_base_dir().path_join(file_name)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	# One synchronous navigation map update per physics frame: the game's asynchronous ones run on another
	# thread, and one begun before a bake could land after it without the baked mesh.
	NavigationServer3D.map_set_use_async_iterations(root.get_world_3d().navigation_map, false)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --path . -s make_motion.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	fighter_gd = load("res://scripts/fighter.gd")
	player_gd = load("res://scripts/player.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	map_gd = load("res://scripts/map_builder.gd")
	arena_gd = load("res://scripts/arena.gd")
	for s: Variant in [fighter_gd, player_gd, weapons_gd, map_gd, arena_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	if Engine.physics_ticks_per_second != 60:
		_fail("physics_ticks_per_second is %d, the game runs 60" % Engine.physics_ticks_per_second)
	var head := {"pin": PIN, "godot": Engine.get_version_info().string, "space": "godot (right-handed, -Z forward, Y up, radians)"}
	var maps := await _map_goldens(head)
	var motion := await _motion_goldens(head)
	var turned := await _turned_goldens(head, motion[0])
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	_write(out, "greybox.json", maps[0])
	_write(out, "dummy_spot.json", maps[1])
	_write(out, "motion_vectors.json", motion[0])
	_write(out, "motion_turned.json", turned)
	_write(out, "camera.json", motion[1])
	quit(1 if _failed else 0)


# ---------------------------------------------------------------- the map: greybox shell and dummy_spot

## dummy_spot() on the greybox shell with no navigation baked (nav_map not valid): [name, boxes, expect], each box
## [centre, size] on LAYER_WORLD, not turned, added to the shell's; expect is the candidate it must find [side_deg,
## dist] ([-1, -1]: none, the centre bay). Every sight line passes a box's edge by 10 cm or more.
const SPOT_CASES := [
	["open", [], [0.0, 10.0]],
	# a wall 6 m ahead across the view: the candidates straight ahead and 6 to 14 degrees right are behind it
	["wall_ahead", [[Vector3(-17.0, 1.5, 0.0), Vector3(0.6, 3.0, 3.0)]], [-18.0, 10.0]],
	# a 0.5 m platform under every candidate straight ahead: not the spawn's own floor
	["raised_ahead", [[Vector3(-12.0, 0.25, 0.0), Vector3(8.0, 0.5, 0.6)]], [-6.0, 10.0]],
	# a wall across the alcove's mouth: nothing in sight
	["boxed_in", [[Vector3(-21.5, 1.5, 0.0), Vector3(0.4, 3.0, 8.0)]], [-1.0, -1.0]],
]


func _map_goldens(head: Dictionary) -> Array:
	var holder := Node3D.new()
	holder.name = "Map"
	root.add_child(holder)
	var map: Variant = (load(_here("make_motion_shell.gd")) as GDScript).new()
	map.build(holder)
	var boxes := []
	var ceiling := Vector3(map_gd.AL_D + 0.4, 0.3, map_gd.AL_HW * 2.0 + 0.4)
	var lintel := Vector3(0.4, map_gd.WALL_H - map_gd.AL_H, map_gd.AL_HW * 2.0 + 0.4)
	var count := {"floor": 0, "wall": 0, "alcove_ceiling": 0, "lintel": 0}
	for r: Array in map.rows:
		var part: String = r[0]
		var size: Vector3 = r[1]
		var xf: Transform3D = r[2]
		var kind := ""
		if part == "floor" or part == "wall":
			kind = part
		elif part == "shell" and size == ceiling:
			kind = "alcove_ceiling"
		elif part == "shell" and size == lintel:
			kind = "lintel"
		if kind == "":
			continue                 # columns, the roll-up doors, the fire cabinets, the layout's pieces
		var yaw := xf.basis.get_euler().y
		if not xf.basis.is_equal_approx(Basis(Vector3.UP, yaw)):
			_fail("a %s collider is not turned about Y only" % kind)
		count[kind] += 1
		boxes.append({"kind": kind, "center": _v3(xf.origin), "size": _v3(size), "yaw": yaw})
	if count != {"floor": 3, "wall": 12, "alcove_ceiling": 2, "lintel": 2}:
		_fail("the shell's colliders changed: %s" % str(count))
	var sun: DirectionalLight3D = map.sun
	var bg: Color = map.env.environment.background_color
	var greybox := head.duplicate()
	greybox["source"] = "scripts/map_builder.gd (MapBuilder.build: _floor, _shell_half, _wall_run, _collider; _build_environment)"
	greybox["constants"] = {"HX": map_gd.HX, "HZ": map_gd.HZ, "WALL_H": map_gd.WALL_H, "BAY": map_gd.BAY,
		"AL_D": map_gd.AL_D, "AL_HW": map_gd.AL_HW, "AL_H": map_gd.AL_H, "ZONE_START_R": map_gd.ZONE_START_R}
	greybox["map_name"] = map.map_name
	var rect: Rect2 = map.map_rect
	greybox["map_rect"] = [rect.position.x, rect.position.y, rect.size.x, rect.size.y]
	greybox["spawn_a"] = _v3(map.spawn_a)
	greybox["spawn_a_yaw"] = map.spawn_a_yaw
	greybox["spawn_b"] = _v3(map.spawn_b)
	greybox["spawn_b_yaw"] = map.spawn_b_yaw
	greybox["zone_center"] = _v3(map.zone_center)
	greybox["zone_start_radius"] = map.zone_start_radius
	greybox["sun"] = {"rotation_degrees": _v3(sun.rotation_degrees), "direction": _v3(-sun.global_basis.z),
		"energy": sun.light_energy, "color": [sun.light_color.r, sun.light_color.g, sun.light_color.b], "shadow": sun.shadow_enabled}
	greybox["background"] = [bg.r, bg.g, bg.b]
	greybox["box_note"] = "center and size in metres, yaw about +Y (radians); every box is a collider on LAYER_WORLD"
	greybox["boxes"] = boxes

	# dummy_spot() on the real map: its navigation baked as arena.gd bakes it (on the main thread here).
	var nav: NavigationRegion3D = map.nav
	var nm_settings := nav.navigation_mesh.duplicate() as NavigationMesh
	var real_spot := await _dummy_spot(map, holder, nav)
	# ... and on the shell alone: the same boxes under a navigation region with the map's own bake settings.
	holder.queue_free()
	await physics_frame
	await physics_frame
	var grey := Node3D.new()
	grey.name = "Greybox"
	root.add_child(grey)
	var region := NavigationRegion3D.new()
	nm_settings.clear()
	region.navigation_mesh = nm_settings
	grey.add_child(region)
	for b: Dictionary in boxes:
		_box(region, _vec(b.center), _vec(b.size), float(b.yaw))
	var shell: Variant = map_gd.new()    # (not built: only its spawns and its empty barrier list are read)
	var grey_spot := await _dummy_spot(shell, grey, region)
	grey.queue_free()
	await physics_frame
	await physics_frame
	# ... and on the shell with no navigation, alone and with each case's boxes.
	var no_nav := []
	for c: Array in SPOT_CASES:
		var r := await _dummy_spot_no_nav(shell, boxes, c[1])
		if [float(r.side_deg), float(r.dist)] != c[2]:
			_fail("dummy_spot case %s found side %s dist %s, not %s" % [c[0], r.side_deg, r.dist, c[2]])
		var extra := []
		for e: Array in c[1]:
			extra.append({"center": _v3(e[0]), "size": _v3(e[1])})
		no_nav.append({"name": c[0], "boxes": extra, "spot": r.spot, "side_deg": r.side_deg, "dist": r.dist})
	var dummy := head.duplicate()
	dummy["source"] = "scripts/arena.gd dummy_spot() (DUMMY_DISTS, DUMMY_SIDES, closest_nav_point), for spawn A"
	dummy["DUMMY_DISTS"] = arena_gd.DUMMY_DISTS
	dummy["DUMMY_SIDES"] = arena_gd.DUMMY_SIDES
	dummy["EYE_HEIGHT"] = fighter_gd.EYE_HEIGHT
	dummy["spawn_a"] = _v3(map.spawn_a)
	dummy["spawn_a_yaw"] = map.spawn_a_yaw
	dummy["map"] = real_spot
	dummy["greybox"] = grey_spot
	dummy["no_nav_note"] = "the greybox shell's boxes and each case's (centre and size in metres, not turned, on LAYER_WORLD), no navigation: closest_nav_point(p) is p"
	dummy["greybox_no_nav"] = no_nav
	return [greybox, dummy]


## arena.gd's own dummy_spot() over the navigation region `nav` (baked here) of the world `holder` is in.
func _dummy_spot(map: Variant, holder: Node3D, nav: NavigationRegion3D) -> Dictionary:
	var rid := nav.get_navigation_map()
	# The region's polygons go into the map's next update on this thread too (not on a worker thread).
	NavigationServer3D.region_set_use_async_iterations(nav.get_rid(), false)
	nav.bake_navigation_mesh(false)
	# Ready once the map holds only this region and stands on its baked floor at spawn A (the alcove floor,
	# in both worlds); at most 30 s.
	var until := Time.get_ticks_msec() + 30000
	var ready := false
	var at_spawn := Vector3.INF
	while not ready and Time.get_ticks_msec() < until:
		await physics_frame
		if NavigationServer3D.map_get_iteration_id(rid) > 0 and NavigationServer3D.map_get_regions(rid).size() == 1:
			at_spawn = NavigationServer3D.map_get_closest_point(rid, map.spawn_a)
			ready = Vector2(at_spawn.x - map.spawn_a.x, at_spawn.z - map.spawn_a.z).length() <= 0.6
	if not ready:
		_fail("the navigation map was not ready (%d regions, %d polygons baked, closest point to spawn A %s)" % [
			NavigationServer3D.map_get_regions(rid).size(), nav.navigation_mesh.get_polygon_count(), at_spawn])
	var a: Variant = (load(_here("make_motion_spot.gd")) as GDScript).new()
	a.name = "SpotArena"
	a.map = map
	holder.add_child(a)
	a.nav_map = rid
	a.zone_center = map.zone_center
	var spot: Vector3 = a.dummy_spot()
	var which := _which_candidate(map, spot)
	a.queue_free()
	return {"spot": _v3(spot), "side_deg": which[0], "dist": which[1]}


## arena.gd's own dummy_spot() with no navigation (nav_map stays RID(), not valid: closest_nav_point(p) is p) on a
## stage of the shell's `boxes` and the `extra` boxes ([centre, size], not turned).
func _dummy_spot_no_nav(map: Variant, boxes: Array, extra: Array) -> Dictionary:
	var stage := Node3D.new()
	stage.name = "SpotStage"
	root.add_child(stage)
	for b: Dictionary in boxes:
		_box(stage, _vec(b.center), _vec(b.size), float(b.yaw))
	for e: Array in extra:
		_box(stage, e[0], e[1], 0.0)
	await physics_frame                 # (the bodies are in the space for the queries from the next frame)
	await physics_frame
	var a: Variant = (load(_here("make_motion_spot.gd")) as GDScript).new()
	a.name = "SpotArena"
	a.map = map
	stage.add_child(a)
	a.zone_center = map.zone_center
	var spot: Vector3 = a.dummy_spot()
	var which := _which_candidate(map, spot)
	stage.queue_free()
	await physics_frame
	await physics_frame
	return {"spot": _v3(spot), "side_deg": which[0], "dist": which[1]}


## Which of dummy_spot()'s candidates `spot` is [side, dist] (the first within its 0.35 m), or [-1, -1] for the
## centre bay's fallback.
func _which_candidate(map: Variant, spot: Vector3) -> Array:
	var from: Vector3 = map.spawn_a
	var ahead := Vector3(0, 0, -1).rotated(Vector3.UP, float(map.spawn_a_yaw))
	for side: float in arena_gd.DUMMY_SIDES:
		for dist: float in arena_gd.DUMMY_DISTS:
			var want := from + ahead.rotated(Vector3.UP, deg_to_rad(side)) * dist
			if Vector2(spot.x - want.x, spot.z - want.z).length() <= 0.35:
				return [side, dist]
	return [-1, -1]


# ---------------------------------------------------------------- the Player: movement and camera

func _motion_goldens(head: Dictionary) -> Array:
	await process_frame                 # (built between physics ticks, as a scene loads)
	var stage := Node3D.new()
	stage.name = "Stage"
	root.add_child(stage)
	var stage_rows := []
	for s: Array in STAGE:
		_box(stage, s[1], s[2], 0.0)
		stage_rows.append({"name": s[0], "center": _v3(s[1]), "size": _v3(s[2])})
	var p: Variant = player_gd.new()
	p.name = "Player"
	stage.add_child(p)
	p.global_position = START
	p.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	p.bodies_on = false          # the engine's step alone: motion.js's (bodies.js runs around it)
	await physics_frame
	await physics_frame
	var factor: float = weapons_gd.move_mult(p.weapon().def)
	var motion := head.duplicate()
	motion["source"] = "scripts/fighter.gd (constants, setup_fighter, move_speed, set_stance, _physics_process) and scripts/player.gd (the input API)"
	var consts := {}
	for key: String in ["GRAVITY", "JUMP_V", "RUN_SPEED", "SPRINT_SPEED", "WALK_SPEED", "CROUCH_SPEED", "PRONE_SPEED",
			"KNOCK_SPEED", "ADS_MULT", "HEAL_MULT", "EYE_HEIGHT", "CROUCH_EYE", "PRONE_EYE", "STAND_HEIGHT",
			"CROUCH_HEIGHT", "PRONE_HEIGHT", "STANCE_TIME", "FALL_SAFE", "FALL_DMG_PER_M", "LAYER_WORLD",
			"LAYER_BODY", "LAYER_SHIELD"]:
		consts[key] = fighter_gd.get(key)
	motion["constants"] = consts
	motion["body"] = {"collision_layer": p.collision_layer, "collision_mask": p.collision_mask,
		"floor_snap_length": p.floor_snap_length, "floor_max_angle_deg": rad_to_deg(p.floor_max_angle),
		"safe_margin": p.safe_margin, "max_slides": p.max_slides, "wall_min_slide_angle_deg": rad_to_deg(p.wall_min_slide_angle),
		"floor_stop_on_slope": p.floor_stop_on_slope, "floor_constant_speed": p.floor_constant_speed,
		"floor_block_on_wall": p.floor_block_on_wall, "slide_on_ceiling": p.slide_on_ceiling,
		"motion_mode": p.motion_mode, "up_direction": _v3(p.up_direction)}
	motion["weapon"] = {"id": weapons_gd.DEFAULT_PICK, "class": String(p.weapon().def.get("class", "")), "move_mult": factor}
	if factor != 1.0:
		_fail("the default pick's move_mult is %s: the runs need the rifle's 1.0" % factor)
	motion["physics_ticks_per_second"] = Engine.physics_ticks_per_second
	motion["physics_engine"] = _physics_server()
	motion["step_source"] = "fighter.gd at the pin: _physics_process (the living fighter's movement lines), move_speed(), set_stance() (its head-room ray), reset_for_round(); player.gd: do_jump, toggle_crouch, toggle_prone, set_sprint"
	motion["stage"] = stage_rows
	motion["stage_note"] = "boxes on LAYER_WORLD, not turned: center and size in metres; the floor's top is y = 0"
	motion["input_note"] = "inputs: [tick, kind, args...], applied in order just before physics tick `tick`; then fighter.gd's _physics_process runs that tick with the player's own state (aim_yaw = the run's yaw until a \"yaw\" input)"
	motion["input_kinds"] = {
		"move": "x y: move_dir = Vector2(x, y), the stick (x right, y forward); it stays until the next move",
		"sprint": "on (0 / 1): set_sprint(on): sprinting = on and stance == STAND and not ads and not healing and not firing; the tick drops it again while the stick is under 0.3 or not forward",
		"jump": "do_jump(): want_jump = true; the next tick on the floor jumps, or from a crouch or prone stands up instead (set_stance); every tick clears it",
		"crouch": "toggle_crouch(): set_stance(STAND if stance == CROUCH else CROUCH); a stance taller than the capsule needs head room (a ray up from the capsule's top - 0.1 m, 0.15 m past the new height, against LAYER_WORLD) or nothing changes",
		"prone": "toggle_prone(): set_stance(STAND if stance == PRONE else PRONE), with the same head room",
		"yaw": "a: aim_yaw = a (radians), the look the stick moves along",
	}
	motion["row_columns"] = ROW_COLUMNS
	motion["row_note"] = "first: after %d idle ticks at the run's start (the state a replay starts from); ticks[i]: after physics tick i, whose inputs came just before it; floor = is_on_floor(), stance = Fighter.Stance (0 STAND, 1 CROUCH, 2 PRONE), sprint = sprinting" % SETTLE
	var runs := []
	for run: Dictionary in RUNS:
		runs.append(await _drive(p, run))
	motion["runs"] = runs
	var camera := head.duplicate()
	camera["source"] = "scripts/player.gd (constants, _build_camera, _process's camera, look_travel, sens_gain) and scripts/fighter.gd eye_height()"
	var cam_consts := {}
	for key: String in ["CAM_HEIGHT", "CAM_SHOULDER", "CAM_RAISE", "CAM_DIST", "CAM_RADIUS", "CAM_MASK", "HEAD_CLEAR",
			"FADE_DIST", "COVER_GAP", "ADS_DIST", "FOV_HIP", "PITCH_MIN", "PITCH_MAX", "AIR_LOOK_RETURN",
			"BODY_TURN_RATE", "BODY_TURN_MAX", "FACE_RUN_DELAY", "MOVE_FACE_MIN", "HEAD_FOLLOW", "RECOIL_KEEP"]:
		cam_consts[key] = player_gd.get(key)
	camera["constants"] = cam_consts
	var sphere: SphereShape3D = p.spring.shape
	camera["rig"] = {"spring_margin": p.spring.margin, "camera_near": p.camera.near, "camera_far": p.camera.far,
		"spring_collision_mask": p.spring.collision_mask, "sphere_radius": sphere.radius}
	camera["LOOK"] = player_gd.LOOK
	var travel := []
	for d: float in [0.0, 0.04, 0.0833, 0.1, 0.2, 0.347, 0.4, 0.521, 0.6, 0.729, 1.0, 1.5]:
		travel.append([d, player_gd.look_travel(d)])
	camera["look_travel"] = travel
	var gains := []
	for v: float in [-10.0, 0.0, 65.0, 100.0, 200.0, 250.0]:
		gains.append([v, player_gd.sens_gain(v)])
	camera["sens_gain"] = gains
	var poses := []
	for pose: Array in POSES:
		poses.append(await _pose(p, pose))
	camera["pose_note"] = "feet at CAM_AT on an open floor; values after 2.5 s still (the rig's lerps settled); pivot = the spring's position in the pitch node"
	camera["poses"] = poses
	# STEP 1e: the pull-in against walls, the free look and the look strokes (after the poses above, which they
	# leave as they were), with the settings and the view height the look's rate was taken at.
	var game: Node = root.get_node("Game")
	camera["settings"] = {"sens_general": game.settings.sens_general, "sens_fire": game.settings.sens_fire,
		"sens_freelook": game.settings.sens_freelook, "run_mode": game.settings.run_mode}
	camera["viewport_height"] = p.get_viewport().get_visible_rect().size.y
	camera["wall_note"] = "feet at WALL_AT on the open floor with the pose's walls round it (boxes on LAYER_WORLD, not turned: center = the box's centre - WALL_AT, size); values after 2.5 s still; pivot = the spring's position in the pitch node after the sweep from the head (CAM_RADIUS against CAM_MASK); hit_length = where the spring arm's sweep put the camera; head_position = fighter.gd head_position() (the head's hit zone); model_visible = the own model shown (_update_fade: hidden with the camera within HEAD_CLEAR of the head)"
	var walled := []
	for pose: Array in WALL_POSES:
		walled.append(await _wall_pose(p, stage, pose))
	camera["wall_poses"] = walled
	camera["free_look"] = await _free_look(p)
	camera["look_note"] = "each stroke from its yaw and pitch (aim_yaw YAW, aim_pitch 0), standing still at CAM_AT: look_begin(from_fire), then add_look(Vector2(dx, dy), from_fire) for each move (pixels, y down); aims = [aim_yaw, aim_pitch] after each move (radians), at the settings and viewport_height above, no aim assist target"
	camera["look_strokes"] = _look_strokes(p)
	# The body's capsule in each stance (set_stance), measured last: a stance change moves the capsule's shape.
	var stances := {}
	for key: String in ["STAND", "CROUCH", "PRONE"]:
		p.set_stance(fighter_gd.Stance[key], true)
		stances[key] = {"value": fighter_gd.Stance[key], "capsule_radius": p._capsule.radius,
			"capsule_height": p._capsule.height, "collider_y": p._collider.position.y, "eye_height": p.eye_height()}
	motion["body"]["stances"] = stances
	stage.queue_free()
	return [motion, camera]


## motion_turned.json: the turned stage on its own (the motion stage is gone by now), a new Player on it, and
## TURNED_RUNS with the motion runs' settling, inputs and rows.
func _turned_goldens(head: Dictionary, motion: Dictionary) -> Dictionary:
	await process_frame                 # (the motion stage was freed at the end of the last frame)
	var stage := Node3D.new()
	stage.name = "TurnedStage"
	root.add_child(stage)
	var rows := []
	rows.append(_box_xf(stage, "floor", Transform3D(Basis.IDENTITY, Vector3(0.0, -1.0, 0.0)), Vector3(200.0, 2.0, 200.0)))
	rows.append(_box_xf(stage, "turned_wall", Transform3D(Basis(Vector3.UP, 0.5), TURNED_WALL_AT), Vector3(1.0, 3.0, 20.0)))
	var c_h: float = map_gd.C_H
	var c20: Vector3 = map_gd.C20
	# map_builder.gd _ramp(a, b): the collider along the slope from RAMP_A to the container's roof edge
	var wa := RAMP_A
	var wb := RAMP_A + Vector3(float(map_gd.RAMP_RUN), c_h, 0.0)
	var d := (wb - wa).normalized()
	var horiz := Vector3(d.x, 0, d.z).normalized()
	var side := Vector3.UP.cross(horiz).normalized()
	var n := d.cross(side).normalized()
	if n.y < 0.0:
		n = -n
	var length := wa.distance_to(wb)
	var t := 3.2
	var ext := 0.6
	rows.append(_box_xf(stage, "ramp", Transform3D(Basis(d, n, d.cross(n)), wa + d * ((length - ext) * 0.5) - n * (t * 0.5)),
		Vector3(length + ext, t, 2.4)))
	rows.append(_box_xf(stage, "ramp_container", Transform3D(Basis.IDENTITY, Vector3(wb.x + c20.x * 0.5, c_h * 0.5, wb.z)), c20))
	# map_builder.gd _tilted(low, toward +Z, TILT_DEG): the container's box and the wedge's under it
	var a := deg_to_rad(TILT_DEG)
	var h := Vector3(0.0, 0.0, 1.0)
	var dt := (h * cos(a) + Vector3.UP * sin(a)).normalized()
	var st := Vector3.UP.cross(h).normalized()
	var nt := dt.cross(st).normalized()
	if nt.y < 0.0:
		nt = -nt
	var tilt := Basis(dt, nt, dt.cross(nt))
	var origin := TILT_LOW + dt * (c20.x * 0.5)
	rows.append(_box_xf(stage, "tilted", Transform3D(tilt, origin + nt * (c_h * 0.5)), c20))
	rows.append(_box_xf(stage, "tilted_wedge", Transform3D(tilt, origin - nt * 1.5), Vector3(c20.x, 3.0, c20.z)))
	var p: Variant = player_gd.new()
	p.name = "Player"
	stage.add_child(p)
	p.global_position = START
	p.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	p.bodies_on = false          # the engine's step alone: motion.js's (bodies.js runs around it)
	await physics_frame
	await physics_frame
	var turned := head.duplicate()
	for key: String in ["source", "constants", "physics_ticks_per_second", "physics_engine", "step_source", "input_note",
			"input_kinds", "row_columns", "row_note"]:
		turned[key] = motion[key]
	turned["stage"] = rows
	turned["stage_note"] = "boxes on LAYER_WORLD: center and size in metres, axes = the box's basis columns x, y, z (its transform.basis as the engine keeps it, single precision); the floor's top is y = 0"
	var runs := []
	for run: Dictionary in TURNED_RUNS:
		runs.append(await _drive(p, run, TURNED_TICKS))
	turned["runs"] = runs
	stage.queue_free()
	return turned


## One run: reset (as a new round does), SETTLE idle ticks, then `ticks` ticks with the run's inputs.
func _drive(p: Variant, run: Dictionary, ticks := TICKS) -> Dictionary:
	var start: Vector3 = run.get("start", START)
	var yaw: float = run.get("yaw", YAW)
	p.reset_for_round(start, yaw)
	var settle := []
	for i in SETTLE:
		await physics_frame
		settle.append([p.global_position, p.velocity, p.is_on_floor()])
	if not p.is_on_floor():
		_fail("run %s: not on the floor after settling: %s" % [run.name, str(settle)])
	var first := _row(p)
	var rows := []
	for t in ticks:
		await physics_frame           # tick t starts: the state is the end of tick t - 1
		if t > 0:
			rows.append(_row(p))
		for e: Array in run.inputs:
			if int(e[0]) == t:
				_apply(p, e)
	await physics_frame
	rows.append(_row(p))
	for e: Array in run.get("expect", []):
		var v := float(rows[int(e[0])][ROW_COLUMNS.find(String(e[1]))])
		if v < float(e[2]) or v > float(e[3]):
			_fail("run %s: %s after tick %d is %s, not in [%s, %s]" % [run.name, e[1], e[0], v, e[2], e[3]])
	return {"name": run.name, "start": _v3(start), "yaw": yaw, "inputs": run.inputs, "first": first, "ticks": rows}


func _apply(p: Variant, e: Array) -> void:
	match String(e[1]):
		"move":
			p.move_dir = Vector2(float(e[2]), float(e[3]))
		"sprint":
			p.set_sprint(int(e[2]) != 0)
		"jump":
			p.do_jump()
		"crouch":
			p.toggle_crouch()
		"prone":
			p.toggle_prone()
		"yaw":
			p.aim_yaw = float(e[2])
		_:
			_fail("unknown input %s" % str(e))


func _row(p: Variant) -> Array:
	var g: Vector3 = p.global_position
	var v: Vector3 = p.velocity
	return [g.x, g.y, g.z, v.x, v.y, v.z, 1 if p.is_on_floor() else 0, int(p.stance), 1 if p.sprinting else 0]


## One camera pose: the feet at `at` (CAM_AT), the stance, the aim, ADS; the rig's lerps settle, then the numbers.
func _pose(p: Variant, pose: Array, at := CAM_AT) -> Dictionary:
	p.reset_for_round(at, float(pose[2]))
	p.set_stance(fighter_gd.Stance[pose[1]], true)
	p.aim_pitch = float(pose[3])
	if bool(pose[4]):
		p.toggle_ads()
	await create_timer(2.5).timeout
	var out := {"name": pose[0], "stance": pose[1], "yaw": pose[2], "pitch": pose[3], "ads": p.ads}
	out.merge(_camera_now(p))
	if bool(pose[4]):
		out["ads_fov"] = float(p.weapon().def.ads_fov)
		p.toggle_ads()
	return out


## Where the body, the rig, the spring arm and the camera are now.
func _camera_now(p: Variant) -> Dictionary:
	var cam: Camera3D = p.camera
	var spring: SpringArm3D = p.spring
	var rig: Node3D = p.rig
	return {"feet": _v3(p.global_position), "head": _v3(rig.global_position), "pivot": _v3(spring.position),
		"spring_length": spring.spring_length, "hit_length": spring.get_hit_length(),
		"camera": _v3(cam.global_position), "forward": _v3(-cam.global_basis.z), "up": _v3(cam.global_basis.y),
		"fov": cam.fov}


## One wall pose (WALL_POSES): its walls round WALL_AT, the pose there, the head's hit zone and whether the own
## model shows; the walls go again. Stops the script if the pose no longer shows the pull-in it was built for.
func _wall_pose(p: Variant, stage: Node3D, pose: Array) -> Dictionary:
	var walls := Node3D.new()
	walls.name = "CameraWalls"
	stage.add_child(walls)
	var rows := []
	for w: Array in pose[4]:
		_box(walls, WALL_AT + (w[0] as Vector3), w[1], 0.0)
		rows.append({"center": _v3(w[0]), "size": _v3(w[1])})
	var out := await _pose(p, [pose[0], pose[1], pose[2], pose[3], false], WALL_AT)
	out["walls"] = rows
	out["head_position"] = _v3(p.head_position())
	out["model_visible"] = p.model.visible
	var pivot: Vector3 = p.spring.position
	var pulled := pivot.x < float(player_gd.CAM_SHOULDER) * 0.99
	var short := float(out.hit_length) < float(out.spring_length) * 0.99
	var shows: bool = {"wall_right": pulled and not short, "wall_behind": short and not pulled,
		"boxed_in": pulled and short and not out.model_visible,
		"crouch_turned_corner": pulled and short and not out.model_visible}[pose[0]]
	if not shows or _vec(out.feet).distance_to(WALL_AT) > 0.001:
		_fail("wall pose %s does not show its pull-in: %s" % [pose[0], str(out)])
	walls.queue_free()
	await physics_frame
	return out


## The free look (FREE_LOOK): the eye button down and its drags, held 2.5 s (the camera stays round), then let go
## for 2.5 s (it eases back behind the shoulder).
func _free_look(p: Variant) -> Dictionary:
	p.reset_for_round(CAM_AT, float(FREE_LOOK.yaw))
	p.set_stance(fighter_gd.Stance[FREE_LOOK.stance], true)
	p.aim_pitch = float(FREE_LOOK.pitch)
	p.start_free_look()
	var after := []
	for d: Array in FREE_LOOK.drags:
		p.add_free_look(Vector2(float(d[0]), float(d[1])))
		after.append([p._free.x, p._free.y])
	await create_timer(2.5).timeout
	var held := _camera_now(p)
	held["free"] = [p._free.x, p._free.y]
	held["free_looking"] = p.is_free_looking()
	if float(held.hit_length) < float(held.spring_length) * 0.999:
		_fail("free look: the held camera touches something (FREE_LOOK keeps it clear): %s" % str(held))
	p.end_free_look()
	await create_timer(2.5).timeout
	var released := _camera_now(p)
	released["free"] = [p._free.x, p._free.y]
	released["free_looking"] = p.is_free_looking()
	return {"stance": FREE_LOOK.stance, "yaw": FREE_LOOK.yaw, "pitch": FREE_LOOK.pitch, "drags": FREE_LOOK.drags,
		"free_after_each": after, "aim_yaw": p.aim_yaw, "aim_pitch": p.aim_pitch, "held": held, "released": released}


## The look strokes (LOOK_STROKES): the aim after each move.
func _look_strokes(p: Variant) -> Array:
	var out := []
	for s: Array in LOOK_STROKES:
		p.reset_for_round(CAM_AT, YAW)
		p.aim_pitch = 0.0
		var fire := bool(s[1])
		p.look_begin(fire)
		var aims := []
		for m: Array in s[2]:
			p.add_look(Vector2(float(m[0]), float(m[1])), fire)
			aims.append([p.aim_yaw, p.aim_pitch])
		if not fire:
			p.look_end()
		out.append({"name": s[0], "from_fire": fire, "yaw": YAW, "pitch": 0.0, "moves": s[2], "aims": aims})
	return out


# ---------------------------------------------------------------- helpers

func _box(parent: Node, center: Vector3, size: Vector3, yaw: float) -> void:
	_box_xf(parent, "", Transform3D(Basis(Vector3.UP, yaw), center), size)


## A box collider on LAYER_WORLD at `xf` (placed before it enters the space), and its stage row: name, centre,
## size and its basis's columns as the engine keeps them.
func _box_xf(parent: Node, box_name: String, xf: Transform3D, size: Vector3) -> Dictionary:
	var body := StaticBody3D.new()
	body.collision_layer = int(fighter_gd.LAYER_WORLD)
	body.collision_mask = 0
	var cs := CollisionShape3D.new()
	var bs := BoxShape3D.new()
	bs.size = size
	cs.shape = bs
	body.add_child(cs)
	body.transform = xf
	parent.add_child(body)
	var b := body.transform.basis
	return {"name": box_name, "center": _v3(body.transform.origin), "size": _v3(size), "axes": [_v3(b.x), _v3(b.y), _v3(b.z)]}


## The 3D physics server the runs ran on. The game leaves physics/3d/physics_engine at "DEFAULT"; which server
## that is shows in a space's contact recycle radius: Godot's own physics keeps one, Jolt ignores it.
func _physics_server() -> String:
	var setting := str(ProjectSettings.get_setting("physics/3d/physics_engine"))
	var space := PhysicsServer3D.space_create()
	PhysicsServer3D.space_set_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS, 0.02)
	var kept := is_equal_approx(PhysicsServer3D.space_get_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS), 0.02)
	PhysicsServer3D.free_rid(space)
	return "%s: %s" % [setting, "GodotPhysics3D" if kept else "Jolt Physics"]


static func _v3(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


static func _vec(a: Array) -> Vector3:
	return Vector3(float(a[0]), float(a[1]), float(a[2]))


func _write(dir: String, file_name: String, data: Dictionary) -> void:
	var f := FileAccess.open(dir.path_join(file_name), FileAccess.WRITE)
	if f == null:
		_fail("cannot write %s: %s" % [file_name, error_string(FileAccess.get_open_error())])
		return
	f.store_string(_json(data, "") + "\n")
	f.close()
	print("make_motion wrote ", file_name)


## JSON with full double precision (shortest round trip) and one line per list of plain values (a vector, a
## tick), so a diff shows what changed.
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
