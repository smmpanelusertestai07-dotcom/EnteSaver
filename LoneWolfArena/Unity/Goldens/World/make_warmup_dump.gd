extends SceneTree
## Godot-made golden of the boot's SHADER WARM-UP (scripts/shader_warmup.gd) for the Unity port's world lane
## (lanes/world.txt STEP 3, "shader_warmup.gd"): what the game's own ShaderWarmup does when loading.gd starts it
## (root.add_child.call_deferred(ShaderWarmup.new()) once the boot's files are in): its viewport (size, own world,
## update mode), its camera (projection, field of view, near and far planes, cull mask), where the camera is in every
## frame the viewport draws, the frame it finishes in, the fighters it stands in front of the camera, and the materials
## it keeps (`kept`): the map's by their map_kit.gd key, the rest (the fighters') by class and name, and the map_kit
## keys it does not keep. The Unity port (Scripts/Game/World/ShaderWarmup.cs) is compared with it by an EditMode test
## (Tests/Game/World/ShaderWarmupTests.cs).
##
## Nothing here needs the renderer's pixels, so it runs headless, with the lane's own user folder (<scratch> is the
## lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_warmup_dump.gd -- <absolute output folder> <pin>
## It writes <output folder>/warmup_dump.json and nothing else (no user:// file: the player's profile and settings are
## read, never saved). Exit code 0: written and every self-check passed; 1: a self-check failed (each printed as
## "[golden] FAIL"); 2: wrong arguments. A run gives the same file every time.
##
## THE FILE. Godot space (right-handed, +Y up, -Z forward, metres); numbers rounded to 1e-6. A basis is its three
## COLUMNS (the local X, Y and Z axes).
##   meta        the pin, Godot's version, the SHA-256 of the sources, and the player's outfit and graphics level the
##               warm-up read (Game.profile.bundle, Game.settings.graphics: they choose its fighters' looks)
##   constants   ShaderWarmup.FRAMES
##   viewport    the SubViewport's name, size, own_world_3d, render_target_update_mode
##   camera      the Camera3D's projection, keep_aspect, fov, near, far, cull_mask, current
##   map         the MapBuilder's spawn_a, spawn_b and zone_center (the camera's places come from them)
##   frames      one record per frame the viewport draws, from the frame it enters the tree ("ready": drawn at the end
##               of that frame, before its first _process) to the last before finish(): "frame" (the warm-up's _frames
##               after that frame's _process), the camera's global transform (basis columns "x", "y", "z", "origin")
##   finish      the frame whose _process calls finish() (the viewport is freed before that frame is drawn)
##   fighters    the CharacterModels it builds, in order: the outfit (bundle) and whether the enemy outline is on
##   kept        after finish(): "count" (kept.size(), the number the warm-up's mark prints), "map_keys" the map_kit
##               keys whose material it keeps (sorted), "others" the other kept materials (the fighters') as [class,
##               resource_name, how many] (sorted), "map_not_kept" the map_kit keys whose material it does not keep
##               (sorted: the prop sets', which _keep_materials() does not reach: a MultiMeshInstance3D is no
##               MeshInstance3D)

const SOURCES := ["scripts/shader_warmup.gd", "scripts/map_builder.gd", "scripts/map_kit.gd"]

## scripts/shader_warmup.gd, loaded once the autoloads are in the tree (it names Game and CharacterModel, which a
## script given with -s cannot see when it is compiled)
var W: GDScript
var out_dir := ""
var pin := ""
var fails := 0
var warm: SubViewport
var frames: Array = []
var finish_frame := -1
## read when the warm-up is ready (it frees itself at its finish)
var vp_rec := {}
var cam_rec := {}
var map_rec := {}
var fighters: Array = []
var spawn_a := Vector3.ZERO
var spawn_b := Vector3.ZERO
var zone_center := Vector3.ZERO
var kit_mats := {}
var kept_count := -1
var kept_map: Array = []
var kept_others: Array = []
var map_not_kept: Array = []


## Runs after the warm-up's own _process each frame (a higher process_priority runs later), so it sees the camera
## where the viewport draws it that frame.
class Probe extends Node:
	var owner_tree: Object

	func _process(_delta: float) -> void:
		owner_tree.call("_probe")


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: ... -s make_warmup_dump.gd -- <absolute output folder> <pin>")
		quit(2)
		return
	out_dir = args[0]
	pin = args[1].strip_edges()
	_run.call_deferred()


func _fail(what: String) -> void:
	fails += 1
	printerr("[golden] FAIL " + what)


func _run() -> void:
	await process_frame          # the autoloads are in the tree and ready
	await process_frame
	W = load("res://scripts/shader_warmup.gd")
	var probe := Probe.new()
	probe.name = "WarmupProbe"
	probe.process_priority = 1000
	probe.owner_tree = self
	root.add_child(probe)
	warm = W.new()
	warm.ready.connect(_on_ready)
	# as loading.gd _finish_boot starts it: under the root, at the end of the frame
	root.add_child.call_deferred(warm)
	var waited := 0
	while is_instance_valid(warm) or finish_frame < 0:
		await process_frame
		waited += 1
		if waited > 200:
			_fail("the warm-up did not finish within 200 frames")
			break
	_write()


func _on_ready() -> void:
	var cam: Camera3D = warm._cam
	vp_rec = {"name": String(warm.name), "size": [warm.size.x, warm.size.y], "own_world_3d": warm.own_world_3d,
		"render_target_update_mode": warm.render_target_update_mode}
	cam_rec = {"projection": cam.projection, "keep_aspect": cam.keep_aspect, "fov": _r(cam.fov), "near": _r(cam.near),
		"far": _r(cam.far), "cull_mask": cam.cull_mask, "current": cam.current}
	spawn_a = warm._map.spawn_a
	spawn_b = warm._map.spawn_b
	zone_center = warm._map.zone_center
	map_rec = {"spawn_a": _val(spawn_a), "spawn_b": _val(spawn_b), "zone_center": _val(zone_center)}
	for m: Node in warm._models:
		fighters.append({"bundle": String(m.bundle), "outline": bool(m.outlined)})
	frames.append(_pose())


func _probe() -> void:
	if not is_instance_valid(warm) or not warm.is_inside_tree() or finish_frame >= 0:
		return
	if warm.is_queued_for_deletion():
		finish_frame = int(warm._frames)
		kit_mats = (warm._map.kit._mats as Dictionary).duplicate()
		_read_kept()
		return
	frames.append(_pose())


func _pose() -> Dictionary:
	var cam: Camera3D = warm._cam
	var t := cam.global_transform
	return {"frame": int(warm._frames), "x": _val(t.basis.x), "y": _val(t.basis.y), "z": _val(t.basis.z),
		"origin": _val(t.origin)}


func _read_kept() -> void:
	var kept: Array = W.kept
	kept_count = kept.size()
	var by_mat := {}
	for k: String in kit_mats:
		by_mat[kit_mats[k]] = k
	var keys := {}
	var others := {}
	for m: Material in kept:
		if by_mat.has(m):
			keys[by_mat[m]] = true
		else:
			var o := "%s|%s" % [m.get_class(), m.resource_name]
			others[o] = int(others.get(o, 0)) + 1
	kept_map = keys.keys()
	kept_map.sort()
	var names := others.keys()
	names.sort()
	for o: String in names:
		kept_others.append([o.get_slice("|", 0), o.get_slice("|", 1), others[o]])
	for k: String in kit_mats:
		if not keys.has(k):
			map_not_kept.append(k)
	map_not_kept.sort()


func _write() -> void:
	var d := {}
	d["meta"] = {
		"about": "Golden of the boot's shader warm-up (scripts/shader_warmup.gd) for the Unity port's world lane, made by Goldens/World/make_warmup_dump.gd (its header says how to run it and what each part holds). Regenerate when the pin moves and a source changed (PLAN 0.1).",
		"pin": pin,
		"godot": Engine.get_version_info().string,
		"sources_sha256": _sources(),
		"profile_bundle": String(root.get_node("Game").profile.get("bundle", "default")),
		"settings_graphics": int(root.get_node("Game").settings.get("graphics", -1)),
	}
	d["constants"] = {"FRAMES": W.FRAMES}
	if vp_rec.is_empty():
		_fail("the warm-up never became ready")
	d["viewport"] = vp_rec
	d["camera"] = cam_rec
	d["map"] = map_rec
	d["frames"] = frames
	d["finish"] = finish_frame
	d["fighters"] = fighters
	d["kept"] = {"count": kept_count, "map_keys": kept_map, "others": kept_others, "map_not_kept": map_not_kept}
	_self_check(d)
	var path := out_dir.path_join("warmup_dump.json")
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("[golden] cannot write " + path)
		quit(2)
		return
	f.store_string(_json(d) + "\n")
	f.close()
	print("[golden] wrote %s: %d frames drawn, finish at %d, %d materials kept (%d map keys), %d fail(s)"
		% [path, frames.size(), finish_frame, kept_count, kept_map.size(), fails])
	quit(1 if fails > 0 else 0)


## What the file must show of shader_warmup.gd: FRAMES frames from each of its three places, then finish().
func _self_check(d: Dictionary) -> void:
	var n: int = W.FRAMES
	if frames.size() != n * 3:
		_fail("%d frames drawn, not FRAMES x 3 = %d" % [frames.size(), n * 3])
	if finish_frame != n * 3:
		_fail("finish() at frame %d, not %d" % [finish_frame, n * 3])
	var a := spawn_a + Vector3(0, 1.6, 0)
	var b := spawn_b + Vector3(0, 1.6, 0)
	var look := zone_center + Vector3(0, 1.0, 0)
	for i in frames.size():
		var r: Dictionary = frames[i]
		var o := Vector3(r.origin[0], r.origin[1], r.origin[2])
		var z := Vector3(r.z[0], r.z[1], r.z[2])
		var want := a if i < n else (b if i < n * 2 else Vector3(0, 30.0, 0))
		if not o.is_equal_approx(want):
			_fail("frame %d: the camera is at %s, not %s" % [i, str(o), str(want)])
		var fwd := (look - want).normalized() if i < n * 2 else Vector3.DOWN
		if (-z).distance_to(fwd) > 1e-5:
			_fail("frame %d: the camera looks along %s, not %s" % [i, str(-z), str(fwd)])
	if kept_count <= 0 or kept_map.is_empty():
		_fail("finish() kept no map material")
	if is_instance_valid(warm):
		_fail("the warm-up is still there after its finish()")


func _sources() -> Dictionary:
	var out := {}
	for s: String in SOURCES:
		var f := FileAccess.open("res://" + s, FileAccess.READ)
		var hc := HashingContext.new()
		hc.start(HashingContext.HASH_SHA256)
		hc.update(f.get_buffer(f.get_length()))
		out[s] = hc.finish().hex_encode()
	return out


func _r(x: float) -> float:
	return snappedf(x, 0.000001)


func _val(v: Variant) -> Variant:
	if v is Vector3:
		return [_r(v.x), _r(v.y), _r(v.z)]
	if v is float:
		return _r(v)
	return v


## JSON with one list entry per line (lists of lists or of dictionaries) and the keys in the order they were added.
func _json(v: Variant, indent := "") -> String:
	if v is Dictionary:
		var parts := []
		for k in v:
			parts.append(indent + "  " + JSON.stringify(k) + ": " + _json(v[k], indent + "  "))
		return "{\n" + ",\n".join(parts) + "\n" + indent + "}"
	if v is Array and v.size() > 0 and (v[0] is Dictionary or v[0] is Array):
		var parts := []
		for e in v:
			parts.append(indent + "  " + JSON.stringify(e))
		return "[\n" + ",\n".join(parts) + "\n" + indent + "]"
	return JSON.stringify(v)
