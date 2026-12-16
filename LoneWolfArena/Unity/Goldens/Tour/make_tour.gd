## Goldens/Tour/make_tour.gd (qa lane of the Unity port, STEP 3): what the Godot game's thumb model (tests/thumb.gd)
## and AIM LAB's seeds (tests/aim_lab.gd) answer, for their C# ports in Tests/Tour (ThumbCore, ThumbPress,
## GodotVariant, AimLabRules; ThumbGoldenTests reads thumb.json). Every expected value here is computed by Godot 4.7.2
## itself: tests/thumb.gd runs as it is (a byte-for-byte copy of the game's file, its SHA-256 checked against the game's
## and written to index.json), on a stand-in player and target (the few members thumb.gd reads, with the numbers this
## file gives them, written to the golden for the C# fake); aim_lab.gd's seeds and its shuffle of a cell's presses are
## its own lines (copied below between ORDER marks; the run checks that aim_lab.gd holds them as they are).
##
## RUN IT in an empty project of its own (<scratch> is the port's scratch folder, <worktree> the lane's worktree: never
## write a machine path into a file here), with the lane's own user folder:
##   mkdir -p <scratch>/qa/tour_proj/tests && printf 'config_version=5\n' > <scratch>/qa/tour_proj/project.godot
##   cp <worktree>/LoneWolfArena/tests/thumb.gd <scratch>/qa/tour_proj/tests/
##   XDG_DATA_HOME=<scratch>/qa/xdg godot --headless --path <scratch>/qa/tour_proj -s <this file> -- setup
##   XDG_DATA_HOME=<scratch>/qa/xdg godot --headless --path <scratch>/qa/tour_proj --import
##   XDG_DATA_HOME=<scratch>/qa/xdg godot --headless --path <scratch>/qa/tour_proj -s <this file> -- make \
##       <worktree>/LoneWolfArena <empty output folder>
## "setup" writes the project's settings (the game's 1280 x 720 view and its stretch, the Game stand-in autoload) and the stand-ins
## (stand_in/*.gd); --import registers their class names (Player, Fighter) for thumb.gd. "make" writes thumb.json and
## index.json; diff the output folder with this one (nothing but make_tour.gd may differ) and copy them over when the
## game's test files changed. Exit code 0: written, and Godot reported nothing; 1: something failed (printed); 2: wrong
## arguments. Deterministic: a second run writes the same bytes.
##
## THE ENCODING (as Goldens/Core's): ASCII JSON, one case per line; a float is its IEEE-754 bits as 16 hex digits (the
## double that holds it; a Vector2's parts are float32s held exactly), an int64 a decimal string; a text a JSON string.
## A thumb's calls to the player, in order: "F1" / "F0" set_firing(true / false), "B" look_begin(), "E" look_end(),
## "L1:<x>:<y>" / "L0:<x>:<y>" add_look(Vector2(x, y), from FIRE / not).
extends SceneTree

const MAKER := "Goldens/Tour/make_tour.gd"
const PIN := "0f78631"          # the last commit of tests/thumb.gd and tests/aim_lab.gd on main
const SOURCES := ["tests/thumb.gd", "tests/aim_lab.gd"]

## The guns the plans are made with: [auto, interval (s), scope, hold_fire_scope].
const GUNS := [[true, 0.1, "none", true], [false, 0.25, "reddot", true], [false, 1.4, "sniper", true],
	[false, 1.4, "sniper", false]]
const SEEDS := [1, 2, 3, 99, 12345]
## A step trace plays at most this many ticks of a press.
const STEP_TICKS := 90

const PROJECT := """config_version=5

[application]

config/name="Tour goldens"

[autoload]

Game="*res://stand_in/game.gd"

[display]

window/size/viewport_width=1280
window/size/viewport_height=720
window/stretch/mode="canvas_items"
window/stretch/aspect="expand"
"""

const STAND_IN_GAME := """extends Node
## make_tour.gd's stand-in for the Game autoload: the settings tests/thumb.gd reads.
var settings := {"sens_fire": 100, "hold_fire_scope": true}
"""

const STAND_IN_FIGHTER := """class_name Fighter
extends Node3D
## make_tour.gd's stand-in for scripts/fighter.gd: a target's chest and head.


func chest_position() -> Vector3:
	return global_position + Vector3(0.0, 1.3, 0.0)


func head_position() -> Vector3:
	return global_position + Vector3(0.0, 1.62, 0.0)
"""

const STAND_IN_PLAYER := """class_name Player
extends Node3D
## make_tour.gd's stand-in for scripts/player.gd: what tests/thumb.gd reads of a player (player.gd's ASSIST shares, its
## LOOK and look_travel as they are), with numbers make_tour.gd sets, and a log of what the thumb tells it.

const ASSIST := {"neck_drag": 0.075, "head_drag": 0.18}
const LOOK := {"yaw": 136.0, "per_100": 0.5, "pitch": 0.72,
	"curve": [[0.0, 0.26], [0.0833, 0.26], [0.0833, 1.0], [0.347, 1.0], [0.521, 1.8], [0.729, 2.32]]}


class Gun:
	var def := {}


var camera: Camera3D
var calls: Array[String] = []
var gun := Gun.new()
var deg_per_px := 0.2
var assist_active := false
var assist_strength := 0.9


func _ready() -> void:
	camera = Camera3D.new()
	add_child(camera)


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


func weapon() -> Gun:
	return gun


func scope_type() -> String:
	return String(gun.def.get("scope", "none"))


func look_deg_per_px() -> float:
	return deg_per_px


func set_firing(on: bool) -> void:
	calls.append("F1" if on else "F0")


func add_look(rel: Vector2, from_fire_button := false) -> void:
	calls.append("L%d:%s:%s" % [1 if from_fire_button else 0, _bits(rel.x), _bits(rel.y)])


func look_begin() -> void:
	calls.append("B")


func look_end() -> void:
	calls.append("E")


func _assist_active() -> bool:
	return assist_active


func _assist_strength() -> float:
	return assist_strength


func _aim_angles_for(point: Vector3) -> Vector2:
	return Vector2(0.0, atan2(point.y - 1.6, 12.0))


static func _bits(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	b.reverse()
	return b.hex_encode()
"""

var Thumb                  # tests/thumb.gd (loaded at run time: the stand-ins' class names exist only after setup)
var _cases := {}           # section -> lines
var _failed := false
var _game := ""


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() == 1 and args[0] == "setup":
		_setup()
		return
	if args.size() != 3 or args[0] != "make":
		printerr("usage: godot --headless --path <project> -s make_tour.gd -- setup | make <game folder> <output folder>")
		quit(2)
		return
	_game = args[1]
	_main.call_deferred(args[2])


func _setup() -> void:
	DirAccess.make_dir_recursive_absolute("res://stand_in")
	for pair: Array in [["res://project.godot", PROJECT], ["res://stand_in/game.gd", STAND_IN_GAME],
			["res://stand_in/fighter.gd", STAND_IN_FIGHTER], ["res://stand_in/player.gd", STAND_IN_PLAYER]]:
		var f := FileAccess.open(String(pair[0]), FileAccess.WRITE)
		if f == null:
			printerr("cannot write " + String(pair[0]))
			quit(1)
			return
		f.store_string(String(pair[1]))
		f.close()
	print("set up: now --import, then make")
	quit(0)


func _main(out: String) -> void:
	await process_frame
	var sources := {}
	for path: String in SOURCES:
		var text := FileAccess.get_file_as_string(_game.path_join(path))
		if text == "":
			_fail("cannot read the game's " + path)
		sources[path] = text.sha256_text()
	if FileAccess.get_file_as_string("res://tests/thumb.gd").sha256_text() != String(sources.get("tests/thumb.gd", "")):
		_fail("res://tests/thumb.gd is not the game's tests/thumb.gd: copy it again")
	_check_copied(FileAccess.get_file_as_string(_game.path_join("tests/aim_lab.gd")))
	if _failed:
		quit(1)
		return
	Thumb = load("res://tests/thumb.gd")
	_make_plans()
	_make_gestures()
	_make_strokes()
	_make_head_drag()
	_make_steps()
	_make_turns()
	_make_seeds()
	_make_orders()
	_make_texts()
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var about := {
		"plans": "thumb.make(family) after rng.seed = seed, for each gun of guns [auto, interval, scope, hold_fire_scope]: " +
			"[gun, family, seed, var_to_str(plan), var_to_str(plan).hash() (int64 string), rng.state after (int64 string)]",
		"gestures": "thumb.gesture(name): [name, var_to_str(plan)]",
		"strokes": "rng.seed = seed, then thumb.stroke(size, slant, ticks) (sloppy: thumb.sloppy_stroke): [kind, seed, size bits, slant bits, ticks, [the moves as [x bits, y bits]], rng.state after]",
		"head_drag": "thumb.head_drag() with the stand-in player's assist_active, assist_strength, deg_per_px, settings.sens_fire and the target at (0, 0, -12) plus [0, dy, 0]: [assist_active, strength bits, deg_per_px bits, sens_fire, dy bits, result bits]",
		"steps": "rng.seed = seed; plan = thumb.make(family) (gun as in plans); the camera's global transform set (origin, basis x, y, z as bits); thumb.start(plan, target); then for each tick t up to steps: the target at Vector3(sin(t * 0.13) * 1.5, 0, -12), thumb.step(): [gun, family, seed, assist_active, [origin, bx, by, bz], steps, [the calls], var_to_str(plan) after, thumb.tick, rng.state after]",
		"turns": "rng.seed = seed; thumb.reset(); the camera as given; ticks x thumb.turn_to(point, max_rate, delay): [seed, [origin, bx, by, bz], point bits, max_rate bits, delay, [each call's return bits], [the calls], rng.state after]",
		"seeds": "hash() of aim_lab.gd's seed arrays: [the array (ints as int64 strings: [seed_base, gun, dist_s, target, assist], or [cell_seed, n] with \"strafe\", \"run\" or \"spread\"), hash (int64 string)]",
		"orders": "aim_lab.gd _cell's order of the presses (ORDER lines): [cell seed (int64 string), gestures, reps, [the families]]",
		"texts": "var_to_str of a value: [value as ['f', bits] (a float), ['v2', x bits, y bits], text]",
	}
	var lines := ["{", "\"about\": %s," % JSON.stringify(about, "", true), "\"godot\": %s," % JSON.stringify(Engine.get_version_info().string),
		"\"pin\": %s," % JSON.stringify(PIN), "\"maker\": %s," % JSON.stringify(MAKER),
		"\"vh\": %s," % JSON.stringify(_vh()),
		"\"guns\": %s," % JSON.stringify(GUNS), "\"step_ticks\": %d," % STEP_TICKS]
	var names := _cases.keys()
	var total := 0
	for i in names.size():
		var rows: Array = _cases[names[i]]
		total += rows.size()
		lines.append("%s: [" % JSON.stringify(names[i]))
		for j in rows.size():
			lines.append(JSON.stringify(rows[j], "", true) + ("," if j < rows.size() - 1 else ""))
		lines.append("]" + ("," if i < names.size() - 1 else ""))
	lines.append("}")
	_write(out.path_join("thumb.json"), "\n".join(lines) + "\n")
	var index := ["{", "\"about\": \"Goldens/Tour's golden files, how many cases each holds, and the SHA-256 of the game files they come from.\",",
		"\"godot\": %s," % JSON.stringify(Engine.get_version_info().string), "\"pin\": %s," % JSON.stringify(PIN),
		"\"maker\": %s," % JSON.stringify(MAKER), "\"files\": [[\"thumb.json\",%d]]," % total,
		"\"sources\": %s" % JSON.stringify(sources, "", true), "}"]
	_write(out.path_join("index.json"), "\n".join(index) + "\n")
	print("wrote %d cases" % total)
	quit(1 if _failed else 0)


## The thumb's view height (its player's viewport's visible height: the project's 1280 x 720), as bits.
func _vh() -> String:
	var thumb = _new_thumb(RandomNumberGenerator.new())
	var vh: float = thumb.vh
	_drop(thumb)
	return _bits(vh)


## A double's IEEE-754 bits as 16 hex digits.
static func _bits(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	b.reverse()
	return b.hex_encode()


func _fail(text: String) -> void:
	printerr("FAIL: " + text)
	_failed = true


func _write(path: String, text: String) -> void:
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		_fail("cannot write " + path)
		return
	f.store_string(text)
	f.close()


func _add(section: String, row: Array) -> void:
	if not _cases.has(section):
		_cases[section] = []
	(_cases[section] as Array).append(row)


func _player(gun: Array) -> Node:
	var p = load("res://stand_in/player.gd").new()
	root.add_child(p)
	p.gun.def = {"auto": gun[0], "interval": gun[1], "scope": gun[2]}
	root.get_node("Game").settings.hold_fire_scope = gun[3]
	root.get_node("Game").settings.sens_fire = 100
	return p


func _new_thumb(rng: RandomNumberGenerator, gun: Array = GUNS[0]) -> Variant:
	return Thumb.new(_player(gun), rng)


func _drop(thumb: Variant) -> void:
	var p: Node = thumb.get("p")
	var t: Variant = thumb.get("target")
	if t is Node:
		(t as Node).queue_free()
	p.queue_free()


func _target() -> Node:
	var t = load("res://stand_in/fighter.gd").new()
	root.add_child(t)
	t.global_position = Vector3(0.0, 0.0, -12.0)
	return t


func _xf(t: Transform3D) -> Array:
	var out := []
	for v: Vector3 in [t.origin, t.basis.x, t.basis.y, t.basis.z]:
		out.append([_bits(v.x), _bits(v.y), _bits(v.z)])
	return out


func _moves(moves: Array) -> Array:
	var out := []
	for m: Vector2 in moves:
		out.append([_bits(m.x), _bits(m.y)])
	return out


# ---------------------------------------------------------------- tests/thumb.gd

func _make_plans() -> void:
	for g in GUNS.size():
		for fam: String in Thumb.FAMILIES + Thumb.KILL_FAMILIES:
			for s: int in SEEDS:
				var rng := RandomNumberGenerator.new()
				var thumb = _new_thumb(rng, GUNS[g])
				rng.seed = s
				var plan: Dictionary = thumb.make(fam)
				var text := var_to_str(plan)
				_add("plans", [g, fam, s, text, str(text.hash()), str(rng.state)])
				_drop(thumb)


func _make_gestures() -> void:
	var thumb = _new_thumb(RandomNumberGenerator.new())
	for g: String in Thumb.GESTURES.keys():
		_add("gestures", [g, var_to_str(thumb.gesture(g))])
	_drop(thumb)


func _make_strokes() -> void:
	var rng := RandomNumberGenerator.new()
	var thumb = _new_thumb(rng)
	var cases := [[0.3, 0.0, 10], [0.04, 0.2, 5], [0.45, -0.61, 27], [0.123, 1.3, 3], [0.2, PI + 0.3, 8], [1e-3, -0.05, 1]]
	for s: int in SEEDS:
		for c: Array in cases:
			for kind: String in ["stroke", "sloppy"]:
				rng.seed = s
				var moves: Array = thumb.stroke(c[0], c[1], c[2]) if kind == "stroke" else thumb.sloppy_stroke(c[0], c[1], c[2])
				_add("strokes", [kind, s, _bits(c[0]), _bits(c[1]), c[2], _moves(moves), str(rng.state)])
	_drop(thumb)


func _make_head_drag() -> void:
	var thumb = _new_thumb(RandomNumberGenerator.new())
	var p = thumb.get("p")
	thumb.set("target", _target())
	for active: bool in [true, false]:
		for k: float in [0.9, 0.55, 1.2, -0.1]:
			for dpp: float in [0.2, 0.07, 0.35]:
				for sens: int in [100, 60, 0]:
					for dy: float in [0.0, 1.7, -0.4]:
						p.assist_active = active
						p.assist_strength = k
						p.deg_per_px = dpp
						root.get_node("Game").settings.sens_fire = sens
						thumb.get("target").global_position = Vector3(0.0, dy, -12.0)
						_add("head_drag", [active, _bits(k), _bits(dpp), sens, _bits(dy), _bits(thumb.head_drag())])
	root.get_node("Game").settings.sens_fire = 100
	_drop(thumb)


func _make_steps() -> void:
	var views := [[0.0, 0.0], [0.08, -0.15], [-0.05, 0.3]]
	var n := 0
	for g in GUNS.size():
		for fam: String in Thumb.FAMILIES + Thumb.KILL_FAMILIES:
			for s: int in [1, 7]:
				var rng := RandomNumberGenerator.new()
				var thumb = _new_thumb(rng, GUNS[g])
				var p = thumb.get("p")
				p.assist_active = n % 2 == 0
				p.deg_per_px = [0.2, 0.12, 0.31][n % 3]
				var view: Array = views[n % views.size()]
				p.camera.transform = Transform3D(Basis.from_euler(Vector3(view[0], view[1], 0.0)), Vector3(0.0, 1.6, 0.0))
				n += 1
				var target = _target()
				rng.seed = s
				var plan: Dictionary = thumb.make(fam)
				thumb.start(plan, target)
				var steps := 0
				for t in STEP_TICKS:
					target.global_position = Vector3(sin(t * 0.13) * 1.5, 0.0, -12.0)
					steps += 1
					if not thumb.step():
						break
				_add("steps", [g, fam, s, p.assist_active, _bits(p.deg_per_px), _xf(p.camera.global_transform), steps,
					p.calls.duplicate(), var_to_str(plan), int(thumb.get("tick")), str(rng.state)])
				target.queue_free()
				_drop(thumb)


func _make_turns() -> void:
	var cases := [[1, [0.0, 0.0], Vector3(1.5, 1.2, -12.0), 0.03, 6, 40], [2, [0.1, -0.2], Vector3(-3.0, 3.0, -8.0), 0.03, 8, 40],
		[3, [0.0, 0.5], Vector3(0.2, 2.9, -20.0), 0.05, 5, 30], [4, [0.0, 0.0], Vector3(4.0, 1.6, 6.0), 0.03, 6, 20],
		[5, [-0.3, 0.0], Vector3(0.0, 1.6, -0.005), 0.02, 7, 10]]
	for c: Array in cases:
		var rng := RandomNumberGenerator.new()
		var thumb = _new_thumb(rng)
		var p = thumb.get("p")
		var view: Array = c[1]
		p.camera.transform = Transform3D(Basis.from_euler(Vector3(view[0], view[1], 0.0)), Vector3(0.0, 1.6, 0.0))
		rng.seed = c[0]
		thumb.reset()
		var left := []
		for _t in int(c[5]):
			left.append(_bits(thumb.turn_to(c[2], c[3], c[4])))
		thumb.stop()
		var pt: Vector3 = c[2]
		_add("turns", [c[0], _xf(p.camera.global_transform), [_bits(pt.x), _bits(pt.y), _bits(pt.z)], _bits(c[3]),
			c[4], left, p.calls.duplicate(), str(rng.state)])
		_drop(thumb)


# ---------------------------------------------------------------- tests/aim_lab.gd

func _make_seeds() -> void:
	for seed_base: int in [1, 123456789, -5]:
		for gun: String in ["ar", "smg", "sniper"]:
			for dist_s: String in ["5", "13"]:
				for target: String in ["stand", "strafe"]:
					for assist: String in ["on", "off"]:
						var cell_seed := hash([seed_base, gun, dist_s, target, assist])
						_add("seeds", [[str(seed_base), gun, dist_s, target, assist], str(cell_seed)])
						for n in [0, 1, 7]:
							for a: Array in [[cell_seed, n], [cell_seed, n, "strafe"], [cell_seed, n, "run"], [cell_seed, n, "spread"]]:
								var shown := []
								for v: Variant in a:
									shown.append(str(v) if v is int else v)
								_add("seeds", [shown, str(hash(a))])


func _check_copied(aim_lab: String) -> void:
	var own: String = (get_script() as GDScript).source_code
	var from := own.find("# ORDER BEGIN\n")
	var to := own.find("\t# ORDER END")
	if from < 0 or to < 0:
		_fail("the ORDER marks are missing")
		return
	var block := own.substr(from + "# ORDER BEGIN\n".length(), to - from - "# ORDER BEGIN\n".length())
	if not aim_lab.contains(block):
		_fail("tests/aim_lab.gd no longer holds the ORDER lines as they are: copy them again")
	for line: String in ["\trng.seed = hash([cell_seed, n])\n", "\tstrafe_rng.seed = hash([cell_seed, n, \"strafe\"])\n",
			"\trng.seed = hash([cell_seed, n, \"run\"])\n", "\tp.rng.seed = hash([cell_seed, n, \"spread\"])\n",
			"hash([seed_base, gun, dist_s, target, assist])"]:
		if not aim_lab.contains(line):
			_fail("tests/aim_lab.gd no longer seeds as " + line.strip_edges())


func _order(cell_seed: int, _gestures: bool, reps: int) -> Array:
	var rng := RandomNumberGenerator.new()
	# ORDER BEGIN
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
	# ORDER END
	return order


func _make_orders() -> void:
	for cell_seed: int in [hash([1, "smg", "13", "stand", "on"]), hash([1, "smg", "13", "strafe", "off"]), 0, 1, 4294967295]:
		for gestures: bool in [false, true]:
			for reps: int in [1, 3]:
				_add("orders", [str(cell_seed), gestures, reps, _order(cell_seed, gestures, reps)])


# ---------------------------------------------------------------- var_to_str

func _make_texts() -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 42
	var values := [0.0, -0.0, 0.1, 0.5, 1.0 / 3.0, 1e-7, 1e-5, 1e-4, 0.05, 123456.789, 1e15, 1e16, 16777216.0, 16777217.0,
		2.0 ** 60, 2.0 ** -30, 3e38, -0.7, 1.25, 0.3]
	for _i in 30:
		values.append(rng.randf_range(-2.0, 2.0))
		values.append(rng.randfn(0.0, 0.3) + 1.0)
		values.append(rng.randf() * 1e-6)
	for v: float in values:
		_add("texts", [["f", _bits(v)], var_to_str(v)])
	var vectors := [Vector2(0.1, -0.25), Vector2(0, 1), Vector2(1e-7, 123456.7), Vector2(1.0 / 3.0, 0.7), Vector2(16777217.0, -0.0),
		Vector2(2.0 ** -30, 2.0 ** -149), Vector2(1.17549435e-38, 8388608.0), Vector2(1e16, 123456789.0), Vector2(0.0001, 0.00001)]
	for _i in 40:
		vectors.append(Vector2(rng.randfn(0.0, 0.01), rng.randf_range(-500.0, 500.0)))
	for v: Vector2 in vectors:
		_add("texts", [["v2", _bits(v.x), _bits(v.y)], var_to_str(v)])
