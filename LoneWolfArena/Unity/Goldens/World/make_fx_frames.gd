extends SceneTree
## Godot-made golden of WHEN the game's visual effects (scripts/effects.gd) show, frame by frame, at the frame rates the
## game runs at, for the Unity port's world lane (lanes/world.txt STEP 3, effects.gd; the review of b9d5d0c, which found
## the port's bursts a particle step behind Godot's and its tweens in the other order). make_fx_dump.gd measures what
## each effect makes at 1 ms frames, made from the scene tree's own clock; this one makes the effects where the game
## makes them, in a node's _physics_process (fighter.gd perform_shot from the fighters' _think: tracer, muzzle_flash,
## impact, hit_spark and its hit_splash, shield_hit; grenade.gd _explode: explosion) or in a node's _process, at 60 or
## 30 frames a second with the physics at the game's 60 ticks (project.godot), and reads every frame as the renderer
## drew it (RenderingServer.frame_post_draw: after the frame's physics steps, its process, the scene tree's timers and
## tweens, its deletions, and the particles' own frame_pre_draw upload of their instance buffer, which a frame_pre_draw
## reader would see a frame late). What Godot 4.7.2 does there, which the port follows
## (Scripts/Game/Effects: Effects.Burst, EffectBurst, EffectsRunner; Tests/Game/World/EffectsTests.cs):
##   - _burst() turns its CPUParticles3D's emitting off before add_child (it emits from its constructor on), places it
##     (global_position), then turns emitting on: set_emitting(true) gives the burst its first update at once (time 0:
##     _update_internal), with get_process_delta_time() (the frame's delta during the process; during the physics step
##     still the last frame's: a frame's physics steps come before its process). The frame's process steps a burst
##     made during the physics step again: such a burst is first drawn 2 steps old; the process passes a burst made
##     during it by (it works on the nodes it had when it began): first drawn 1 step old; a burst goes the step its
##     age (a sum of doubles) passes its lifetime;
##   - that first update emits the particles where the node then stands: at `pos` ("place"). (Before effects.gd's
##     5406d55 the burst was added emitting, so add_child's first update emitted them at the parent's origin, and
##     every burst was drawn from the current scene's origin.)
##   - a SceneTreeTimer counts the frame it was made in (process_timers comes after the process) and fires when its
##     time_left (doubles) is <= 0;
##   - process_tweens steps the tweens oldest first; a PropertyTweener takes its start value at its tween's first step;
##     a callback chained after the tweeners runs in the step that ends them only if time is left over;
##   - hit_splash() on a pool sprite whose tween still runs (more than SPLASH_POOL splashes in a short time: the 8
##     pellets of a blast) kills that tween (its "splash_tween" meta: effects.gd's cba9c5a and 16bbdca) before it makes
##     its own: the old one writes nothing more and its hide() never runs; the new one starts from the scale and
##     modulate hit_splash() set;
##   - explosion()'s ball fades by the alpha of its own copy of the effects' material (effects.gd's 7305756), 0.7 to 0
##     with its growth.
##
## It needs the game's renderer (frame_post_draw, the particles' buffers), so it runs under xvfb-run with Mesa's
## software OpenGL as make_fx_dump.gd does, once at 60 and once at 30 frames a second, with the lane's own user folder
## (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg xvfb-run -a -s "-screen 0 680x400x24" godot --path <worktree>/LoneWolfArena \
##       --rendering-driver opengl3 --resolution 640x360 --fixed-fps 60 \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_fx_frames.gd -- <absolute output folder> <pin>
##   (again with --fixed-fps 30)
## Each run writes <output folder>/fx_frames_<fps>.json and nothing else (no user:// file). Exit code 0: written and
## every self-check passed; 1: a self-check failed (each printed as "[golden] FAIL"); 2: wrong arguments, a frame rate
## other than 60 or 30, or no renderer. Deterministic (randf is seeded; nothing recorded depends on a draw).
##
## THE FILE. Godot space (right-handed, +Y up, -Z forward, metres, seconds); numbers rounded to 1e-6. Frame 0 is the
## frame an effect is made in; a frame is read as it is drawn.
##   meta     the pin, Godot's version, the frame rate, the frame's and the physics step's length, the SHA-256 of
##            the source
##   probes   a burst's age frame by frame: _burst()'s CPUParticles3D (the same settings and the same steps: emitting =
##            false, add_child, global_position, emitting = true) at the origin with spread 0 along +X, one speed
##            (PROBE_SPEED) and no gravity, so that the place of its particles in the buffer the frame drew (multimesh_get_buffer) over
##            the speed is its age; made during the physics step or the process, with lifetimes 0.1 s (a whole number
##            of frames at both rates) and 0.22 s (impact()'s sparks): [frame, age (s) or null, emitting] until the
##            first frame it is not drawn (its particles' transforms zero, emitting false)
##   place    the same probe (0.1 s, made during the physics step) put at PLACE: where its particles are drawn
##            (global: the node's transform times the buffer's place) in frames 0 and 1, and "emitted_at", where they
##            came from (frame 0's place less PROBE_SPEED x the physics probe's age along +X): PLACE
##   calls    effects.gd's own functions made in a node's _physics_process and in its _process: what each makes (the
##            scene's new children, in order: class, name) and the frames it is drawn ([first, last]; a node while it
##            is in the tree, a burst while it emits)
##   explosion  explosion() made during the physics step: the ball's scale, the light's energy and the alpha of the
##            ball's own material frame by frame ([frame, scale, energy, alpha], null once freed)
##   splash   hit_splash() on the pool of SPLASH_POOL sprites: "same_frame" six splashes in one physics step (the
##            two last ones reuse sprites 0 and 1, a body hit over a head hit and a head hit over a body hit),
##            "later" four in one physics step and a fifth three frames later (sprite 0 again, its first tween still
##            running, killed): "calls" [frame, x of the place, headshot], "frames" per frame each sprite's [x of its place,
##            scale, modulate r, g, b, a, visible]

const SOURCES := ["scripts/effects.gd"]
## the probe's particles' speed (m/s) and box: the box is tiny so that capture_aabb() is the particles' place
const PROBE_SPEED := 1.0
const PROBE_BOX := Vector3(0.001, 0.001, 0.003)
## where "place" puts its probe (its parent, the scene, sits at the origin)
const PLACE := Vector3(5.0, 1.0, -6.0)
## the functions "calls" makes, each at a place of its own (the probe's place is the origin)
const CALLS := ["tracer", "muzzle_flash", "impact", "hit_spark", "shield_hit", "shield_break", "shield_form",
	"explosion", "eliminated"]
const SPLASH_SAME_FRAME := [[0, 0.0, false], [0, 0.1, true], [0, 0.2, false], [0, 0.3, true], [0, 0.4, true],
	[0, 0.5, false]]
const SPLASH_LATER := [[0, 0.0, false], [0, 0.1, true], [0, 0.2, false], [0, 0.3, true], [3, 0.4, true]]


## Calls its jobs from its own _physics_process or _process in the frame each names.
class Caller extends Node:
	var main: SceneTree
	var jobs := []          # [frame, "physics" | "process", Callable, done]
	var physics_steps := 0

	func _physics_process(_delta: float) -> void:
		physics_steps += 1
		_run("physics")

	func _process(_delta: float) -> void:
		_run("process")

	func _run(where: String) -> void:
		var f: int = main.get("frame")
		for j in jobs:
			if j[0] == f and j[1] == where and not j[3]:
				j[3] = true
				j[2].call()


## scripts/effects.gd, loaded once the autoloads are in the tree (it names Audio, UI and other autoloads, which a
## script given with -s cannot see when it is compiled)
var E: GDScript
var out_dir := ""
var pin := ""
var fails := 0
var scene: Node3D
var ctx: Node3D
var caller: Caller
var fps := 0
var dt := 0.0
## the frame being made (frame_post_draw ends it) and what each frame's reading calls
var frame := 0
var readers: Array[Callable] = []
var physics_per_frame := []
var _last_steps := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: ... --fixed-fps 60 ... -s make_fx_frames.gd -- <absolute output folder> <pin>")
		quit(2)
		return
	out_dir = args[0]
	pin = args[1].strip_edges()
	_run.call_deferred()


func _fail(what: String) -> void:
	fails += 1
	printerr("[golden] FAIL " + what)


func _post_draw() -> void:
	physics_per_frame.append(caller.physics_steps - _last_steps)
	_last_steps = caller.physics_steps
	for r in readers:
		r.call(frame)
	frame += 1


func _run() -> void:
	await process_frame          # the autoloads are in the tree and ready
	await process_frame
	if RenderingServer.get_current_rendering_method() != "gl_compatibility":
		printerr("[golden] the renderer is %s, not the game's gl_compatibility (xvfb-run, --rendering-driver opengl3)"
			% RenderingServer.get_current_rendering_method())
		quit(2)
		return
	dt = root.get_process_delta_time()
	fps = roundi(1.0 / dt) if dt > 0.0 else 0
	if not fps in [60, 30] or dt != 1.0 / fps:
		printerr("[golden] a frame is %s s, not 1/60 or 1/30 (--fixed-fps 60 or 30)" % str(dt))
		quit(2)
		return
	if Engine.physics_ticks_per_second != 60:
		_fail("the physics runs at %d ticks a second, not the game's 60" % Engine.physics_ticks_per_second)
	E = load("res://scripts/effects.gd")
	scene = Node3D.new()
	scene.name = "FxScene"
	root.add_child(scene)
	current_scene = scene        # effects.gd puts everything under the current scene
	ctx = Node3D.new()
	ctx.name = "Ctx"
	scene.add_child(ctx)
	caller = Caller.new()
	caller.name = "Caller"
	caller.main = self
	scene.add_child(caller)
	E.load_textures()
	if E.splash_tex == null:
		_fail("load_textures() found no v_splat.png")
	E.configure(3, true)
	seed(19)
	RenderingServer.frame_post_draw.connect(_post_draw)
	# the first effects of a run are drawn late (their shaders compile): one of each, then a pause
	E.warm_up(ctx)
	await _frames(60)
	_clear_scene()

	var d := {}
	d["meta"] = {
		"about": "Golden of when the game's visual effects (scripts/effects.gd) show, frame by frame, made where the game makes them, for the Unity port's world lane; made by Goldens/World/make_fx_frames.gd (its header says how to run it and what each part holds). Regenerate when the pin moves and a source changed (PLAN 0.1).",
		"pin": pin,
		"godot": Engine.get_version_info().string,
		"fps": fps,
		"frame_s": _r(dt),
		"physics_ticks": Engine.physics_ticks_per_second,
		"sources_sha256": _sources(),
	}
	d["probes"] = await _probes()
	d["place"] = await _place(d["probes"][0])
	d["calls"] = await _calls()
	d["explosion"] = await _explosion()
	d["splash"] = {"same_frame": await _splash(SPLASH_SAME_FRAME), "later": await _splash(SPLASH_LATER)}
	# every frame read had the physics steps of its rate (1 at 60, 2 at 30)
	for n in physics_per_frame.slice(2):
		if n != 60 / fps:
			_fail("a frame had %d physics steps, not %d" % [n, 60 / fps])
			break

	var path := out_dir.path_join("fx_frames_%d.json" % fps)
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("[golden] cannot write " + path)
		quit(1)
		return
	f.store_string(_json(d) + "\n")
	f.close()
	print("[golden] wrote %s (%d probes, %d calls); %d failures" % [path, d["probes"].size(), d["calls"].size(), fails])
	quit(1 if fails > 0 else 0)


func _frames(n: int) -> void:
	var end := frame + n
	while frame < end:
		await process_frame


func _clear_scene() -> void:
	readers.clear()
	caller.jobs.clear()
	for c in scene.get_children():
		if c != ctx and c != caller:
			c.free()
	E._hole_mmi = null
	E._splash.clear()
	E._splash_next = 0


## A job for frame `at` (counted from now), made in the physics step or the process.
func _job(at: int, where: String, call: Callable) -> void:
	caller.jobs.append([frame + at, where, call, false])


## _burst()'s CPUParticles3D, but spread 0, one speed and no gravity: its particles' place tells its age.
func _probe(life: float, at := Vector3.ZERO) -> CPUParticles3D:
	var p := CPUParticles3D.new()
	p.one_shot = true
	p.explosiveness = 1.0
	p.amount = 2
	p.lifetime = life
	p.local_coords = false
	p.mesh = E._box(PROBE_BOX)
	p.material_override = E._mat(Color(1, 1, 1, 1))
	p.direction = Vector3(1, 0, 0)
	p.spread = 0.0
	p.initial_velocity_min = PROBE_SPEED
	p.initial_velocity_max = PROBE_SPEED
	p.gravity = Vector3.ZERO
	p.scale_amount_min = 0.6
	p.scale_amount_max = 1.2
	p.particle_flag_align_y = true
	p.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	p.emitting = false           # as _burst(): not emitting until it stands where it is put
	scene.add_child(p)
	p.global_position = at
	p.emitting = true
	return p


func _probes() -> Array:
	var out := []
	for life in [0.1, 0.22]:
		for where in ["physics", "process"]:
			_clear_scene()
			var start := frame + 1
			var rec := {"made": where, "life": life, "frames": []}
			var holder := {"p": null, "gone": false}
			_job(1, where, func() -> void: holder["p"] = _probe(life))
			readers.append(func(f: int) -> void:
				var p: CPUParticles3D = holder["p"]
				if p == null or holder["gone"]:
					return
				# the instance buffer the frame drew: 20 floats a particle (a 3x4 transform by rows, colour, custom)
				var buf := RenderingServer.multimesh_get_buffer(p.get_base())
				var drawn := false
				for i in 2:
					var o := i * 20
					var basis_sum := 0.0
					for k in [0, 1, 2, 4, 5, 6, 8, 9, 10]:
						basis_sum += absf(buf[o + k])
					if i == 0:
						drawn = basis_sum > 0.0
					elif (basis_sum > 0.0) != drawn or absf(buf[o + 3] - buf[3]) > 1e-6:
						_fail("probe %s %s: its two particles differ" % [where, str(life)])
					if basis_sum > 0.0 and (absf(buf[o + 7]) > 1e-6 or absf(buf[o + 11]) > 1e-6):
						_fail("probe %s %s: its particles left the X axis" % [where, str(life)])
				if drawn != p.emitting:
					_fail("probe %s %s: drawn %s but emitting %s at frame %d" % [where, str(life), str(drawn),
						str(p.emitting), f - start])
				rec["frames"].append([f - start, _r(buf[3] / PROBE_SPEED) if drawn else null, p.emitting])
				if not drawn:
					holder["gone"] = true)
			while not holder["gone"] and frame < start + 200:
				await process_frame
			if rec["frames"].is_empty() or rec["frames"][0][0] != 0:
				_fail("probe %s %s: not read from the frame it was made in" % [where, str(life)])
			out.append(rec)
	return out


## The probe of 0.1 s made during the physics step at PLACE: where it is drawn and where its particles came from.
## `physics`: the probes' record of the same probe at the origin (its age in frame 0).
func _place(physics: Dictionary) -> Dictionary:
	_clear_scene()
	if physics["made"] != "physics" or physics["life"] != 0.1 or physics["frames"].is_empty():
		_fail("place: the first probe is not the physics one of 0.1 s")
		return {}
	var rec := {"at": _val(PLACE), "made": "physics", "life": 0.1, "frames": []}
	var holder := {"p": null}
	var start := frame + 1
	_job(1, "physics", func() -> void: holder["p"] = _probe(0.1, PLACE))
	readers.append(func(f: int) -> void:
		var p: CPUParticles3D = holder["p"]
		if p == null or f - start > 1:
			return
		if not p.global_position.is_equal_approx(PLACE):
			_fail("place: the probe is at %s, not PLACE" % str(p.global_position))
		var buf := RenderingServer.multimesh_get_buffer(p.get_base())
		var drawn := p.global_transform * Vector3(buf[3], buf[7], buf[11])
		rec["frames"].append([f - start, _r(drawn.x), _r(drawn.y), _r(drawn.z)]))
	while frame < start + 3:
		await process_frame
	if rec["frames"].size() != 2 or rec["frames"][0][0] != 0:
		_fail("place: not read in frames 0 and 1")
		return rec
	var f0: Array = rec["frames"][0]
	var age0: float = physics["frames"][0][1]
	rec["emitted_at"] = [_r(f0[1] - PROBE_SPEED * age0), f0[2], f0[3]]
	return rec


## effects.gd's function `name` called at a place of its own, as a Callable.
func _call_record(name: String) -> Callable:
	var at := Vector3(CALLS.find(name) * 3.0, 1.0, -6.0)
	match name:
		"tracer":
			return func() -> void: E.tracer(ctx, at, at + Vector3(0, 0, -5))
		"muzzle_flash":
			return func() -> void: E.muzzle_flash(ctx, at, Vector3.FORWARD, false)
		"impact":
			return func() -> void: E.impact(ctx, at, Vector3.BACK)
		"hit_spark":
			return func() -> void: E.hit_spark(ctx, at, Vector3.UP, false)
		"shield_hit":
			return func() -> void: E.shield_hit(ctx, at, Vector3.BACK)
		"shield_break":
			return func() -> void: E.shield_break(ctx, at)
		"shield_form":
			return func() -> void: E.shield_form(ctx, Transform3D(Basis(), at))
		"explosion":
			return func() -> void: E.explosion(ctx, at)
		"eliminated":
			return func() -> void: E.eliminated(ctx, at)
	_fail("no call " + name)
	return func() -> void: pass


func _calls() -> Array:
	var out := []
	for where in ["physics", "process"]:
		for name: String in CALLS:
			_clear_scene()
			var rec := {"call": name, "made": where, "things": []}
			var made := []
			var start := frame + 1
			var make := _call_record(name)
			_job(1, where, func() -> void:
				var first := scene.get_child_count()
				make.call()
				for i in range(first, scene.get_child_count()):
					var n := scene.get_child(i)
					if n is MultiMeshInstance3D:
						continue        # the bullet holes' layer stays (BulletHoles_* check it)
					made.append(n)
					rec["things"].append({"class": n.get_class(), "name": String(n.name), "shown": [-1, -1]}))
			readers.append(func(f: int) -> void:
				for i in made.size():
					var n = made[i]            # untyped: a freed node cannot be assigned to a typed variable
					var shown: bool = is_instance_valid(n) and (n as Node).is_inside_tree()
					if shown and n is CPUParticles3D:
						shown = (n as CPUParticles3D).emitting
					if shown and n is Node3D:
						shown = (n as Node3D).visible
					var s: Array = rec["things"][i]["shown"]
					if shown:
						if s[0] < 0:
							s[0] = f - start
						elif s[1] != f - start - 1:
							_fail("%s %s: %s shows again after a gap" % [where, name, rec["things"][i]["class"]])
						s[1] = f - start)
			await _frames(1)
			var end := frame + 200
			while frame < end:
				await process_frame
				var alive := false
				for n in made:
					if is_instance_valid(n):
						alive = true
				if frame > start + 2 and not alive:
					break
			await _frames(1)
			if made.is_empty():
				_fail("%s %s made nothing" % [where, name])
			for t in rec["things"]:
				if t["shown"][0] != 0:
					_fail("%s %s: its %s is not drawn in the frame it was made in" % [where, name, t["class"]])
			out.append(rec)
	return out


func _explosion() -> Dictionary:
	_clear_scene()
	var rec := {"made": "physics", "frames": []}
	var holder := {"ball": null, "light": null}
	var start := frame + 1
	_job(1, "physics", func() -> void:
		var first := scene.get_child_count()
		E.explosion(ctx, Vector3(0, 0.2, -8))
		for i in range(first, scene.get_child_count()):
			var n := scene.get_child(i)
			if n is MeshInstance3D:
				holder["ball"] = n
			elif n is OmniLight3D:
				holder["light"] = n)
	readers.append(func(f: int) -> void:
		if f < start:
			return
		var ball: Variant = holder["ball"]
		var light: Variant = holder["light"]
		rec["frames"].append([f - start, _r((ball as Node3D).scale.x) if is_instance_valid(ball) else null,
			_r((light as OmniLight3D).light_energy) if is_instance_valid(light) else null,
			_r(((ball as MeshInstance3D).material_override as StandardMaterial3D).albedo_color.a)
				if is_instance_valid(ball) else null]))
	await _frames(1)
	while frame < start + 40:
		await process_frame
	await _frames(1)
	return rec


func _splash(calls: Array) -> Dictionary:
	_clear_scene()
	var rec := {"calls": calls, "frames": []}
	var start := frame + 1
	for c in calls:
		var x: float = c[1]
		var head: bool = c[2]
		_job(1 + c[0], "physics", func() -> void: E.hit_splash(ctx, Vector3(x, 1.2, -4), head))
	readers.append(func(f: int) -> void:
		if f < start:
			return
		var row := []
		for sp: Sprite3D in E._splash:
			row.append([_r(sp.global_position.x), _r(sp.scale.x), _r(sp.modulate.r), _r(sp.modulate.g),
				_r(sp.modulate.b), _r(sp.modulate.a), sp.visible])
		rec["frames"].append([f - start, row]))
	await _frames(1)
	while frame < start + 26:
		await process_frame
	await _frames(1)
	if E._splash.size() != E.SPLASH_POOL:
		_fail("the splash pool holds %d sprites, not SPLASH_POOL" % E._splash.size())
	return rec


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


func _val(v: Vector3) -> Array:
	return [_r(v.x), _r(v.y), _r(v.z)]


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
