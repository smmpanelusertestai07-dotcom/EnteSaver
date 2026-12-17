extends SceneTree
## Godot-made golden of the game's VISUAL EFFECTS (scripts/effects.gd) for the Unity port's world lane (lanes/world.txt
## STEP 3, "effects.gd"): what each of its functions makes, with the game's own code at the pin: the tracer, the muzzle
## flash and its light, the particle bursts of the impacts, hits, shields, the explosion and the elimination, the
## bullet holes (their one MultiMesh, its ring of MAX_HOLES, the rule that clears them, the texture drawn in code), the
## player's hit splash (its pool and its tween), the explosion's ball and light, the ELIMINATED tag, configure()'s
## table, impact_kind()'s table and warm_up(). The Unity port (Scripts/Game/Effects: Effects.cs, EffectBurst.cs,
## EffectsRunner.cs, with Shaders/Resources/WorldEffect.shader) is compared with it by an EditMode test
## (Tests/Game/World/EffectsTests.cs).
##
## It needs the game's renderer (headless, a MultiMesh keeps no transforms and CPUParticles3D.capture_aabb() sees no
## particle), so it runs under xvfb-run with Mesa's software OpenGL, as make_zone_dump.gd does, at a fixed 1000 frames
## a second (every frame is 1 ms of game time, so the timers, tweens and particles are measured to the millisecond),
## with the lane's own user folder (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg xvfb-run -a -s "-screen 0 680x400x24" godot --path <worktree>/LoneWolfArena \
##       --rendering-driver opengl3 --resolution 640x360 --fixed-fps 1000 \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_fx_dump.gd -- <absolute output folder> <pin>
## It writes <output folder>/fx_dump.json and nothing else (no user:// file). Exit code 0: written and every
## self-check passed; 1: a self-check failed (each printed as "[golden] FAIL"); 2: wrong arguments, not 1 ms a frame,
## no renderer or no window of 640 x 360. The random parts (a muzzle flash's roll, the particles' directions, speeds and
## sizes) are not in the file, but what bounds them is ("emission", its particles drawn after seed(PROBE_SEED)): a run
## gives the same file every time.
##
## THE FILE. Godot space (right-handed, +Y up, -Z forward, metres, seconds); numbers rounded to 1e-6. A basis is its
## three COLUMNS (the local X, Y and Z axes). Lists hold one record per line.
##   meta        the pin, Godot's version, the frame time, the SHA-256 of the sources
##   constants   effects.gd's constants (HIDDEN_HOLE as basis and origin)
##   configure   configure(level, full) for every level and both settings: lights_enabled, particle_share
##   materials   every key of _mat()'s cache after the run, with the StandardMaterial3D's values
##   meshes      every key of _meshes (the box and quad sizes)
##   tracer      tracer(from, to) for a few shots: null where nothing is made, else the box's size, its material key,
##               shadow casting, layers and global transform (basis columns and origin), and when it is freed
##   muzzle      muzzle_flash(pos, dir, big) with the lights on and off: the quad, its material key, its global
##               position and the lengths of its basis (a random roll about its own -Z: its billboard material draws
##               no roll), the light's values, and when each is freed
##   bursts      the CPUParticles3D every effect function makes (particle_share 1): its values, global position, when
##               freed; "amounts" each burst size at particle_share 1, 0.5, 0.25 (the rounding)
##   holes       the bullet holes: the MultiMeshInstance3D's name, layers, shadow casting, quad, material (its values and
##               its texture: format, size, mipmaps and every byte, mipmaps included, as hex), the clearing timer; the
##               45 impacts of "impacts" and every slot's transform after them; "clear" the slots _clear_old_holes
##               empties when hole 3 is [ms] old (its tick moved back; the others new), ages clear of the 12000 ms edge
##   splash      hit_splash(): the Sprite3D's values, which sprite each of 6 splashes uses, and its scale and alpha
##               at times after a splash (the tween), headshot and not
##   explosion   the ball (SphereMesh values and the AABB of its vertices, the key of the _mat() material its own
##               material copies, "own_material" whether it is a copy) and its scale, transparency and its own
##               material's alpha at times ([t, scale, transparency, energy, alpha]: the ball fades by that alpha,
##               effects.gd's 7305756; its transparency stays 0), the light's values and energy at times, when each is
##               freed
##   eliminated  the ELIMINATED Label3D's values, its alpha and outline alpha at times, when it is freed
##   warm_up     what warm_up() adds to the scene (class, name, layers of every visual), and its SubViewport and camera
##   impact_kind impact_kind() for named nodes, their parents and the groups "metal" / "wood"
##   emission    probes of CPUParticles3D's emission with _burst()'s settings (one shot, explosiveness 1, spread 55, the
##               given direction, the speed range, the gravity, the align_y flag): 4000 particles, and the AABB
##               capture_aabb() gives after [frames] frames of 1 ms, as Godot gives it (in the emitter's own space,
##               made as _burst() makes its bursts: emitting off until it is placed, so the particles come from the
##               emitter's place: make_fx_frames.gd "place"; it holds the particles' boxes too): the test takes the
##               difference between frames 100 and 250, which cancels both, and so reads the bounds of the particles'
##               velocities, which the port's emission must fill
##   frame       one frame of the game's renderer (the Compatibility renderer, 640 x 360) with the effects' own
##               materials (the tracer's, the impact dust's, the explosion ball's own copy at its start with an
##               instance transparency, the muzzle flash's with its texture) on quads that face an orthographic
##               camera, and hit_splash()'s own Sprite3D (its tween stopped), under an environment with no tone map,
##               adjustment, glow or fog: with
##               nothing to tone, the renderer draws straight into the 8-bit screen, the albedo x texture x modulate
##               made linear with its srgb_to_linear and written out with its linear_to_srgb, and the GPU blends those
##               sRGB values (ADD: alpha x colour + background; MIX: alpha x colour + (1 - alpha) x background). The
##               textured patches show their texture at one texel a pixel, each pixel's centre on a texel's centre (no
##               filtering). Per patch: "rect" [left, top, width, height] in pixels, "uv" at its top left and bottom
##               right, "background" the frame's bytes around it (black, or a grey quad behind it), "material" the
##               _mat() key ("Sprite3D" for the splash), "texture", "modulate" (the instance's colour and alpha: a
##               Sprite3D's modulate), "transparency" (a GeometryInstance3D's: the explosion ball's tween runs it from 0
##               to 1, but the Compatibility renderer does not draw it, so the ball patch at 0.5 shows its material's
##               alpha alone, and the maths leave it out), and "samples" [u, v, r, g, b] at pixel centres, on the
##               textured patches followed by the texel Godot's import made there [r, g, b, a] (bytes). A self-check
##               computes every sample from that maths and that texel; each must be within 2 bytes.

const SOURCES := ["scripts/effects.gd"]
const DT := 0.001
const PROBE_AMOUNT := 4000
## the emission probes' draws: Godot seeds its generator at random when it starts, this makes each run the same
const PROBE_SEED := 19
## the frame: its size, the orthographic camera's pixels a metre (its size is H / PX_M = 11.25 m), the sampling steps
const W := 640
const H := 360
const PX_M := 32.0
const STEP_X := 12
const STEP_Y := 8
const GREY := 0.5
## name, pixel rect [left, top, width, height], background; the muzzle patch shows the middle of its 512 x 512 texture
const FRAME_PATCHES := [
	["tracer_black", [16, 12, 96, 48], "black"],
	["tracer_grey", [136, 12, 96, 48], "grey"],
	["dust_grey", [256, 12, 96, 48], "grey"],
	["fireball_grey", [376, 12, 96, 48], "grey"],
	["muzzle_black", [16, 84, 288, 256], "black"],
	["splash_grey", [400, 100, 192, 192], "grey"],
]
const MUZZLE_UV := [Vector2(112.0 / 512.0, 128.0 / 512.0), Vector2(400.0 / 512.0, 384.0 / 512.0)]
## the explosion ball's transparency in the frame (its tween runs it from 0 to 1)
const FIREBALL_TRANSPARENCY := 0.5

## scripts/effects.gd, loaded once the autoloads are in the tree (it names Audio, UI and other autoloads, which a
## script given with -s cannot see when it is compiled)
var E: GDScript
var out_dir := ""
var pin := ""
var fails := 0
var scene: Node3D
var ctx: Node3D


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: ... --fixed-fps 1000 ... -s make_fx_dump.gd -- <absolute output folder> <pin>")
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
	if RenderingServer.get_current_rendering_method() != "gl_compatibility":
		printerr("[golden] the renderer is %s, not the game's gl_compatibility (xvfb-run, --rendering-driver opengl3)"
			% RenderingServer.get_current_rendering_method())
		quit(2)
		return
	if root.size != Vector2i(W, H):
		printerr("[golden] the window is %s, not %d x %d (--resolution 640x360)" % [str(root.size), W, H])
		quit(2)
		return
	var dt := root.get_process_delta_time()
	if absf(dt - DT) > 1e-9:
		printerr("[golden] a frame is %s s, not %s (--fixed-fps 1000)" % [str(dt), str(DT)])
		quit(2)
		return
	E = load("res://scripts/effects.gd")
	scene = Node3D.new()
	scene.name = "FxScene"
	root.add_child(scene)
	current_scene = scene        # effects.gd puts everything under the current scene
	ctx = Node3D.new()
	ctx.name = "Ctx"
	scene.add_child(ctx)
	E.load_textures()
	if E.muzzle_tex == null or E.splash_tex == null:
		_fail("load_textures() found no muzzle_flash.png or v_splat.png")

	var d := {}
	d["meta"] = {
		"about": "Golden of the game's visual effects (scripts/effects.gd) for the Unity port's world lane, made by Goldens/World/make_fx_dump.gd (its header says how to run it and what each part holds). Regenerate when the pin moves and a source changed (PLAN 0.1).",
		"pin": pin,
		"godot": Engine.get_version_info().string,
		"frame_s": DT,
		"sources_sha256": _sources(),
	}
	d["constants"] = {"MAX_HOLES": E.MAX_HOLES, "HOLE_LIFE_S": _r(E.HOLE_LIFE_S),
		"HIDDEN_HOLE": _xform(E.HIDDEN_HOLE), "SPLASH_POOL": E.SPLASH_POOL,
		"SPLASH_LIFE": _r(E.SPLASH_LIFE), "IMPACT_GAP_MS": E.IMPACT_GAP_MS,
		"ELIMINATED_S": _r(E.ELIMINATED_S)}

	var conf := []
	for level in 4:
		for full in [true, false]:
			E.configure(level, full)
			conf.append({"level": level, "full": full, "lights_enabled": E.lights_enabled,
				"particle_share": _r(E.particle_share)})
	d["configure"] = conf
	E.configure(3, true)
	# the first effect of a run is drawn late (its shaders compile): one of each, then a pause, before anything is timed
	E.tracer(ctx, Vector3(0, -40, 0), Vector3(0, -40, -5))
	E.muzzle_flash(ctx, Vector3(0, -40, 0), Vector3.FORWARD, true)
	E.impact(ctx, Vector3(0, -40, 0), Vector3.UP)
	for i in 1200:
		await process_frame
	_clear_scene()
	E._hole_mmi = null

	d["tracer"] = await _tracers()
	d["muzzle"] = await _muzzles()
	d["bursts"] = await _bursts()
	d["holes"] = await _holes()
	d["splash"] = await _splash()
	d["explosion"] = await _explosion()
	d["eliminated"] = await _eliminated()
	d["warm_up"] = await _warm_up()
	d["impact_kind"] = _impact_kinds()
	d["emission"] = await _emission()
	d["frame"] = await _frame()

	# the caches, after every function ran
	var mats := []
	for k: String in E._mats:
		var m: StandardMaterial3D = E._mats[k]
		var e := {"key": k}
		e.merge(_std(m))
		mats.append(e)
	d["materials"] = mats
	var meshes := []
	for k: String in E._meshes:
		var m: Mesh = E._meshes[k]
		if m is BoxMesh:
			meshes.append({"key": k, "class": "BoxMesh", "size": _val((m as BoxMesh).size)})
		elif m is QuadMesh:
			var q := m as QuadMesh
			meshes.append({"key": k, "class": "QuadMesh", "size": _val(q.size), "orientation": q.orientation,
				"center_offset": _val(q.center_offset)})
		else:
			_fail("an unknown mesh in _meshes: " + k)
	d["meshes"] = meshes

	var path := out_dir.path_join("fx_dump.json")
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("[golden] cannot write " + path)
		quit(1)
		return
	f.store_string(_json(d) + "\n")
	f.close()
	var n := 0
	for p in FRAME_PATCHES:
		n += d["frame"][p[0]]["samples"].size()
	print("[golden] wrote %s (%d materials, %d bursts, %d frame samples); %d failures" % [path, mats.size(),
		d["bursts"]["calls"].size(), n, fails])
	quit(1 if fails > 0 else 0)


## The nodes a call adds under the scene (its direct children after `first`).
func _added(first: int) -> Array:
	var out := []
	for i in range(first, scene.get_child_count()):
		out.append(scene.get_child(i))
	return out


## Frames until each node is freed (at most `cap`), in seconds: one frame is DT.
func _lifetimes(nodes: Array, cap := 3000) -> Array:
	var out := []
	out.resize(nodes.size())
	out.fill(-1.0)
	var left := nodes.size()
	var frame := 0
	while left > 0 and frame < cap:
		await process_frame
		frame += 1
		for i in nodes.size():
			if out[i] < 0.0 and not is_instance_valid(nodes[i]):
				out[i] = _r(frame * DT)
				left -= 1
	return out


func _clear_scene() -> void:
	for c in scene.get_children():
		if c != ctx:
			c.free()


func _tracers() -> Array:
	var shots := [[Vector3(0, 1.5, 0), Vector3(0, 1.5, -20)], [Vector3(1, 1.4, 2), Vector3(13, 1.1, -3)],
		[Vector3(0, 1.5, 0), Vector3(20, 1.5, 0)], [Vector3(-2, 2, 4), Vector3(-2.5, 0.2, -7)],
		[Vector3(0, 1, 0), Vector3(0, 9, 0.05)], [Vector3(0, 1, 0), Vector3(0.3, 1.2, -0.4)],
		[Vector3(0, 1, 0), Vector3(0.65, 1, 0)]]
	var out := []
	for s in shots:
		var first := scene.get_child_count()
		E.tracer(ctx, s[0], s[1])
		var made := _added(first)
		if made.is_empty():
			out.append({"from": _val(s[0]), "to": _val(s[1]), "made": null})
			continue
		if made.size() != 1 or not (made[0] is MeshInstance3D):
			_fail("tracer made %d nodes" % made.size())
			continue
		var mi: MeshInstance3D = made[0]
		var e := {"from": _val(s[0]), "to": _val(s[1]), "made": {"class": mi.get_class(),
			"mesh": _mesh_key(mi.mesh), "material": _mat_key(mi.material_override), "cast_shadow": mi.cast_shadow,
			"layers": mi.layers, "xform": _xform(mi.global_transform)}}
		var life: Array = await _lifetimes([mi])
		e["made"]["life_s"] = life[0]
		out.append(e)
	return out


func _muzzles() -> Array:
	var cases := [[Vector3(0, 1.4, 0), Vector3(0, 0, -1), false, true], [Vector3(2, 1.3, -1), Vector3(0.6, 0, -0.8), true, true],
		[Vector3(0, 1.4, 0), Vector3(0, 0, -1), false, false], [Vector3(-1, 1.2, 3), Vector3(0, 0.6, -0.8), true, false]]
	var out := []
	for c in cases:
		E.lights_enabled = c[3]
		var first := scene.get_child_count()
		E.muzzle_flash(ctx, c[0], c[1], c[2])
		var made := _added(first)
		var e := {"pos": _val(c[0]), "dir": _val(c[1]), "big": c[2], "lights": c[3], "nodes": []}
		for n in made:
			if n is MeshInstance3D:
				var mi := n as MeshInstance3D
				var b := mi.global_transform.basis
				e["nodes"].append({"class": "MeshInstance3D", "mesh": _mesh_key(mi.mesh),
					"material": _mat_key(mi.material_override), "cast_shadow": mi.cast_shadow, "layers": mi.layers,
					"position": _val(mi.global_position),
					"basis_lengths": _val(Vector3(b.x.length(), b.y.length(), b.z.length())),
					"roll_axis": _val(b.z)})
			elif n is OmniLight3D:
				var l := n as OmniLight3D
				e["nodes"].append(_light(l))
			else:
				_fail("muzzle_flash made a " + n.get_class())
		var life: Array = await _lifetimes(made)
		for i in made.size():
			e["nodes"][i]["life_s"] = life[i]
		out.append(e)
	E.lights_enabled = true
	return out


func _light(l: OmniLight3D) -> Dictionary:
	return {"class": "OmniLight3D", "color": _val(l.light_color), "energy": _r(l.light_energy),
		"range": _r(l.omni_range), "attenuation": _r(l.omni_attenuation), "shadow": l.shadow_enabled,
		"layers": l.layers, "cull_mask": l.light_cull_mask, "specular": _r(l.light_specular),
		"position": _val(l.global_position)}


func _burst_record(p: CPUParticles3D) -> Dictionary:
	var box := p.mesh as BoxMesh
	return {"amount": p.amount, "lifetime": _r(p.lifetime), "one_shot": p.one_shot,
		"explosiveness": _r(p.explosiveness), "randomness": _r(p.randomness),
		"lifetime_randomness": _r(p.lifetime_randomness), "local_coords": p.local_coords,
		"fixed_fps": p.fixed_fps, "fract_delta": p.fract_delta, "draw_order": p.draw_order,
		"mesh": _mesh_key(box), "material": _mat_key(p.material_override), "direction": _val(p.direction),
		"spread": _r(p.spread), "flatness": _r(p.flatness), "velocity": [_r(p.initial_velocity_min), _r(p.initial_velocity_max)],
		"gravity": _val(p.gravity), "scale": [_r(p.scale_amount_min), _r(p.scale_amount_max)],
		"align_y": p.particle_flag_align_y, "rotate_y": p.particle_flag_rotate_y, "disable_z": p.particle_flag_disable_z,
		"damping": [_r(p.damping_min), _r(p.damping_max)], "angle": [_r(p.angle_min), _r(p.angle_max)],
		"emission_shape": p.emission_shape, "color": _val(p.color), "cast_shadow": p.cast_shadow,
		"layers": p.layers, "emitting": p.emitting, "position": _val(p.global_position)}


func _bursts() -> Dictionary:
	var calls := [
		["impact", func(): E.impact(ctx, Vector3(1, 1.2, -3), Vector3(0, 0, 1))],
		["impact_floor", func(): E.impact(ctx, Vector3(2, 0, -1), Vector3(0, 1, 0))],
		["hit_spark", func(): E.hit_spark(ctx, Vector3(0, 1.3, -5), Vector3(0.6, 0, 0.8), false)],
		["hit_spark_head", func(): E.hit_spark(ctx, Vector3(0, 1.7, -5), Vector3(0, 0, 1), true)],
		["shield_hit", func(): E.shield_hit(ctx, Vector3(3, 1, -2), Vector3(-1, 0, 0))],
		["shield_break", func(): E.shield_break(ctx, Vector3(3, 0, -2))],
		["shield_form", func(): E.shield_form(ctx, Transform3D(Basis(Vector3.UP, 0.7), Vector3(4, 0, -6)))],
		["explosion", func(): E.explosion(ctx, Vector3(-3, 0.2, -8))],
		["eliminated", func(): E.eliminated(ctx, Vector3(5, 0, -9))],
	]
	var out := []
	for c in calls:
		var first := scene.get_child_count()
		(c[1] as Callable).call()
		var made := _added(first)
		var parts := []
		var watch := []
		for n in made:
			if n is CPUParticles3D:
				parts.append(_burst_record(n))
				watch.append(n)
		var life: Array = await _lifetimes(watch)
		for i in parts.size():
			parts[i]["life_s"] = life[i]
		out.append({"call": c[0], "bursts": parts})
		_clear_scene()
	var amounts := []
	for a in [7, 4, 6, 10, 8, 46, 14, 12, 40, 20, 18]:
		var row := [a]
		for share in [1.0, 0.5, 0.25]:
			E.particle_share = share
			var first := scene.get_child_count()
			E._burst(scene, Vector3.ZERO, Vector3.UP, Color.WHITE, a, 1.0, 0.05, 0.1)
			var made := _added(first)
			row.append((made[0] as CPUParticles3D).amount)
		amounts.append(row)
		_clear_scene()
	E.particle_share = 1.0
	return {"calls": out, "amounts": amounts}


func _holes() -> Dictionary:
	_clear_scene()
	E._hole_mmi = null
	var impacts := []
	for i in E.MAX_HOLES + 5:
		var n: Vector3 = [Vector3(0, 0, 1), Vector3(1, 0, 0), Vector3(0, 1, 0), Vector3(-0.6, 0, 0.8), Vector3(0, -1, 0)][i % 5]
		var p := Vector3(0.25 * i - 5.0, 1.0 + 0.01 * i, -3.0 - 0.05 * i)
		impacts.append([_val(p), _val(n)])
		E.impact(ctx, p, n)
	var mmi: MultiMeshInstance3D = E._hole_mmi
	if mmi == null or mmi.get_parent() != scene:
		_fail("impact() made no BulletHoles layer under the scene")
		return {}
	var mm := mmi.multimesh
	var slots := []
	for i in mm.instance_count:
		slots.append(_xform(mm.get_instance_transform(i)))
	var mat := mmi.material_override as StandardMaterial3D
	var tex := mat.albedo_texture
	var img := tex.get_image()
	var timer: Timer = null
	for c in mmi.get_children():
		if c is Timer:
			timer = c
	var out := {"name": String(mmi.name), "layers": mmi.layers, "cast_shadow": mmi.cast_shadow,
		"transform_format": mm.transform_format, "instance_count": mm.instance_count, "mesh": _mesh_key(mm.mesh),
		"material": _std(mat),
		"texture": {"class": tex.get_class(), "width": img.get_width(), "height": img.get_height(),
			"format": img.get_format(), "mipmaps": img.get_mipmap_count(), "hex": img.get_data().hex_encode()},
		"timer": {"wait_time": _r(timer.wait_time), "autostart": timer.autostart, "one_shot": timer.one_shot},
		"impacts": impacts, "hole_count": E.hole_count(), "next": E._hole_next, "slots": slots}
	if E.hole_count() != E.MAX_HOLES:
		_fail("%d holes after %d impacts" % [E.hole_count(), impacts.size()])
	# _clear_old_holes: a hole goes when it is more than HOLE_LIFE_S old (ticks in ms)
	# (ages clear of the 12000 ms edge: _clear_old_holes reads the clock itself, a millisecond or so later)
	var clear := []
	for age in [0, 6000, 11900, 12100, 30000]:
		var now := Time.get_ticks_msec()
		for i in E.MAX_HOLES:
			E._hole_born[i] = now
		E._hole_born[3] = now - age
		E._clear_old_holes()
		var gone := []
		for i in E.MAX_HOLES:
			if E._hole_born[i] < 0:
				gone.append(i)
		clear.append({"age_ms": age, "cleared": gone, "hole_count": E.hole_count(),
			"slot3": _xform(mm.get_instance_transform(3))})
	out["clear"] = clear
	_clear_scene()
	E._hole_mmi = null
	return out


func _splash() -> Dictionary:
	_clear_scene()
	E._splash.clear()
	E._splash_next = 0
	var order := []
	var sprites := []
	for i in 6:
		E.hit_splash(ctx, Vector3(0.1 * i, 1.2, -4), i % 2 == 1)
		var sp: Sprite3D = null
		# the sprite this splash used: the one at its position
		for s: Sprite3D in E._splash:
			if s.global_position.is_equal_approx(Vector3(0.1 * i, 1.2, -4)):
				sp = s
		if sp == null:
			_fail("hit_splash %d used no sprite" % i)
			continue
		if not sprites.has(sp):
			sprites.append(sp)
		order.append(sprites.find(sp))
	var s0: Sprite3D = sprites[0]
	var out := {"pool_order": order, "sprites": sprites.size(),
		"sprite": {"texture": s0.texture.resource_path, "texture_size": [s0.texture.get_width(), s0.texture.get_height()],
			"billboard": s0.billboard, "shaded": s0.shaded, "no_depth_test": s0.no_depth_test,
			"render_priority": s0.render_priority, "pixel_size": _r(s0.pixel_size), "cast_shadow": s0.cast_shadow,
			"centered": s0.centered, "offset": _val(s0.offset), "alpha_cut": s0.alpha_cut,
			"double_sided": s0.double_sided, "transparent": s0.transparent, "texture_filter": s0.texture_filter,
			"layers": s0.layers}}
	# the tween of one fresh splash, body and head
	var tweens := {}
	for head in [false, true]:
		_clear_scene()
		E._splash.clear()
		E._splash_next = 0
		E.hit_splash(ctx, Vector3(0, 1.2, -4), head)
		var sp: Sprite3D = E._splash[0]
		var samples := [[0.0, _val(sp.scale), _val(sp.modulate), sp.visible]]
		var frame := 0
		for t in [0.05, 0.125, 0.2, 0.249, 0.26, 0.3]:
			while frame * DT < t - 1e-9:
				await process_frame
				frame += 1
			samples.append([_r(frame * DT), _val(sp.scale), _val(sp.modulate), sp.visible])
		tweens["head" if head else "body"] = samples
	out["tween"] = tweens
	_clear_scene()
	E._splash.clear()
	return out


func _explosion() -> Dictionary:
	_clear_scene()
	E.lights_enabled = true
	var first := scene.get_child_count()
	E.explosion(ctx, Vector3(-3, 0.2, -8))
	var made := _added(first)
	var ball: MeshInstance3D = null
	var light: OmniLight3D = null
	for n in made:
		if n is MeshInstance3D:
			ball = n
		elif n is OmniLight3D:
			light = n
	var sm := ball.mesh as SphereMesh
	var box := sm.get_aabb()
	var out := {"ball": {"mesh": {"class": sm.get_class(), "radius": _r(sm.radius), "height": _r(sm.height),
			"radial_segments": sm.radial_segments, "rings": sm.rings, "is_hemisphere": sm.is_hemisphere,
			"aabb": [_val(box.position), _val(box.size)]},
			"material": _mat_key(ball.material_override),
			"own_material": not E._mats.values().has(ball.material_override),
			"cast_shadow": ball.cast_shadow, "layers": ball.layers,
			"position": _val(ball.global_position)},
		"light": _light(light)}
	var samples := []
	var frame := 0
	var ball_life := -1.0
	var light_life := -1.0
	for t in [0.0, 0.05, 0.1, 0.2, 0.249, 0.3, 0.35, 0.399, 0.45]:
		while frame * DT < t - 1e-9:
			await process_frame
			frame += 1
			if ball_life < 0.0 and not is_instance_valid(ball):
				ball_life = _r(frame * DT)
			if light_life < 0.0 and not is_instance_valid(light):
				light_life = _r(frame * DT)
		samples.append([_r(frame * DT), _val(ball.scale) if is_instance_valid(ball) else null,
			_r(ball.transparency) if is_instance_valid(ball) else null,
			_r(light.light_energy) if is_instance_valid(light) else null,
			_r((ball.material_override as StandardMaterial3D).albedo_color.a) if is_instance_valid(ball) else null])
	out["samples"] = samples
	out["ball"]["life_s"] = ball_life
	out["light"]["life_s"] = light_life
	_clear_scene()
	return out


func _eliminated() -> Dictionary:
	_clear_scene()
	var first := scene.get_child_count()
	E.eliminated(ctx, Vector3(5, 0, -9))
	var made := _added(first)
	var l: Label3D = null
	for n in made:
		if n is Label3D:
			l = n
	var out := {"name": String(l.name), "text": l.text, "billboard": l.billboard, "no_depth_test": l.no_depth_test,
		"fixed_size": l.fixed_size, "pixel_size": _r(l.pixel_size), "font_size": l.font_size,
		"outline_size": l.outline_size, "modulate": _val(l.modulate), "outline_modulate": _val(l.outline_modulate),
		"font": l.font.get_class() if l.font != null else null, "cast_shadow": l.cast_shadow, "layers": l.layers,
		"position": _val(l.global_position), "horizontal_alignment": l.horizontal_alignment,
		"vertical_alignment": l.vertical_alignment, "render_priority": l.render_priority,
		"outline_render_priority": l.outline_render_priority, "shaded": l.shaded, "double_sided": l.double_sided}
	var samples := []
	var frame := 0
	var life := -1.0
	for t in [0.0, 1.0, 1.15, 1.2, 1.35, 1.5, 1.55, 1.6, 1.69, 1.75]:
		while frame * DT < t - 1e-9:
			await process_frame
			frame += 1
			if life < 0.0 and not is_instance_valid(l):
				life = _r(frame * DT)
		if is_instance_valid(l):
			samples.append([_r(frame * DT), _r(l.modulate.a), _r(l.outline_modulate.a)])
		else:
			samples.append([_r(frame * DT), null, null])
	out["samples"] = samples
	out["life_s"] = life
	_clear_scene()
	return out


func _warm_up() -> Dictionary:
	_clear_scene()
	E._hole_mmi = null
	E._splash.clear()
	var first := scene.get_child_count()
	E.warm_up(ctx)
	var made := _added(first)
	var nodes := []
	var vp: SubViewport = null
	for n in made:
		if n is SubViewport:
			vp = n
			continue
		var e := {"class": n.get_class(), "name": String(n.name) if not String(n.name).begins_with("@") else "",
			"script": (n.get_script() as Script).resource_path if n.get_script() != null else ""}
		if n is VisualInstance3D:
			e["layers"] = (n as VisualInstance3D).layers
		if n is Node3D:
			e["position"] = _val((n as Node3D).global_position)
		var kids := []
		for k in n.get_children():
			if k is VisualInstance3D:
				kids.append([k.get_class(), (k as VisualInstance3D).layers])
		e["visual_children"] = kids
		nodes.append(e)
	var cam: Camera3D = vp.get_child(0)
	var out := {"nodes": nodes, "viewport": {"size": [vp.size.x, vp.size.y],
			"update_mode": vp.render_target_update_mode},
		"camera": {"cull_mask": cam.cull_mask, "xform": _xform(cam.global_transform), "current": cam.current}}
	var life: Array = await _lifetimes([vp])
	out["viewport"]["life_s"] = life[0]
	await process_frame
	_clear_scene()
	E._hole_mmi = null
	E._splash.clear()
	return out


func _impact_kinds() -> Array:
	var cases := [["Container_3", "", ""], ["Crate_1", "", ""], ["WallNorth", "", ""], ["Node", "", "wood"],
		["Node", "", "metal"], ["StaticBody3D", "Navigation", ""], ["StaticBody3D", "Decor", ""], ["Collider", "Navigation", ""],
		["Collider", "Barrels", ""], ["Hit", "Pallet_2", ""], ["FORKLIFT", "", ""], ["Shelf", "", ""], ["Box", "", ""],
		["Plank", "Container", ""], ["Cabinet", "Crate", ""], ["Rail", "", ""], ["Truss", "", ""], ["Tank", "", ""],
		["Metal", "", ""], ["Wood", "", ""], ["Body", "Hitboxes", ""], ["Node", "Parent", "wood"],
		["Container", "", "wood"], ["İstanbul", "", ""], ["CONTAINER", "", ""], ["sub", "Group", ""]]
	var out := []
	for c in cases:
		var parent: Node3D = null
		var n := Node3D.new()
		n.name = c[0]
		if c[1] != "":
			parent = Node3D.new()
			parent.name = c[1]
			parent.add_child(n)
		if c[2] != "":
			(parent if c[0] == "Node" and c[1] == "Parent" else n).add_to_group(c[2])
		out.append([c[0], c[1], c[2], E.impact_kind(n)])
		if parent != null:
			parent.free()
		else:
			n.free()
	out.append([null, "", "", E.impact_kind(null)])
	return out


func _emission() -> Array:
	var probes := [["forward", Vector3(0, 0, 1), 1.0, 1.0, 0.0], ["up", Vector3(0, 1, 0), 1.0, 1.0, 0.0],
		["down", Vector3(0, -1, 0), 1.0, 1.0, 0.0], ["side", Vector3(-0.6, 0, 0.8), 1.0, 1.0, 0.0],
		["speeds", Vector3(0, 1, 0), 2.5, 5.0, 0.0], ["gravity", Vector3(0, 0, 1), 1.0, 1.0, -9.0]]
	var out := []
	for pr in probes:
		_clear_scene()
		seed(PROBE_SEED)
		var p := CPUParticles3D.new()
		p.one_shot = true
		p.explosiveness = 1.0
		p.amount = PROBE_AMOUNT
		p.lifetime = 10.0
		p.local_coords = false
		p.mesh = E._box(Vector3(0.01, 0.01, 0.03))
		p.direction = pr[1]
		p.spread = 55.0
		p.initial_velocity_min = pr[2]
		p.initial_velocity_max = pr[3]
		p.gravity = Vector3(0, pr[4], 0)
		p.scale_amount_min = 0.6
		p.scale_amount_max = 1.2
		p.particle_flag_align_y = true
		p.emitting = false           # as _burst(): not emitting until it stands where it is put
		scene.add_child(p)
		p.global_position = Vector3(1, 2, 3)
		p.emitting = true
		var frame := 0
		var rows := []
		for k in [1, 2, 100, 250]:
			while frame < k:
				await process_frame
				frame += 1
			var box := p.capture_aabb()
			rows.append([frame, _val(box.position), _val(box.end)])
		out.append({"probe": pr[0], "direction": _val(pr[1]), "velocity": [_r(pr[2]), _r(pr[3])], "gravity": _r(pr[4]),
			"amount": PROBE_AMOUNT, "origin": [1.0, 2.0, 3.0], "aabb": rows})
	_clear_scene()
	return out


## A quad of the frame: the pixel rect at depth z, its UV at the top left and the bottom right.
func _frame_quad(rect: Array, uv_tl: Vector2, uv_br: Vector2, z: float, mat: Material) -> MeshInstance3D:
	var left: float = rect[0]
	var top: float = rect[1]
	var x0 := (left - W / 2.0) / PX_M
	var x1 := (left + float(rect[2]) - W / 2.0) / PX_M
	var y1 := (H / 2.0 - top) / PX_M
	var y0 := (H / 2.0 - top - float(rect[3])) / PX_M
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = PackedVector3Array([Vector3(x0, y1, z), Vector3(x1, y1, z), Vector3(x1, y0, z),
		Vector3(x0, y0, z)])
	arrays[Mesh.ARRAY_NORMAL] = PackedVector3Array([Vector3.BACK, Vector3.BACK, Vector3.BACK, Vector3.BACK])
	arrays[Mesh.ARRAY_TEX_UV] = PackedVector2Array([uv_tl, Vector2(uv_br.x, uv_tl.y), uv_br, Vector2(uv_tl.x, uv_br.y)])
	arrays[Mesh.ARRAY_INDEX] = PackedInt32Array([0, 1, 2, 0, 2, 3])
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	return mi


## The material of the first node of `cls` an effect function made.
func _made_material(call: Callable, cls: String, index := 0) -> Material:
	var first := scene.get_child_count()
	call.call()
	var made := _added(first)
	var seen := 0
	for n in made:
		if n.is_class(cls):
			if seen == index:
				return (n as GeometryInstance3D).material_override
			seen += 1
	_fail("no %s made" % cls)
	return null


func _frame() -> Dictionary:
	_clear_scene()
	E._hole_mmi = null
	E._splash.clear()
	E._splash_next = 0
	E.lights_enabled = false
	# the effects' own materials: made by the game's functions, far below
	var p := Vector3(0, -40, 0)
	var mats := {
		"tracer": _made_material(func(): E.tracer(ctx, p, p + Vector3(0, 0, -5)), "MeshInstance3D"),
		"dust": _made_material(func(): E.impact(ctx, p, Vector3.UP), "CPUParticles3D", 1),
		"fireball": _made_material(func(): E.explosion(ctx, p), "MeshInstance3D"),
		"muzzle": _made_material(func(): E.muzzle_flash(ctx, p, Vector3.FORWARD), "MeshInstance3D"),
	}
	_clear_scene()
	E._hole_mmi = null
	E.lights_enabled = true
	if (mats["muzzle"] as StandardMaterial3D).albedo_texture == null:
		_fail("the muzzle flash's material has no texture")

	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0, 0, 0)
	env.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	env.glow_enabled = false
	env.fog_enabled = false
	env.adjustment_enabled = false
	var fr := Node3D.new()
	fr.name = "FxFrame"
	root.add_child(fr)
	var we := WorldEnvironment.new()
	we.environment = env
	fr.add_child(we)
	var cam := Camera3D.new()
	cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	cam.size = H / PX_M
	cam.position = Vector3(0, 0, 10)
	fr.add_child(cam)
	cam.current = true
	var grey := StandardMaterial3D.new()
	grey.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	grey.albedo_color = Color(GREY, GREY, GREY)
	grey.cull_mode = BaseMaterial3D.CULL_DISABLED
	var sprite: Sprite3D = null
	for fp in FRAME_PATCHES:
		var name: String = fp[0]
		var rect: Array = fp[1]
		if fp[2] == "grey":
			fr.add_child(_frame_quad([rect[0] - 8, rect[1] - 8, rect[2] + 16, rect[3] + 16], Vector2.ZERO, Vector2.ONE,
				-1.0, grey))
		if name == "splash_grey":
			# hit_splash()'s own sprite, its tween stopped at its start, scaled to one texel a pixel
			E.hit_splash(ctx, Vector3((rect[0] + rect[2] / 2.0 - W / 2.0) / PX_M, (H / 2.0 - rect[1] - rect[3] / 2.0) / PX_M,
				0.0), false)
			for tw in get_processed_tweens():
				tw.kill()
			sprite = E._splash[0]
			sprite.scale = Vector3.ONE * (float(rect[2]) / PX_M) / (sprite.pixel_size * sprite.texture.get_width())
			continue
		var uv: Array = MUZZLE_UV if name == "muzzle_black" else [Vector2.ZERO, Vector2.ONE]
		var mi := _frame_quad(rect, uv[0], uv[1], 0.0, mats[name.get_slice("_", 0)])
		if name == "fireball_grey":
			mi.transparency = FIREBALL_TRANSPARENCY
		fr.add_child(mi)
	for i in 8:
		await process_frame
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	var muzzle_img: Image = (mats["muzzle"] as StandardMaterial3D).albedo_texture.get_image()
	var splash_img: Image = sprite.texture.get_image()
	if splash_img.has_mipmaps():
		splash_img.clear_mipmaps()

	var out := {}
	var worst := 0
	for fp in FRAME_PATCHES:
		var name: String = fp[0]
		var rect: Array = fp[1]
		var uv: Array = MUZZLE_UV if name == "muzzle_black" else [Vector2.ZERO, Vector2.ONE]
		var bg := Color(0, 0, 0)
		if fp[2] == "grey":
			bg = img.get_pixel(rect[0] - 4, rect[1] + 4)
			if absf(bg.r - GREY) > 3.0 / 255.0:
				_fail("%s: the grey background is %s" % [name, str(bg)])
		elif img.get_pixel(rect[0] - 4, rect[1] + 4) != Color(0, 0, 0):
			_fail("%s: the background is not black" % name)
		var mat: StandardMaterial3D = null
		var tex_img: Image = null
		var albedo := Color(1, 1, 1, 1)
		var modulate := Color(1, 1, 1, 1)
		var additive := false
		var key := "Sprite3D"
		var tex_path := ""
		var transparency := 0.0
		if name == "splash_grey":
			tex_img = splash_img
			modulate = sprite.modulate
			tex_path = sprite.texture.resource_path
		else:
			mat = mats[name.get_slice("_", 0)]
			albedo = mat.albedo_color
			additive = mat.blend_mode == BaseMaterial3D.BLEND_MODE_ADD
			key = _mat_key(mat)
			if mat.albedo_texture != null:
				tex_img = muzzle_img
				tex_path = mat.albedo_texture.resource_path
			if name == "fireball_grey":
				# the instance's transparency: the Compatibility renderer does not draw it (the material's alpha alone)
				transparency = FIREBALL_TRANSPARENCY
		var samples := []
		var y: int = rect[1] + 3
		while y < rect[1] + rect[3] - 3:
			var x: int = rect[0] + 3
			while x < rect[0] + rect[2] - 3:
				var fx: float = (x + 0.5 - float(rect[0])) / float(rect[2])
				var fy: float = (y + 0.5 - float(rect[1])) / float(rect[3])
				var at := Vector2(lerpf(uv[0].x, uv[1].x, fx), lerpf(uv[0].y, uv[1].y, fy))
				var texel := Color(1, 1, 1, 1)
				if tex_img != null:
					texel = tex_img.get_pixel(int(floor(at.x * tex_img.get_width())), int(floor(at.y * tex_img.get_height())))
				var c := img.get_pixel(x, y)
				var px := [roundi(c.r * 255.0), roundi(c.g * 255.0), roundi(c.b * 255.0)]
				var sample := [_r(at.x), _r(at.y), px[0], px[1], px[2]]
				if tex_img != null:
					sample.append_array([roundi(texel.r * 255.0), roundi(texel.g * 255.0), roundi(texel.b * 255.0),
						roundi(texel.a * 255.0)])
				samples.append(sample)
				var want := _fx_model(albedo, texel, modulate, additive, bg)
				for k in 3:
					worst = maxi(worst, absi(px[k] - want[k]))
					if absi(px[k] - want[k]) > 2:
						_fail("%s at %s (uv %s): %s, the maths give %s" % [name, str(Vector2i(x, y)), str(at), str(px), str(want)])
				x += STEP_X
			y += STEP_Y
		out[name] = {"rect": rect, "uv": [_val(uv[0]), _val(uv[1])],
			"background": [roundi(bg.r * 255.0), roundi(bg.g * 255.0), roundi(bg.b * 255.0)], "material": key,
			"blend": "add" if additive else "mix", "texture": tex_path if tex_path != "" else null,
			"modulate": _val(modulate), "transparency": _r(transparency), "samples": samples}
	fr.queue_free()
	_clear_scene()
	E._splash.clear()
	await process_frame
	print("[golden] frame: the samples within %d bytes of the maths" % worst)
	return out


## The bytes the frame should show: albedo x texel x modulate (sRGB), made linear with the renderer's srgb_to_linear,
## written out with its linear_to_srgb, blended by the GPU in the 8-bit screen over the background.
func _fx_model(albedo: Color, texel: Color, modulate: Color, additive: bool, bg: Color) -> Array:
	var a := albedo.a * texel.a * modulate.a
	var out := []
	for k in 3:
		var s := clampf(_linear_to_srgb(_srgb_to_linear(albedo[k] * texel[k] * modulate[k])), 0.0, 1.0)
		var b: float = bg[k]
		var v: float = a * s + b if additive else a * s + (1.0 - a) * b
		out.append(roundi(clampf(v, 0.0, 1.0) * 255.0))
	return out


## The Compatibility renderer's srgb_to_linear (its cubic approximation).
func _srgb_to_linear(c: float) -> float:
	return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878)


## The Compatibility renderer's linear_to_srgb (its approximation; non-negative input).
func _linear_to_srgb(c: float) -> float:
	return maxf(1.055 * pow(maxf(c, 0.0), 0.416666667) - 0.055, 0.0)


func _std(m: StandardMaterial3D) -> Dictionary:
	return {"class": m.get_class(), "shading_mode": m.shading_mode, "albedo": _val(m.albedo_color),
		"transparency": m.transparency, "blend_mode": m.blend_mode, "cull_mode": m.cull_mode,
		"depth_draw_mode": m.depth_draw_mode, "no_depth_test": m.no_depth_test,
		"texture": m.albedo_texture.resource_path if m.albedo_texture != null and m.albedo_texture.resource_path != "" else (
			"(made in code)" if m.albedo_texture != null else null),
		"billboard_mode": m.billboard_mode, "billboard_keep_scale": m.billboard_keep_scale,
		"vertex_color_use_as_albedo": m.vertex_color_use_as_albedo, "vertex_color_is_srgb": m.vertex_color_is_srgb,
		"roughness": _r(m.roughness), "metallic": _r(m.metallic), "specular": _r(m.metallic_specular),
		"texture_filter": m.texture_filter, "render_priority": m.render_priority, "disable_fog": m.disable_fog,
		"disable_receive_shadows": m.disable_receive_shadows, "uv1_scale": _val(m.uv1_scale)}


func _mat_key(m: Material) -> String:
	for k: String in E._mats:
		if E._mats[k] == m:
			return k
	# an effect's own copy of a _mat() material (explosion()'s ball, whose alpha fades): the key of the one it copies,
	# read before its tween changes it
	if m is StandardMaterial3D:
		for k: String in E._mats:
			if _std(E._mats[k]) == _std(m as StandardMaterial3D):
				return k
	return "(not from _mat)"


func _mesh_key(m: Mesh) -> String:
	for k: String in E._meshes:
		if E._meshes[k] == m:
			return k
	return "(not from _meshes)"


func _xform(t: Transform3D) -> Dictionary:
	return {"x": _val(t.basis.x), "y": _val(t.basis.y), "z": _val(t.basis.z), "origin": _val(t.origin)}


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
	if v is Color:
		return [_r(v.r), _r(v.g), _r(v.b), _r(v.a)]
	if v is Vector3:
		return [_r(v.x), _r(v.y), _r(v.z)]
	if v is Vector2:
		return [_r(v.x), _r(v.y)]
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
