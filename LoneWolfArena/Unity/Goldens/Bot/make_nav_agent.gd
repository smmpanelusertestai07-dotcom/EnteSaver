## Goldens/Bot/make_nav_agent.gd (brain lane of the Unity port): what Godot 4.7.2's own NavigationAgent3D answers, for
## its C# port WolfArena.Core.Rules.BotNavAgent (the agent scripts/bot.gd makes in _ready: path_desired_distance 0.7,
## target_desired_distance 0.9, radius 0.45, height 1.8, avoidance off; Godot's defaults for the rest). A hand-made
## navigation mesh (3 x 3 squares of 4 m, half a metre over the floor as the game's baked mesh floats, the middle square
## a hole the paths go round) and a parent whose place each physics frame is set here: each scenario walks it 0.08 m a
## frame toward get_next_path_position() (flat, on the floor, as the bot walks), sets a target at given frames and
## moves it at once at others, and records per frame what the node says: is_navigation_finished(),
## get_next_path_position(), the path index, is_target_reached(), is_target_reachable(), how many times it asked for a
## path (path_changed) and, when it did, the path. On a scenario's quiet frames nothing asks the node (as a bot that
## fights asks nothing): it walks on a set heading and records only the path index and is_target_reached(), which
## ask nothing either, to show the node does not update itself. BotNavAgentGoldenTests replays the same frames through BotNavAgent
## with the path Godot's query gave and compares every answer exactly. Each scenario has a new agent, two physics
## frames on the map before its first frame (as the game's agent is long before its bot walks). Godot's path has a
## point on every edge between two polygons it crosses (the corridor funnel without simplify_path), not only at the
## corners.
##
## RUN IT with a user folder of the lane's own and an empty project (<scratch> is the port's scratch folder: never write
## a machine path into a file here; the project folder holds only a project.godot with config_version=5):
##   XDG_DATA_HOME=<scratch>/brain/xdg godot --headless --path <empty project> \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Bot/make_nav_agent.gd -- <empty output folder>
## then diff <output folder>/nav_agent.json with this folder's (PLAN 0.1: regenerate when Godot changes). Exit code 0:
## written; 1: something failed (printed); 2: wrong arguments. Deterministic: a second run writes the same bytes.
## The encoding (Goldens/Core/make_core.gd's): a float is the IEEE-754 bits of the double that holds it, 16 hex digits;
## a Vector3 [x, y, z] of those.
extends SceneTree

const WALK_M := 0.08
const AFTER := 3                 # frames recorded after the navigation finished

var out_dir := ""
var body: Node3D
var agent: NavigationAgent3D
var queue: Array = []
var cur := {}
var done: Array = []
var wait := 3                     # (the navigation map takes the region at the end of a physics frame)
var settle := 0                   # frames a new agent stands before its scenario starts
var queries := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --path <empty project> -s make_nav_agent.gd -- <empty output folder>")
		quit(2)
		return
	out_dir = args[0]
	var world := Node3D.new()
	root.add_child(world)
	var region := NavigationRegion3D.new()
	var nm := NavigationMesh.new()
	var verts := PackedVector3Array()
	for iz in 4:
		for ix in 4:
			verts.append(Vector3(ix * 4.0, 0.5, iz * 4.0))
	nm.vertices = verts
	for iz in 3:
		for ix in 3:
			if ix == 1 and iz == 1:
				continue
			var a := iz * 4 + ix
			nm.add_polygon(PackedInt32Array([a, a + 1, a + 5, a + 4]))
	region.navigation_mesh = nm
	world.add_child(region)
	body = Node3D.new()
	world.add_child(body)
	queue = [
		_spec("straight", Vector3(1, 0, 1), {0: Vector3(11, 0.5, 1)}, {}, true, 200),
		_spec("around", Vector3(2, 0, 6), {0: Vector3(10, 0.5, 6)}, {}, true, 300),
		_spec("off_mesh", Vector3(1, 0, 10), {0: Vector3(6, 0, 16)}, {}, true, 300),
		_spec("near_target", Vector3(5, 0, 1), {0: Vector3(5.5, 0.5, 1.2)}, {}, true, 20),
		_spec("retarget", Vector3(1, 0, 2), {0: Vector3(11, 0.5, 2), 20: Vector3(2, 0.5, 10)}, {}, true, 300),
		_spec("stray", Vector3(2, 0, 6), {0: Vector3(10, 0.5, 6)}, {25: Vector3(11, 0, 11)}, true, 300),
		_spec("floor_target", Vector3(1, 0, 11), {0: Vector3(10, 0, 10)}, {}, true, 300),
		_spec("stand_still", Vector3(1, 0, 1), {0: Vector3(11, 0.5, 11)}, {}, false, 12),
		_spec("again_after_finish", Vector3(5, 0, 1), {0: Vector3(5.5, 0.5, 1.2), 6: Vector3(10, 0.5, 1)}, {}, true, 200),
		_spec("pushed_back", Vector3(1, 0, 6), {0: Vector3(2.5, 0.5, 10)}, {40: Vector3(1, 0, 4)}, true, 200),
		_spec("quiet", Vector3(1, 0, 1), {0: Vector3(11, 0.5, 1)}, {}, true, 200, [3, 60, Vector3(WALK_M, 0, 0)]),
	]


func _spec(name: String, start: Vector3, targets: Dictionary, teleports: Dictionary, walk: bool, frames: int,
		quiet: Array = []) -> Dictionary:
	return {"name": name, "origin": start, "targets": targets, "teleports": teleports, "walk": walk, "max": frames,
		"quiet": quiet, "f": 0, "after": 0, "rows": []}


func _physics_process(_delta: float) -> bool:
	if wait > 0:
		wait -= 1
		return false
	if cur.is_empty():
		if queue.is_empty():
			_write()
			return true
		cur = queue.pop_front()
		if agent != null:
			body.remove_child(agent)
			agent.free()
		agent = NavigationAgent3D.new()
		agent.path_desired_distance = 0.7
		agent.target_desired_distance = 0.9
		agent.radius = 0.45
		agent.height = 1.8
		agent.avoidance_enabled = false
		body.add_child(agent)
		agent.path_changed.connect(_on_path_changed)
		# The server puts a new agent on its map at the end of the frame, and its first update after that finds the
		# map changed and asks for its path again: bot.gd's agent stands on the map from _ready, long before the bake
		# lets the bot walk, so its first update is its only one to find the map changed. The same here.
		settle = 2
	if settle > 0:
		settle -= 1
		return false
	_frame()
	return false


func _on_path_changed() -> void:
	queries += 1


func _frame() -> void:
	var f: int = cur.f
	if cur.teleports.has(f):
		cur.origin = cur.teleports[f]
	var origin: Vector3 = cur.origin
	body.global_position = origin
	var tgt: Variant = null
	if cur.targets.has(f):
		tgt = cur.targets[f]
		agent.target_position = tgt
		cur.after = 0
	queries = 0
	if not cur.quiet.is_empty() and f >= int(cur.quiet[0]) and f <= int(cur.quiet[1]):
		cur.rows.append([FV3(origin), null, null, null, agent.get_current_navigation_path_index(), agent.is_target_reached(),
			null, queries, null])
		cur.origin = origin + (cur.quiet[2] as Vector3)
		cur.f = f + 1
		return
	var finished := agent.is_navigation_finished()
	var next := agent.get_next_path_position()
	var idx := agent.get_current_navigation_path_index()
	var reached := agent.is_target_reached()
	var reachable := agent.is_target_reachable()
	var path: Variant = null
	if queries > 0:
		var pts := []
		for p: Vector3 in agent.get_current_navigation_path():
			pts.append(FV3(p))
		path = pts
	cur.rows.append([FV3(origin), FV3(tgt) if tgt != null else null, finished, FV3(next), idx, reached, reachable, queries, path])
	if cur.walk and not finished:
		var d := next - origin
		d.y = 0.0
		if d.length() > WALK_M:
			d = d.normalized() * WALK_M
		cur.origin = origin + d
	cur.f = f + 1
	if finished:
		cur.after += 1
	if (cur.after > AFTER and not _events_ahead()) or cur.f >= int(cur.max):
		done.append({"name": cur.name, "rows": cur.rows})
		cur = {}


func _events_ahead() -> bool:
	for k: int in cur.targets.keys() + cur.teleports.keys():
		if k >= int(cur.f):
			return true
	return false


func _write() -> void:
	var text := "{\n\"about\": \"Godot's NavigationAgent3D (bot.gd's: path_desired_distance 0.7, target_desired_distance 0.9, avoidance off) on a hand-made mesh, per physics frame: [origin, target set this frame or null, is_navigation_finished, get_next_path_position, path index, is_target_reached, is_target_reachable, paths asked this frame, the path asked or null]; on a quiet frame (nothing asked) the finished, next and reachable fields are null; floats as double bits. Made by make_nav_agent.gd.\",\n"
	text += "\"godot\": " + JSON.stringify(Engine.get_version_info().string) + ",\n\"scenarios\": [\n"
	for i in done.size():
		text += JSON.stringify(done[i]) + (",\n" if i < done.size() - 1 else "\n")
	text += "]\n}\n"
	var path := out_dir.path_join("nav_agent.json")
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("cannot write ", path)
		quit(1)
		return
	f.store_string(text)
	f.close()
	print("wrote ", path, " (", done.size(), " scenarios)")
	quit(0)


static func F(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	b.reverse()
	return b.hex_encode()


static func FV3(v: Vector3) -> Array:
	return [F(v.x), F(v.y), F(v.z)]
