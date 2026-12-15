extends SceneTree
## unity/chars STEP 1: the golden of character_model.gd's AnimationTree, made by the real Godot game at the pin (its
## scripts/character_model.gd builds the tree from the character's GLBs, as the game does). One file:
##   tree.json  each clip node's length and loop mode as the tree plays it (CLIPS: CharacterAnimTree's clip order, by
##              node path), then RUNS of data PHASES. A phase sets tree parameters ("set": a path under parameters/
##              and its value, a Vector2 as [x, y]), fires or fades one-shots ("fire", "fade_out": the shots' names,
##              without _shot), seeks the jump ("jump_seek": seconds), then advances the tree by 1/60 s "frames" times.
##              After every frame, one row: every clip node's current_position (10 decimals), then the one-shots'
##              parameters in SHOTS order: every active flag (1 or 0), every internal_active, every
##              fade_in_remaining, every fade_out_remaining (10 decimals). Every run starts on a new model, so the
##              tree's first frame seeks. The crouch space's four moving points play crouch_fwd at one time (checked
##              here; the port holds it once). CharacterTreeGoldenTests replays the phases on the engine-free
##              CharacterAnimTree, which must give the same times and one-shot states.
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder). The output folder is the only argument: no machine
## path is written into a committed file. The game's script is loaded only at run time (it names the autoloads).

const PIN := "041233d"
const DT := 1.0 / 60.0

## CharacterAnimTree's clips (Idle .. HitReact), each the tree's animation node that plays it.
const CLIPS := [
	"loco/idle/ready", "loco/idle/relaxed", "loco/fwd", "loco/back", "loco/left", "loco/right", "sprint",
	"crouch/idle", "crouch/move0", "prone/idle", "prone/move", "jump", "jump_land", "prone_up",
	"carry_a", "carry_b", "fists_a", "fists_b", "fists_rest", "heal",
	"reload", "throw", "pump", "swap", "punch_r", "punch_l", "hit_react",
]
const SHOTS := ["jump_land", "prone_up", "reload", "throw", "pump", "swap", "punch_r", "punch_l", "hit_react"]

## The runs: what each phase sets, then its frames.
const RUNS := [
	{"name": "rest: the idle plays, the synced runs run at weight 0, the rest hold", "phases": [
		{"frames": 40},
	]},
	{"name": "run, walk and turn with the fists swinging", "phases": [
		{"set": {"loco/blend_position": [0.0, 1.0], "loco_ts/scale": 0.92, "fists_blend/blend_amount": 1.0,
			"fists_move/blend_amount": 1.0, "fists_swing/blend_amount": 0.3}, "frames": 30},
		{"set": {"fists_swing/blend_amount": 0.8}, "frames": 15},
		{"set": {"loco/blend_position": [0.25, 0.25], "loco_ts/scale": 0.552, "fists_move/blend_amount": 0.4}, "frames": 20},
		{"set": {"loco/blend_position": [-0.7, -0.6], "loco_ts/scale": 0.8, "fists_move/blend_amount": 0.0}, "frames": 20},
		{"set": {"loco/blend_position": [0.0, 0.0], "loco_ts/scale": 1.0, "fists_blend/blend_amount": 0.0}, "frames": 15},
	]},
	{"name": "crouch, backwards, prone, and the blends between", "phases": [
		{"set": {"crouch_blend/blend_amount": 1.0, "crouch/blend_position": [0.0, 1.0], "crouch_ts/scale": 1.6}, "frames": 40},
		{"set": {"crouch/blend_position": [0.3, -1.0], "crouch_ts/scale": -1.6}, "frames": 25},
		{"set": {"prone_blend/blend_amount": 1.0, "prone/blend_position": 1.0, "prone_ts/scale": 2.0}, "frames": 30},
		{"set": {"prone/blend_position": 0.35, "prone_ts/scale": 0.7}, "frames": 15},
		{"set": {"crouch_blend/blend_amount": 0.5, "prone_blend/blend_amount": 0.3, "crouch/blend_position": [0.0, 0.0],
			"crouch_ts/scale": 1.0}, "frames": 20},
		{"set": {"crouch_blend/blend_amount": 0.0, "prone_blend/blend_amount": 0.0}, "frames": 10},
	]},
	{"name": "sprint, carry and the idle's carry", "phases": [
		{"set": {"sprint_blend/blend_amount": 1.0, "sprint_ts/scale": 1.1, "loco/blend_position": [0.0, 1.0],
			"carry_blend/blend_amount": 1.0, "carry_swing/blend_amount": 0.25}, "frames": 30},
		{"set": {"sprint_blend/blend_amount": 0.4, "carry_swing/blend_amount": 0.75}, "frames": 20},
		{"set": {"sprint_blend/blend_amount": 0.0, "loco/blend_position": [0.0, 0.0], "loco/idle/carry/blend_amount": 1.0,
			"carry_blend/blend_amount": 0.0}, "frames": 30},
		{"set": {"loco/idle/carry/blend_amount": 0.5, "heal_blend/blend_amount": 1.0}, "frames": 25},
		{"set": {"heal_blend/blend_amount": 0.0}, "frames": 10},
	]},
	{"name": "jump, walk off an edge, land", "phases": [
		{"set": {"air_blend/blend_amount": 1.0}, "jump_seek": 0.0, "frames": 30},
		{"set": {"air_blend/blend_amount": 0.6}, "frames": 30},
		{"set": {"air_blend/blend_amount": 1.0}, "jump_seek": 0.55, "frames": 10},
		{"set": {"air_blend/blend_amount": 0.0}, "fire": ["jump_land"], "frames": 40},
		{"set": {"prone_blend/blend_amount": 1.0}, "frames": 10},
		{"set": {"prone_blend/blend_amount": 0.0}, "fire": ["prone_up"], "frames": 20},
		{"fade_out": ["prone_up"], "frames": 30},
	]},
	{"name": "the upper-body one-shots, time-scaled, over each other, faded, fired again", "phases": [
		{"set": {"reload_ts/scale": 2.0}, "fire": ["reload"], "frames": 20},
		{"fire": ["hit_react"], "frames": 30},
		{"set": {"swap_ts/scale": 0.5}, "fire": ["swap", "pump"], "frames": 25},
		{"fade_out": ["reload"], "fire": ["punch_r"], "frames": 6},
		{"fire": ["punch_r"], "frames": 8},
		{"fire": ["punch_l", "throw"], "frames": 40},
		{"set": {"throw_ts/scale": 1.5, "punch_l_ts/scale": 0.8}, "fire": ["throw", "punch_l"], "frames": 70},
	]},
]

var model_gd
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_tree: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_tree FAIL: ", why)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --path . -s make_tree.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	model_gd = load("res://scripts/character_model.gd")
	if not model_gd is GDScript or not (model_gd as GDScript).can_instantiate():
		_fail("character_model.gd did not load")
		quit(1)
		return
	var golden := {"pin": PIN, "godot": Engine.get_version_info().string, "dt": DT, "clips": CLIPS, "shots": SHOTS}
	var probe := _new_model()
	if probe == null:
		quit(1)
		return
	var lengths := []
	var loops := []
	for path: String in CLIPS:
		var node := _clip_node(probe.tree, path)
		if node == null:
			_fail("no animation node at " + path)
			continue
		var a: Animation = probe.anim.get_animation(node.animation)
		lengths.append(a.length)
		loops.append(1 if a.loop_mode == Animation.LOOP_LINEAR else 0)
	probe.queue_free()
	golden["lengths"] = lengths
	golden["loops"] = loops
	var runs := []
	for run: Dictionary in RUNS:
		runs.append(await _record(run))
	golden["runs"] = runs
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("tree.json"), FileAccess.WRITE)
	if f == null:
		_fail("cannot write tree.json: " + error_string(FileAccess.get_open_error()))
		quit(1)
		return
	f.store_string(_json(golden, "") + "\n")
	f.close()
	print("make_tree wrote tree.json")
	quit(0)


## A model as the game makes one (the default outfit, no weapon), its tree advanced only by this script.
func _new_model() -> Node3D:
	var model: Node3D = model_gd.new()
	root.add_child(model)
	model.setup("default", false)
	if model.tree == null:
		_fail("the model built no AnimationTree (no character GLB?)")
		return null
	model.tree.callback_mode_process = AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
	model.set_process(false)
	return model


## The AnimationNodeAnimation at a path of the tree's nodes ("loco/idle/ready": the BlendTree "idle" of the blend
## space "loco").
func _clip_node(tree: AnimationTree, path: String) -> AnimationNodeAnimation:
	var node: AnimationNode = tree.tree_root
	for part in path.split("/"):
		if node is AnimationNodeBlendTree:
			node = (node as AnimationNodeBlendTree).get_node(part)
		elif node is AnimationNodeBlendSpace2D:
			var bs := node as AnimationNodeBlendSpace2D
			node = null
			for i in bs.get_blend_point_count():
				if String(bs.get_blend_point_name(i)) == part:
					node = bs.get_blend_point_node(i)
		elif node is AnimationNodeBlendSpace1D:
			var bs1 := node as AnimationNodeBlendSpace1D
			node = null
			for i in bs1.get_blend_point_count():
				if String(bs1.get_blend_point_name(i)) == part:
					node = bs1.get_blend_point_node(i)
		else:
			return null
		if node == null:
			return null
	return node as AnimationNodeAnimation


func _record(run: Dictionary) -> Dictionary:
	var model := _new_model()
	var tree: AnimationTree = model.tree
	var frames := []
	for phase: Dictionary in run.phases:
		var sets: Dictionary = phase.get("set", {})
		for key: String in sets:
			var v: Variant = sets[key]
			if v is Array:
				v = Vector2(v[0], v[1])
			var path := "parameters/" + key
			if not path in _param_names(tree):
				_fail("%s: the tree has no parameter %s" % [run.name, path])
			tree.set(path, v)
		for shot: String in phase.get("fire", []):
			tree.set("parameters/%s_shot/request" % shot, AnimationNodeOneShot.ONE_SHOT_REQUEST_FIRE)
		for shot: String in phase.get("fade_out", []):
			tree.set("parameters/%s_shot/request" % shot, AnimationNodeOneShot.ONE_SHOT_REQUEST_FADE_OUT)
		if phase.has("jump_seek"):
			tree.set("parameters/jump_seek/seek_request", float(phase.jump_seek))
		for k in int(phase.frames):
			tree.advance(DT)
			var row := PackedStringArray()
			for path: String in CLIPS:
				row.append(String.num(float(tree.get("parameters/%s/current_position" % path)), 10))
			var move0 := float(tree.get("parameters/crouch/move0/current_position"))
			for m in range(1, 4):
				if float(tree.get("parameters/crouch/move%d/current_position" % m)) != move0:
					_fail("%s: crouch/move%d is not at crouch/move0's time" % [run.name, m])
			for param in ["active", "internal_active"]:
				for shot: String in SHOTS:
					row.append("1" if bool(tree.get("parameters/%s_shot/%s" % [shot, param])) else "0")
			for param in ["fade_in_remaining", "fade_out_remaining"]:
				for shot: String in SHOTS:
					var v: Variant = tree.get("parameters/%s_shot/%s" % [shot, param])
					if not v is float:
						_fail("%s: parameters/%s_shot/%s is not a number" % [run.name, shot, param])
						v = 0.0
					row.append(String.num(float(v), 10))
			frames.append(row)
	model.queue_free()
	await process_frame
	return {"name": run.name, "phases": run.phases, "frames": frames}


var _names_of := {}


func _param_names(tree: AnimationTree) -> Dictionary:
	if not _names_of.has(tree):
		var names := {}
		for p: Dictionary in tree.get_property_list():
			names[String(p.name)] = true
		_names_of[tree] = names
	return _names_of[tree]


## JSON with one line per list of plain values, so a diff shows what changed; a frame (a PackedStringArray of
## number texts: the clips' times, then the shots' actives) is one line of those numbers.
static func _json(v: Variant, indent: String) -> String:
	var inner := indent + "\t"
	if v is PackedStringArray:
		return "[" + ", ".join(v) + "]"
	if v is Dictionary:
		var parts := []
		for k: Variant in v:
			parts.append(inner + JSON.stringify(String(k)) + ": " + _json(v[k], inner))
		return "{\n" + ",\n".join(parts) + "\n" + indent + "}"
	if v is Array:
		var plain := true
		for e: Variant in v:
			if e is Dictionary or e is PackedStringArray or (e is Array and not _plain(e)):
				plain = false
		if plain:
			return JSON.stringify(v, "", false, true)
		var parts := []
		for e: Variant in v:
			parts.append(inner + _json(e, inner))
		return "[\n" + ",\n".join(parts) + "\n" + indent + "]"
	return JSON.stringify(v, "", false, true)


static func _plain(a: Array) -> bool:
	for e: Variant in a:
		if e is Dictionary or e is Array:
			return false
	return true
