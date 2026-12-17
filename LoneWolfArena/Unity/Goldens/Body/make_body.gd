extends SceneTree
## unity/sp-body: the goldens of the fighters' SOLID BODIES, made by the real Godot game at the pin 09a2671 (branch
## integ/fix-godot: scripts/fighter.gd runs as it is, its body rules on). Two files, read by the Unity tests
## (FighterBodiesGoldenTests, engine-free, under dotnet and in the Editor):
##   body_plans.json  fighter.gd stance_plan() and set_stance() asked once, the bodies still: a fighter ("me") at
##                    its feet and stance, the map's boxes and the other fighters round it as given, then the plan
##                    for a stance (where its feet go, the way it lies, its lean; empty: no room) or a stance change
##                    (refused or taken, where it put the feet, the drawn body's ease). Lying beside a wall, a crate
##                    and other fighters, in a corner, in a dead end, under low roofs, on a slope, a knock (forced).
##   body_runs.json   2 to 4 fighters (the base Fighter: no brain, driven by the inputs here) moving for a second or
##                    two on a flat floor with boxes: walking into a standing body, head on, pile-ups of 3 and 4, team
##                    mates, a frozen dummy, lying down beside a wall or a fighter, walking into a lying body, a
##                    corner, a jump under a low roof (refused); a fighter that dies (die(): off LAYER_BODY, its mask
##                    LAYER_WORLD, both deferred to the end of the physics frame) walked over standing and lying, in a
##                    pile-up, and a shield wall put down over a body as it dies and after. Every fighter's feet,
##                    velocity, floor contact, stance and lying yaw after every physics tick (60 a second), the stance
##                    changes' answers and the refusals (stance_refused).
## Godot space throughout: right-handed, -Z forward, Y up, radians (GodotSpace converts in the tests).
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file.
## The game's scripts are loaded only at run time (load()): a -s script is compiled before the autoloads exist.
## The fighters are fighter.gd's own class (player.gd and bot.gd add their input and brain; the body rules are
## fighter.gd's): each joins the "fighters" group as player.gd and bot.gd do, so the others find it.

const PIN := "09a2671"
const SETTLE := 10                      # idle ticks after the resets: every run starts on its floor, at rest
const POOL := 4                         # fighters made once; the ones a case does not use wait far away
const PARK := Vector3(150.0, 0.0, 150.0)
const ROW_COLUMNS := ["x", "y", "z", "vx", "vy", "vz", "floor", "stance", "prone_yaw"]

## The stance plans and changes. Each case at its own spot `at` (boxes and fighters given round it: [offset from
## `at`, size, yaw] boxes on LAYER_WORLD; "me" [offset, stance, aim_yaw]; "others" [[offset, stance, aim_yaw (the
## way a lying one lies)], ...]), then "ask": ["plan", stance, most] (stance_plan(stance, most)) or ["set", stance,
## instant, force] (set_stance). "turn": me.body_turn (the drawn body off the aim), "floor_n": me._floor_n (the
## floor's normal the lean follows; default up). "expect" (not written out): what the case was built to show (the
## answer, how far the feet moved, whether it lies turned or straight, leaning, no room); a case that no longer shows
## it stops the script instead of writing a golden that shows nothing.
## Lying facing yaw 0 (-Z) the body reaches 0.65 m ahead, 1.21 m behind, 0.30 m left and 0.53 m right of its feet.
const PLANS := [
	{"name": "prone_open", "at": Vector3(-60.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.4],
		"ask": ["plan", "PRONE", 0.09], "expect": {"moved": [0.0, 0.0], "straight": true}},
	# a wall 0.48 m right: the head pad (0.53 m right) is 5 cm in it: a nudge left
	{"name": "prone_wall_right", "at": Vector3(-50.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(0.98, 1.5, 0.0), Vector3(1.0, 3.0, 4.0), 0.0]],
		"ask": ["plan", "PRONE", 0.09], "expect": {"moved": [0.04, 0.07], "straight": true}},
	# a wall 0.55 m ahead: the head pad 10 cm in it, more than NUDGE_MAX: it lies turned
	{"name": "prone_wall_ahead", "at": Vector3(-40.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(0.0, 1.5, -1.05), Vector3(4.0, 3.0, 1.0), 0.0]], "ask": ["plan", "PRONE", 0.09],
		"expect": {"turned": true}},
	# a 1.2 m crate 0.9 m behind: the feet pad 31 cm in it
	{"name": "prone_crate_behind", "at": Vector3(-30.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(0.0, 0.6, 1.5), Vector3(1.2, 1.2, 1.2), 0.0]], "ask": ["plan", "PRONE", 0.09],
		"expect": {"turned": true}},
	# the same crate turned 0.5 rad about Y, the body facing off the axes
	{"name": "prone_crate_turned", "at": Vector3(-20.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.7],
		"boxes": [[Vector3(-0.4, 0.6, 1.3), Vector3(1.2, 1.2, 1.2), 0.5]], "ask": ["plan", "PRONE", 0.09]},
	# a fighter standing 0.75 m right: the head pad 2 cm in its capsule
	{"name": "prone_beside_standing", "at": Vector3(-10.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"others": [[Vector3(0.75, 0.0, 0.0), "STAND", 0.0]], "ask": ["plan", "PRONE", 0.09],
		"expect": {"moved": [0.005, 0.05], "straight": true}},
	# a fighter lying 0.7 m right, the same way: the head pad 2 cm in its capsule
	{"name": "prone_beside_prone", "at": Vector3(0.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"others": [[Vector3(0.7, 0.0, 0.0), "PRONE", 0.0]], "ask": ["plan", "PRONE", 0.09],
		"expect": {"moved": [0.005, 0.05], "straight": true}},
	# a fighter lying across behind: its body is where the legs would go
	{"name": "prone_across_lying", "at": Vector3(10.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"others": [[Vector3(0.6, 0.0, 1.0), "PRONE", -PI * 0.5]], "ask": ["plan", "PRONE", 0.09]},
	# an inside corner: walls 0.45 m right and 0.6 m ahead
	{"name": "prone_corner", "at": Vector3(20.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(0.95, 1.5, 0.0), Vector3(1.0, 3.0, 4.0), 0.0], [Vector3(0.0, 1.5, -1.1), Vector3(4.0, 3.0, 1.0), 0.0]],
		"ask": ["plan", "PRONE", 0.09]},
	# a corridor 1 m wide across the way it faces: it lies along the corridor, nudged off the near wall
	{"name": "prone_corridor_across", "at": Vector3(30.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(0.0, 1.5, -1.0), Vector3(6.0, 3.0, 1.0), 0.0], [Vector3(0.0, 1.5, 1.0), Vector3(6.0, 3.0, 1.0), 0.0]],
		"ask": ["plan", "PRONE", 0.09], "expect": {"turned": true}},
	# a crate on the left and a fighter on the right
	{"name": "prone_crate_and_fighter", "at": Vector3(40.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(-0.95, 0.6, 0.2), Vector3(1.2, 1.2, 1.2), 0.0]], "others": [[Vector3(0.72, 0.0, 0.3), "STAND", 1.0]],
		"ask": ["plan", "PRONE", 0.09]},
	# a dead end 1 m wide, closed 0.5 m behind: no room within NUDGE_MAX (refused) ...
	{"name": "prone_dead_end", "at": Vector3(50.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(-1.0, 1.5, 0.0), Vector3(1.0, 3.0, 3.0), 0.0], [Vector3(1.0, 1.5, 0.0), Vector3(1.0, 3.0, 3.0), 0.0],
			[Vector3(0.0, 1.5, 1.0), Vector3(3.0, 3.0, 1.0), 0.0]],
		"ask": ["plan", "PRONE", 0.09], "expect": {"empty": true}},
	# ... a knock there (forced) looks farther (FORCE_REACH) ...
	{"name": "knock_dead_end", "at": Vector3(60.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(-1.0, 1.5, 0.0), Vector3(1.0, 3.0, 3.0), 0.0], [Vector3(1.0, 1.5, 0.0), Vector3(1.0, 3.0, 3.0), 0.0],
			[Vector3(0.0, 1.5, 1.0), Vector3(3.0, 3.0, 1.0), 0.0]],
		"ask": ["set", "PRONE", true, true], "expect": {"ok": true, "moved": [0.1, 1.5]}},
	# ... and a knock boxed in on every side lies where it is
	{"name": "knock_boxed_in", "at": Vector3(70.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(-1.0, 1.5, 0.0), Vector3(1.0, 3.0, 3.0), 0.0], [Vector3(1.0, 1.5, 0.0), Vector3(1.0, 3.0, 3.0), 0.0],
			[Vector3(0.0, 1.5, 1.0), Vector3(3.0, 3.0, 1.0), 0.0], [Vector3(0.0, 1.5, -1.0), Vector3(3.0, 3.0, 1.0), 0.0]],
		"ask": ["set", "PRONE", true, true], "expect": {"ok": true, "moved": [0.0, 0.0]}},
	# a prone refused (not forced) in the same box
	{"name": "prone_boxed_in", "at": Vector3(80.0, 0.0, -60.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(-1.0, 1.5, 0.0), Vector3(1.0, 3.0, 3.0), 0.0], [Vector3(1.0, 1.5, 0.0), Vector3(1.0, 3.0, 3.0), 0.0],
			[Vector3(0.0, 1.5, 1.0), Vector3(3.0, 3.0, 1.0), 0.0], [Vector3(0.0, 1.5, -1.0), Vector3(3.0, 3.0, 1.0), 0.0]],
		"ask": ["set", "PRONE", false, false], "expect": {"ok": false}},
	# crouched under a roof 1.4 m clear: standing up is refused (the head-room ray), and no plan stands it there
	{"name": "stand_under_roof", "at": Vector3(-60.0, 0.0, -45.0), "me": [Vector3.ZERO, "CROUCH", 0.3],
		"boxes": [[Vector3(0.0, 1.55, 0.0), Vector3(3.0, 0.3, 3.0), 0.0]], "ask": ["set", "STAND", false, false],
		"expect": {"ok": false}},
	{"name": "stand_plan_under_roof", "at": Vector3(-50.0, 0.0, -45.0), "me": [Vector3.ZERO, "CROUCH", 0.3],
		"boxes": [[Vector3(0.0, 1.55, 0.0), Vector3(3.0, 0.3, 3.0), 0.0]], "ask": ["plan", "STAND", 0.09],
		"expect": {"empty": true}},
	# lying under a roof 1.0 m clear: a crouch is refused
	{"name": "crouch_under_low_roof", "at": Vector3(-40.0, 0.0, -45.0), "me": [Vector3.ZERO, "PRONE", -0.8],
		"boxes": [[Vector3(0.0, 1.15, 0.0), Vector3(4.0, 0.3, 4.0), 0.0]], "ask": ["set", "CROUCH", false, false],
		"expect": {"ok": false}},
	# crouched 0.70 m from a standing fighter (already 2 cm in it): standing up nudges it out
	{"name": "stand_beside_fighter", "at": Vector3(-30.0, 0.0, -45.0), "me": [Vector3.ZERO, "CROUCH", 0.0],
		"others": [[Vector3(0.0, 0.0, -0.70), "STAND", 0.0]], "ask": ["set", "STAND", false, false],
		"expect": {"ok": true, "moved": [0.01, 0.05]}},
	# lying 0.4 m from a wall, getting up: the capsule fits, nothing moves
	{"name": "stand_from_prone_by_wall", "at": Vector3(-20.0, 0.0, -45.0), "me": [Vector3.ZERO, "PRONE", 1.2],
		"boxes": [[Vector3(-0.9, 1.5, 0.0), Vector3(1.0, 3.0, 4.0), 0.0]], "ask": ["set", "STAND", false, false],
		"expect": {"ok": true, "moved": [0.0, 0.0]}},
	# the drawn body turned off the aim (body_turn): it lies the way it is drawn facing
	{"name": "prone_body_turned", "at": Vector3(-10.0, 0.0, -45.0), "me": [Vector3.ZERO, "STAND", 2.9], "turn": 0.6,
		"ask": ["plan", "PRONE", 0.09]},
	# on a slope (the floor's normal as _update_lean leaves it): it lies leaning, and beside a wall (the feet 0.5 m
	# over the flat floor box, which a leaning body's pads would reach into: the plans ask nothing of the floor)
	{"name": "prone_slope", "at": Vector3(0.0, 0.0, -45.0), "me": [Vector3(0.0, 0.5, 0.0), "STAND", 0.5],
		"floor_n": Vector3(0.25, 0.95, -0.12), "ask": ["plan", "PRONE", 0.09], "expect": {"leans": true}},
	{"name": "prone_slope_wall", "at": Vector3(10.0, 0.0, -45.0), "me": [Vector3(0.0, 0.5, 0.0), "STAND", 0.0],
		"floor_n": Vector3(-0.3, 0.95, 0.0), "boxes": [[Vector3(0.98, 1.5, 0.0), Vector3(1.0, 3.0, 4.0), 0.0]],
		"ask": ["plan", "PRONE", 0.09]},
	# a stance change set: the plan's nudge moves the feet, the drawn body eases from where it was
	{"name": "prone_set_wall_right", "at": Vector3(20.0, 0.0, -45.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"boxes": [[Vector3(0.98, 1.5, 0.0), Vector3(1.0, 3.0, 4.0), 0.0]], "ask": ["set", "PRONE", false, false],
		"expect": {"ok": true, "moved": [0.04, 0.07]}},
	# three standing fighters round it: no room to lie at all
	{"name": "prone_in_a_crowd", "at": Vector3(30.0, 0.0, -45.0), "me": [Vector3.ZERO, "STAND", 0.0],
		"others": [[Vector3(0.0, 0.0, -0.75), "STAND", 0.0], [Vector3(0.0, 0.0, 0.75), "STAND", 0.0],
			[Vector3(0.75, 0.0, 0.0), "STAND", 0.0]], "ask": ["plan", "PRONE", 0.09]},
]

## The runs: each at its spot `at`, boxes as the plans', fighters [offset, yaw, team, frozen] (tree order: the
## order fighter.gd's _physics_process runs them each tick), `ticks` physics ticks after SETTLE idle ones.
## Inputs [tick, fighter, kind, args...], applied in order just before that tick's _physics_process: "move" x y
## (move_dir), "yaw" a (aim_yaw), "stance" STAND|CROUCH|PRONE (set_stance: its answer is recorded), "jump"
## (want_jump: on the floor it jumps, or from a crouch or prone stands up, or is refused: stance_refused),
## "sprint" (sprinting = true: the tick drops it again where it may not sprint), "die" (die(null): at the frame's
## start, before any fighter's _physics_process), "wall" cx cy cz sx sy sz yaw (a box on LAYER_SHIELD, as a shield
## wall's, put down there, in world coordinates; the fighter field unused: -1). "own_boxes": boxes as "boxes",
## but put down as the run starts, so the runs before it meet the same broadphase (written out with its boxes).
## "expect" (not written out): [tick, fighter, column, low, high], what the run must show (a row's value in range).
const RUNS := [
	{"name": "walk_into_standing", "at": Vector3(-60.0, 0.0, 0.0), "ticks": 60,
		"fighters": [[Vector3(0.0, 0.0, 2.0), 0.0, -1, false], [Vector3.ZERO, 0.0, -1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0]],
		"expect": [[59, 0, "z", 0.715, 0.725], [59, 0, "vz", -0.001, 0.001]]},
	{"name": "walk_past_standing", "at": Vector3(-50.0, 0.0, 0.0), "ticks": 60,
		"fighters": [[Vector3(0.3, 0.0, 2.0), 0.0, -1, false], [Vector3.ZERO, 0.0, -1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0]]},
	{"name": "head_on", "at": Vector3(-40.0, 0.0, 0.0), "ticks": 90,
		"fighters": [[Vector3(0.0, 0.0, 2.0), 0.0, -1, false], [Vector3(0.05, 0.0, -2.0), PI, -1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0], [0, 1, "move", 0.0, 1.0]],
		"expect": [[89, 0, "vz", -0.001, 0.001], [89, 1, "vz", -0.001, 0.001]]},
	{"name": "pileup_3", "at": Vector3(-30.0, 0.0, 0.0), "ticks": 90,
		"fighters": [[Vector3(0.0, 0.0, 2.5), 0.0, -1, false], [Vector3(2.165, 0.0, -1.25), PI * 2.0 / 3.0, -1, false],
			[Vector3(-2.165, 0.0, -1.25), -PI * 2.0 / 3.0, -1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0], [0, 1, "move", 0.0, 1.0], [0, 2, "move", 0.0, 1.0]]},
	{"name": "pileup_4", "at": Vector3(-20.0, 0.0, 0.0), "ticks": 90,
		"fighters": [[Vector3(0.0, 0.0, 2.5), 0.0, -1, false], [Vector3(2.5, 0.0, 0.1), PI * 0.5, -1, false],
			[Vector3(0.1, 0.0, -2.5), PI, -1, false], [Vector3(-2.5, 0.0, 0.0), -PI * 0.5, -1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0], [0, 1, "move", 0.0, 1.0], [0, 2, "move", 0.0, 1.0], [0, 3, "move", 0.0, 1.0]]},
	{"name": "team_mates_cross", "at": Vector3(-10.0, 0.0, 0.0), "ticks": 90,
		"fighters": [[Vector3(0.0, 0.0, 2.0), 0.0, 0, false], [Vector3(2.0, 0.0, 0.0), PI * 0.5, 0, false],
			[Vector3(-1.5, 0.0, -1.5), -PI * 0.75, 1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0], [0, 1, "move", 0.0, 1.0], [10, 2, "move", 0.0, 0.5]]},
	{"name": "sprint_into_dummy", "at": Vector3(0.0, 0.0, 0.0), "ticks": 60,
		"fighters": [[Vector3(-0.2, 0.0, 3.0), 0.0, 0, false], [Vector3.ZERO, 0.0, 1, true]],
		"inputs": [[0, 0, "sprint"], [0, 0, "move", 0.0, 1.0]]},
	{"name": "prone_crawl_by_wall", "at": Vector3(10.0, 0.0, 0.0), "ticks": 90,
		"boxes": [[Vector3(0.98, 1.5, -2.0), Vector3(1.0, 3.0, 8.0), 0.0]],
		"fighters": [[Vector3.ZERO, 0.1, -1, false]],
		"inputs": [[0, 0, "stance", "PRONE"], [30, 0, "move", 0.0, 1.0], [60, 0, "yaw", 0.5]]},
	{"name": "prone_beside_fighter", "at": Vector3(20.0, 0.0, 0.0), "ticks": 90,
		"fighters": [[Vector3.ZERO, 0.0, -1, false], [Vector3(0.75, 0.0, 0.0), 0.0, -1, false]],
		"inputs": [[2, 0, "stance", "PRONE"], [40, 1, "move", -1.0, 0.0]]},
	{"name": "walk_into_lying", "at": Vector3(30.0, 0.0, 0.0), "ticks": 90,
		"fighters": [[Vector3.ZERO, PI * 0.5, -1, false], [Vector3(-0.3, 0.0, -2.2), 0.0, -1, false]],
		"inputs": [[0, 0, "stance", "PRONE"], [30, 1, "yaw", PI], [30, 1, "move", 0.0, 1.0]],
		"expect": [[89, 0, "stance", 2, 2], [89, 1, "z", -0.95, -0.8]]},
	{"name": "corner_push", "at": Vector3(40.0, 0.0, 0.0), "ticks": 90,
		"boxes": [[Vector3(1.5, 1.5, 0.0), Vector3(1.0, 3.0, 4.0), 0.0], [Vector3(0.0, 1.5, -1.5), Vector3(4.0, 3.0, 1.0), 0.0]],
		"fighters": [[Vector3(-1.0, 0.0, 1.0), -PI * 0.25, -1, false], [Vector3(-0.2, 0.0, 1.5), -PI * 0.15, -1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0], [0, 1, "move", 0.0, 1.0]]},
	{"name": "jump_under_roof", "at": Vector3(50.0, 0.0, 0.0), "ticks": 90,
		"boxes": [[Vector3(0.0, 1.55, -2.0), Vector3(3.0, 0.3, 3.0), 0.0]],
		"fighters": [[Vector3.ZERO, 0.0, -1, false]],
		"inputs": [[0, 0, "stance", "CROUCH"], [5, 0, "move", 0.0, 1.0], [50, 0, "move", 0.0, 0.0], [60, 0, "jump"],
			[70, 0, "stance", "STAND"]], "expect": [[89, 0, "stance", 1, 1], [89, 0, "z", -1.3, -1.0]]},
	{"name": "prone_in_corner", "at": Vector3(60.0, 0.0, 0.0), "ticks": 90,
		"boxes": [[Vector3(1.0, 1.5, 0.0), Vector3(1.0, 3.0, 4.0), 0.0], [Vector3(0.0, 1.5, -1.0), Vector3(4.0, 3.0, 1.0), 0.0]],
		"fighters": [[Vector3(-0.5, 0.0, 0.6), -PI * 0.25, -1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0], [30, 0, "move", 0.0, 0.0], [32, 0, "stance", "PRONE"], [60, 0, "yaw", -PI * 0.75]]},
	## (the deaths last: their walls stay in the space, after every other run)
	{"name": "die_walked_over", "at": Vector3(70.0, 0.0, 0.0), "ticks": 90,
		"fighters": [[Vector3(0.0, 0.0, 2.0), 0.0, -1, false], [Vector3.ZERO, 0.0, -1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0], [40, 1, "die"]],
		"expect": [[39, 0, "z", 0.715, 0.725], [40, 0, "z", 0.715, 0.725], [41, 0, "z", 0.6, 0.714],
			[89, 0, "z", -9.0, -1.0], [89, 1, "z", -0.0001, 0.0001], [89, 1, "x", 69.9999, 70.0001]]},
	{"name": "die_lying_walked_over", "at": Vector3(80.0, 0.0, 0.0), "ticks": 110,
		"fighters": [[Vector3.ZERO, 0.0, -1, false], [Vector3(1.5, 0.0, 0.6), PI * 0.5, -1, false]],
		"inputs": [[0, 0, "stance", "PRONE"], [10, 1, "move", 0.0, 1.0], [50, 0, "die"]],
		"expect": [[49, 0, "stance", 2, 2], [49, 1, "x", 80.3, 81.2], [109, 1, "x", 70.0, 79.0],
			[109, 0, "x", 79.9999, 80.0001]]},
	{"name": "die_in_pileup", "at": Vector3(90.0, 0.0, 0.0), "ticks": 90,
		"fighters": [[Vector3(0.0, 0.0, 2.5), 0.0, -1, false], [Vector3(2.165, 0.0, -1.25), PI * 2.0 / 3.0, -1, false],
			[Vector3(-2.165, 0.0, -1.25), -PI * 2.0 / 3.0, -1, false]],
		"inputs": [[0, 0, "move", 0.0, 1.0], [0, 1, "move", 0.0, 1.0], [0, 2, "move", 0.0, 1.0], [45, 0, "die"]]},
	## (a floor of its own, its top the big floor's: in the tick a wall is put down over a body, the wall's contact
	## takes it off the floor and the floor snap's sweep is judged against the floor boxes; the 400 m one alone, 100 m
	## from its middle, is too big for the sweep's GJK at float precision, which lets the body sink 0.26 m into it for
	## a tick, Godot's own, and a float's rounding elsewhere sinks it otherwise)
	{"name": "die_under_wall", "at": Vector3(100.0, 0.0, 0.0), "ticks": 40,
		"own_boxes": [[Vector3(1.5, -0.5, 0.0), Vector3(8.0, 1.0, 6.0), 0.0]],
		"fighters": [[Vector3.ZERO, 0.0, -1, false], [Vector3(3.0, 0.0, 0.0), 0.0, -1, false]],
		"inputs": [[5, 0, "die"], [5, -1, "wall", 100.25, 1.0, 0.0, 0.12, 2.0, 3.0, 0.0], [5, 1, "die"],
			[10, -1, "wall", 103.25, 1.0, 0.0, 0.12, 2.0, 3.0, 0.0]],
		"expect": [[5, 0, "x", 90.0, 99.95], [5, 0, "y", -0.01, 0.01], [39, 0, "y", -0.001, 0.001],
			[39, 1, "x", 102.9999, 103.0001]]},
]

var fighter_gd
var weapons_gd
var _stage: Node3D
var _pool: Array = []
var _refused := {}
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_body: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
		quit(2)
		return
	_run()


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
	printerr("make_body FAIL: ", why)


func _run() -> void:
	await process_frame
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_body.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	fighter_gd = load("res://scripts/fighter.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	for s: Variant in [fighter_gd, weapons_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	if Engine.physics_ticks_per_second != 60:
		_fail("physics_ticks_per_second is %d, the game runs 60" % Engine.physics_ticks_per_second)
	var head := {"pin": PIN, "branch": "integ/fix-godot", "godot": Engine.get_version_info().string,
		"space": "godot (right-handed, -Z forward, Y up, radians)", "physics_engine": _physics_server()}
	var consts := {}
	for key: String in ["BODY_RADIUS", "PRONE_RADIUS", "PRONE_PAD_R", "PRONE_PADS", "PRONE_TURNS", "PRONE_TURN_RATE",
			"FIT_SLOP", "NUDGE_MAX", "FORCE_REACH", "SOFT_PUSH", "NEAR", "EASE_S", "TILT_MIN", "STAND_HEIGHT",
			"CROUCH_HEIGHT", "PRONE_HEIGHT", "LAYER_WORLD", "LAYER_BODY", "MASK_ROOM"]:
		var v: Variant = fighter_gd.get(key)
		if v is Array:
			var flat := []
			for e: Variant in v:
				flat.append(_v3(e) if e is Vector3 else e)
			v = flat
		consts[key] = v
	head["constants"] = consts
	head["box_note"] = "boxes: center and size in metres (world), yaw about +Y (radians); on LAYER_WORLD; the floor is a box whose top is y = 0"
	var stage := Node3D.new()
	stage.name = "Stage"
	root.add_child(stage)
	_stage = stage
	var floor_box := [Vector3(0.0, -1.0, 0.0), Vector3(400.0, 2.0, 400.0), 0.0]
	_box(stage, floor_box)
	head["floor"] = _box_row(floor_box, Vector3.ZERO)
	for i in POOL:
		var f: Variant = fighter_gd.new()
		f.name = "F%d" % i
		stage.add_child(f)
		f.global_position = PARK + Vector3(5.0 * i, 0.0, 0.0)
		f.setup_fighter("default", weapons_gd.DEFAULT_PICK)
		f.add_to_group("fighters")            # (player.gd and bot.gd join it in _ready)
		f.stance_refused.connect(_on_refused.bind(i))
		_pool.append(f)
	for c: Dictionary in PLANS:
		for b: Array in c.get("boxes", []):
			_box(stage, [c.at + b[0], b[1], b[2]])
	for r: Dictionary in RUNS:
		for b: Array in r.get("boxes", []):
			_box(stage, [r.at + b[0], b[1], b[2]])
	await physics_frame
	await physics_frame
	var plans := head.duplicate()
	plans["source"] = "scripts/fighter.gd stance_plan(s, most) (_lie_facing, _tilt_for, _find_room, _overlaps, _way_clear) and set_stance(s, instant, force) (the head-room ray, FORCE_REACH, the nudge and its ease)"
	plans["case_note"] = "me: the asking fighter (feet, stance 0 STAND 1 CROUCH 2 PRONE, aim_yaw, body_turn, prone_yaw, tilt = _prone_tilt, floor_n = _floor_n); others: the fighters round it (feet, stance, prone_yaw; tilt zero), still; ask: [\"plan\", stance, most] or [\"set\", stance, instant, force]; plan: {pos, yaw, tilt} or {} (no room); set: {ok, feet, stance, prone_yaw, tilt, ease_off} after it"
	var cases := []
	for c: Dictionary in PLANS:
		cases.append(await _plan_case(stage, c))
	plans["cases"] = cases
	var runs := head.duplicate()
	runs["source"] = "scripts/fighter.gd _physics_process (move_and_slide, then _keep_apart and _keep_out_of_room: bodies_on), set_stance, stance_plan, _turn_prone, _update_lean; the fighters are fighter.gd's own (no brain), in the \"fighters\" group"
	runs["row_columns"] = ROW_COLUMNS
	runs["row_note"] = "first: each fighter after the resets (reset_for_round(feet, yaw) in tree order) and %d idle ticks; rows[i]: each fighter after physics tick i, whose inputs came just before it; floor = is_on_floor(), stance 0 STAND 1 CROUCH 2 PRONE" % SETTLE
	runs["input_note"] = "inputs: [tick, fighter, kind, args...], applied in order just before physics tick `tick`; move x y: move_dir; yaw a: aim_yaw; stance S: set_stance(S) (answers: [tick, fighter, true|false]); jump: want_jump = true; sprint: sprinting = true; die: die(null) (its layer and mask set_deferred: from the end of that tick); wall cx cy cz sx sy sz yaw: a box on LAYER_SHIELD put down there (world coordinates, size; the fighter field -1)"
	var done := []
	for r: Dictionary in RUNS:
		done.append(await _drive(r))
	runs["runs"] = done
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	_write(out, "body_plans.json", plans)
	_write(out, "body_runs.json", runs)
	quit(1 if _failed else 0)


func _on_refused(_s: int, i: int) -> void:
	_refused[i] = true


## Every pool fighter back to the start of a round: the case's ones at their spots, the rest parked far apart.
func _place(spots: Array) -> void:
	for i in POOL:
		var f: Variant = _pool[i]
		f.set_physics_process(true)
		f.frozen = false
		f.team = -1
		f.bodies_on = true
		f.reset_for_round(PARK + Vector3(5.0 * i, 0.0, 0.0), 0.0)
	for i in spots.size():
		var s: Array = spots[i]
		_pool[i].reset_for_round(s[0], float(s[1]))


## One stance plan or change (PLANS): the bodies placed and still, then the question.
func _plan_case(stage: Node3D, c: Dictionary) -> Dictionary:
	var at: Vector3 = c.at
	var me_in: Array = c.me
	var spots := [[at + me_in[0], float(me_in[2])]]
	for o: Array in c.get("others", []):
		spots.append([at + o[0], float(o[2])])
	_place(spots)
	var people: Array = [me_in] + (c.get("others", []) as Array)
	for i in people.size():
		var f: Variant = _pool[i]
		var st: int = fighter_gd.Stance[String(people[i][1])]
		if st != f.stance:
			f.bodies_on = false               # (placed as given: no room search)
			f.set_stance(st, true, true)
			f.bodies_on = true
	var me: Variant = _pool[0]
	me.body_turn = float(c.get("turn", 0.0))
	me._floor_n = (c.get("floor_n", Vector3.UP) as Vector3).normalized()
	for f: Variant in _pool:
		f.set_physics_process(false)        # (still: nothing moves while the question is asked)
	await physics_frame
	await physics_frame
	var row := {"name": c.name}
	var boxes := []
	for b: Array in c.get("boxes", []):
		boxes.append(_box_row(b, at))
	row["boxes"] = boxes
	row["me"] = {"feet": _v3(me.global_position), "stance": int(me.stance), "aim_yaw": me.aim_yaw, "body_turn": me.body_turn,
		"prone_yaw": me.prone_yaw, "tilt": _v3(me._prone_tilt), "floor_n": _v3(me._floor_n)}
	var others := []
	for i in range(1, people.size()):
		var f: Variant = _pool[i]
		others.append({"feet": _v3(f.global_position), "stance": int(f.stance), "prone_yaw": f.prone_yaw})
	row["others"] = others
	var ask: Array = c.ask
	var st: int = fighter_gd.Stance[String(ask[1])]
	var from: Vector3 = me.global_position
	var face: float = me._lie_facing()
	var moved := 0.0
	var turned := false
	if ask[0] == "plan":
		row["ask"] = ["plan", st, float(ask[2])]
		var plan: Dictionary = me.stance_plan(st, float(ask[2]))
		if plan.is_empty():
			row["plan"] = {}
		else:
			row["plan"] = {"pos": _v3(plan.pos), "yaw": plan.yaw, "tilt": _v3(plan.tilt)}
			moved = Vector2((plan.pos as Vector3).x - from.x, (plan.pos as Vector3).z - from.z).length()
			turned = absf(wrapf(float(plan.yaw) - face, -PI, PI)) > 0.001
		var ex: Dictionary = c.get("expect", {})
		if ex.has("empty") and plan.is_empty() != bool(ex.empty):
			_fail("plan %s: empty is %s" % [c.name, plan.is_empty()])
		if ex.has("leans") and (plan.is_empty() or (plan.tilt as Vector3) == Vector3.ZERO):
			_fail("plan %s: it does not lean" % c.name)
	else:
		row["ask"] = ["set", st, bool(ask[2]), bool(ask[3])]
		var ok: bool = me.set_stance(st, bool(ask[2]), bool(ask[3]))
		row["set"] = {"ok": ok, "feet": _v3(me.global_position), "stance": int(me.stance), "prone_yaw": me.prone_yaw,
			"tilt": _v3(me._prone_tilt), "ease_off": _v3(me._ease_off)}
		moved = Vector2(me.global_position.x - from.x, me.global_position.z - from.z).length()
		turned = st == fighter_gd.Stance.PRONE and absf(wrapf(float(me.prone_yaw) - face, -PI, PI)) > 0.001
		var ex: Dictionary = c.get("expect", {})
		if ex.has("ok") and ok != bool(ex.ok):
			_fail("set %s: answered %s" % [c.name, ok])
	var ex2: Dictionary = c.get("expect", {})
	if ex2.has("moved") and (moved < float(ex2.moved[0]) - 1e-9 or moved > float(ex2.moved[1]) + 1e-9):
		_fail("%s: moved %s, not in %s" % [c.name, moved, str(ex2.moved)])
	if ex2.has("turned") and turned != bool(ex2.turned):
		_fail("%s: turned is %s" % [c.name, turned])
	if ex2.has("straight") and turned:
		_fail("%s: it turned" % c.name)
	print("make_body plan %s: %s" % [c.name, str(row.get("plan", row.get("set")))])
	return row


## One run (RUNS): the resets, SETTLE idle ticks, then the inputs tick by tick and every fighter's row.
func _drive(r: Dictionary) -> Dictionary:
	var at: Vector3 = r.at
	for b: Array in r.get("own_boxes", []):
		_box(_stage, [at + b[0], b[1], b[2]])
	var spots := []
	for fi: Array in r.fighters:
		spots.append([at + fi[0], float(fi[1])])
	_place(spots)
	var n: int = r.fighters.size()
	for i in n:
		_pool[i].team = int(r.fighters[i][2])
		_pool[i].frozen = bool(r.fighters[i][3])
	for i in SETTLE:
		await physics_frame
	await physics_frame
	var fighters := []
	for i in n:
		var f: Variant = _pool[i]
		if not f.is_on_floor():
			_fail("run %s: fighter %d is not on the floor after settling" % [r.name, i])
		fighters.append({"start": _v3(spots[i][0]), "yaw": spots[i][1], "team": f.team, "frozen": f.frozen})
	var first := []
	for i in n:
		first.append(_row(_pool[i]))
	_refused.clear()
	var rows := []
	var answers := []
	var refused := []
	var ticks: int = r.ticks
	for t in ticks:
		if t > 0:
			await physics_frame         # tick t starts: the state is the end of tick t - 1
			var tick_rows := []
			for i in n:
				tick_rows.append(_row(_pool[i]))
			rows.append(tick_rows)
			for i in _refused:
				refused.append([t - 1, i])
			_refused.clear()
		for e: Array in r.inputs:
			if int(e[0]) == t:
				var f: Variant = _pool[maxi(int(e[1]), 0)]
				match String(e[2]):
					"move":
						f.move_dir = Vector2(float(e[3]), float(e[4]))
					"yaw":
						f.aim_yaw = float(e[3])
					"stance":
						answers.append([t, int(e[1]), f.set_stance(fighter_gd.Stance[String(e[3])])])
					"jump":
						f.want_jump = true
					"sprint":
						f.sprinting = true
					"die":
						f.die(null)
					"wall":
						_box(_stage, [Vector3(float(e[3]), float(e[4]), float(e[5])),
							Vector3(float(e[6]), float(e[7]), float(e[8])), float(e[9])], int(fighter_gd.LAYER_SHIELD))
					_:
						_fail("unknown input %s" % str(e))
	await physics_frame
	var last := []
	for i in n:
		last.append(_row(_pool[i]))
	rows.append(last)
	for i in _refused:
		refused.append([ticks - 1, i])
	_refused.clear()
	var boxes := []
	for b: Array in r.get("boxes", []) + r.get("own_boxes", []):
		boxes.append(_box_row(b, at))
	for e: Array in r.get("expect", []):
		var v := float(rows[int(e[0])][int(e[1])][ROW_COLUMNS.find(String(e[2]))])
		if v < float(e[3]) or v > float(e[4]):
			_fail("run %s: fighter %d's %s after tick %d is %s, not in [%s, %s]" % [r.name, e[1], e[2], e[0], v, e[3], e[4]])
	print("make_body run %s: last %s answers %s refused %s" % [r.name, str(last), str(answers), str(refused)])
	return {"name": r.name, "boxes": boxes, "fighters": fighters, "inputs": r.inputs, "first": first, "rows": rows,
		"answers": answers, "refused": refused}


func _row(f: Variant) -> Array:
	var g: Vector3 = f.global_position
	var v: Vector3 = f.velocity
	return [g.x, g.y, g.z, v.x, v.y, v.z, 1 if f.is_on_floor() else 0, int(f.stance), f.prone_yaw]


## A box collider on LAYER_WORLD (or `layer`): [centre, size, yaw about Y].
func _box(parent: Node, b: Array, layer := -1) -> void:
	var body := StaticBody3D.new()
	body.collision_layer = int(fighter_gd.LAYER_WORLD) if layer < 0 else layer
	body.collision_mask = 0
	var cs := CollisionShape3D.new()
	var bs := BoxShape3D.new()
	bs.size = b[1]
	cs.shape = bs
	body.add_child(cs)
	body.transform = Transform3D(Basis(Vector3.UP, float(b[2])), b[0])
	parent.add_child(body)


static func _box_row(b: Array, at: Vector3) -> Dictionary:
	return {"center": _v3(at + (b[0] as Vector3)), "size": _v3(b[1]), "yaw": float(b[2])}


## The 3D physics server the runs ran on (make_motion.gd's check).
func _physics_server() -> String:
	var setting := str(ProjectSettings.get_setting("physics/3d/physics_engine"))
	var space := PhysicsServer3D.space_create()
	PhysicsServer3D.space_set_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS, 0.02)
	var kept := is_equal_approx(PhysicsServer3D.space_get_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS), 0.02)
	PhysicsServer3D.free_rid(space)
	return "%s: %s" % [setting, "GodotPhysics3D" if kept else "Jolt Physics"]


static func _v3(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


func _write(dir: String, file_name: String, data: Dictionary) -> void:
	var f := FileAccess.open(dir.path_join(file_name), FileAccess.WRITE)
	if f == null:
		_fail("cannot write %s: %s" % [file_name, error_string(FileAccess.get_open_error())])
		return
	f.store_string(_json(data, "") + "\n")
	f.close()
	print("make_body wrote ", file_name)


## JSON with full double precision (shortest round trip) and one line per list of plain values (make_motion.gd's).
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
