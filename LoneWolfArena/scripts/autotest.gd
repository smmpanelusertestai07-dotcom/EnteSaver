extends Node
## Automated runs used for testing (never active in an exported build; they start from the
## default settings and profile and save nothing, see Game):
##   --autotest=screens : walks through every screen, plays a scripted fight and saves PNGs.
##   --autotest=sim     : headless full match (scripted player vs bot) at 3x speed, prints results.
##   --autotest=death   : the player is killed in a match; logs the end sequence.
##   --autotest=pose    : renders the character from the sides and in a few stances (PNGs).
##   --autotest=victory : a scripted fight to the end; captures the banner and the results.
##   --autotest=perf    : draw calls / primitives / objects from a few spots (needs a renderer).
##   --autotest=aim     : aim-assist checks (pull, head stop, tracking, red crosshair).
##   --autotest=script:res://tests/<name>.gd : runs that script's run(autotest) (tours, checks).
## Pass with: godot --path . -- --autotest=screens --shots=/abs/dir
##
## A script's exit code is what its run() gives, the number of its checks that failed (0: all
## passed; script_exit_code). The run fails as well, each time with its own FAIL line, when
## - run() did not reach its end (exit EXIT_STOPPED): a SCRIPT ERROR in run() itself stopped it
##   there (ScriptErrors.watch), and its await then gave the default of its return type, the 0 of
##   `-> int` that reads as "every check passed" (this harness once exited 0 for such a run); or
##   run() gave no number at all;
## - a SCRIPT ERROR (a GDScript runtime error: the function it is in stops half way) is logged while
##   the script runs, in the test's own code or in the game's: a helper of run() or a game function
##   stopped, run() went on and its count cannot be trusted (ScriptErrors; exit at least 1).
## Engine errors and push_error() are not SCRIPT ERRORs and do not fail a run.

const BOOT_SCENE := "res://scenes/loading.tscn"
## The exit code of a script whose run() did not reach its end (above any count of failed checks).
const EXIT_STOPPED := 101
## A count of failed checks exits as at most this (the shell keeps 8 bits: 256 would read as 0).
const EXIT_MAX_FAILS := 100

var shots_dir := ""
var log_lines: PackedStringArray = []
var _script_errors: ScriptErrors


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	if Game.autotest.begins_with("script:"):
		_script_errors = ScriptErrors.new()      # (from the boot on: a script test counts every SCRIPT ERROR)
		OS.add_logger(_script_errors)
	shots_dir = Game.shots_dir if Game.shots_dir != "" else OS.get_user_data_dir().path_join("shots")
	DirAccess.make_dir_recursive_absolute(shots_dir)
	_log("autotest mode=%s shots=%s" % [Game.autotest, shots_dir])
	# The boot screen hands over to the lobby by itself. Start once it has, so that a test's own
	# scene change is not undone by that handover.
	while get_tree().current_scene == null or get_tree().current_scene.scene_file_path == BOOT_SCENE:
		await get_tree().process_frame
	match Game.autotest:
		"screens":
			_run_screens.call_deferred()
		"sim":
			_run_sim.call_deferred()
		"death":
			_run_death.call_deferred()
		"pose":
			_run_pose.call_deferred()
		"victory":
			_run_victory.call_deferred()
		"perf":
			_run_perf.call_deferred()
		"aim":
			_run_aim.call_deferred()
		_:
			# --autotest=script:res://tests/shots_xxx.gd runs that script's run(autotest)
			# coroutine (screenshot tours owned by the HUD, map and menu work).
			if Game.autotest.begins_with("script:"):
				_run_script.call_deferred(Game.autotest.substr(7))


func _run_script(path: String) -> void:
	# Only the project's own test scripts (never a file from elsewhere on the device).
	if not path.begins_with("res://tests/") or ".." in path:
		_log("refusing script outside res://tests/: " + path)
		get_tree().quit(2)
		return
	var scr: Script = load(path)
	if scr == null:
		_log("cannot load " + path)
		get_tree().quit(2)
		return
	var runner: Node = scr.new()
	add_child(runner)
	if _script_errors:
		_script_errors.watch(scr.resource_path if scr.resource_path != "" else path, "run")
	var result: Variant = await runner.call("run", self)
	var errors := _script_errors.lines() if _script_errors else PackedStringArray()
	var count := _script_errors.count() if _script_errors else 0
	var unkept := _script_errors.unkept() if _script_errors else 0
	var stopped_at := _script_errors.stopped_at() if _script_errors else 0
	if _script_errors:
		OS.remove_logger(_script_errors)
	for line in script_fail_lines(path, result, errors, unkept, stopped_at):
		print(line)
	var code := script_exit_code(result, count, stopped_at)
	_log(script_summary(path, code, result, count, stopped_at))
	get_tree().quit(code)


## The harness's last line for a script test (logged "[autotest] <it>"): the exit code, what run()
## gave and how many SCRIPT ERRORs came, in lower case: tools/qa/run_checks.sh fails a run for any
## step log holding the words in capitals, and this line is in every script step's log.
static func script_summary(path: String, code: int, result: Variant, script_errors: int, stopped_at := 0) -> String:
	return "%s: exit %d (run() gave %s%s, %s)" % [path, code, str(result),
		" when a script error stopped it at line %d" % stopped_at if stopped_at > 0 else "",
		"no script error" if script_errors == 0 else "%d script error%s" % [script_errors, "" if script_errors == 1 else "s"]]


## A script test's exit code from what its run() gave, how many SCRIPT ERRORs were logged while it
## ran and the line of run() one of them stopped it at (0: none; ScriptErrors.stopped_at): its count
## of failed checks (at most EXIT_MAX_FAILS; a negative one counts as 1), at least 1 with a SCRIPT
## ERROR, EXIT_STOPPED when run() did not reach its end (stopped, or it gave no number).
static func script_exit_code(result: Variant, script_errors: int, stopped_at := 0) -> int:
	if stopped_at > 0 or typeof(result) != TYPE_INT:
		return EXIT_STOPPED
	var n := int(result)
	var code := 0 if n == 0 else clampi(n, 1, EXIT_MAX_FAILS)
	return maxi(code, 1) if script_errors > 0 else code


## The harness's own FAIL lines for a script test (as the tests' "FAIL  <what>"): one when run() did
## not reach its end (a SCRIPT ERROR stopped it at line `stopped_at`, or it gave no number), one for
## each SCRIPT ERROR kept (`errors`: ScriptErrors.lines) and one for those past them (`unkept`).
static func script_fail_lines(path: String, result: Variant, errors: PackedStringArray, unkept := 0,
		stopped_at := 0) -> PackedStringArray:
	var out := PackedStringArray()
	if stopped_at > 0:
		out.append("FAIL  %s ran to its end (a SCRIPT ERROR stopped its run() at line %d)" % [path, stopped_at])
	elif typeof(result) != TYPE_INT:
		out.append("FAIL  %s ran to its end (its run() gave %s, no count of failed checks)" % [path, str(result)])
	for e in errors:
		out.append("FAIL  SCRIPT ERROR " + e)
	if unkept > 0:
		out.append("FAIL  %d more SCRIPT ERROR%s" % [unkept, "" if unkept == 1 else "S"])
	return out


## The GDScript runtime errors (SCRIPT ERROR: the function they happen in stops there) logged while
## it is added (OS.add_logger), from any thread. Each different one is kept once with how often it
## came, up to KEEP of them; the rest are only counted (unkept): never more than KEEP in memory.
## One function can be watched (a test's run(): watch), for the line a SCRIPT ERROR stopped it at.
class ScriptErrors extends Logger:
	const KEEP := 20
	var _seen := {}                          # "at <file>:<line> in <function>: <message>" -> times
	var _order: PackedStringArray = []
	var _all := 0
	var _unkept := 0
	var _watch_file := ""
	var _watch_function := ""
	var _stopped_at := 0                     # the watched function's first SCRIPT ERROR's line (0: none)
	var _lock := Mutex.new()

	func _log_error(function: String, file: String, line: int, code: String, rationale: String, _editor_notify: bool,
			error_type: int, _script_backtraces: Array[ScriptBacktrace]) -> void:
		if error_type != Logger.ERROR_TYPE_SCRIPT:
			return
		var what := "at %s:%d in %s: %s" % [file, line, function, rationale if rationale != "" else code]
		_lock.lock()
		_all += 1
		if _seen.has(what):
			_seen[what] = int(_seen[what]) + 1
		elif _order.size() < KEEP:
			_seen[what] = 1
			_order.append(what)
		else:
			_unkept += 1
		if _stopped_at == 0 and function == _watch_function and file == _watch_file and _watch_file != "":
			_stopped_at = maxi(line, 1)
		_lock.unlock()

	## Watches `function` of the script at `file` (a test's run(), by its res:// path): GDScript stops a
	## function at its first SCRIPT ERROR, so one logged there from now on means it did not reach its
	## end (stopped_at), whatever its await then gives.
	func watch(file: String, function: String) -> void:
		_lock.lock()
		_watch_file = file
		_watch_function = function
		_stopped_at = 0
		_lock.unlock()

	## The line a SCRIPT ERROR stopped the watched function at (its first one there), 0 when none came.
	func stopped_at() -> int:
		_lock.lock()
		var n := _stopped_at
		_lock.unlock()
		return n

	## How many were logged (all of them, also the unkept).
	func count() -> int:
		_lock.lock()
		var n := _all
		_lock.unlock()
		return n

	## How many came after KEEP different ones were kept, each a new one (only counted).
	func unkept() -> int:
		_lock.lock()
		var n := _unkept
		_lock.unlock()
		return n

	## The kept ones in the order they first came, each with " (xN)" when it came N > 1 times.
	func lines() -> PackedStringArray:
		_lock.lock()
		var out := PackedStringArray()
		for what in _order:
			var n := int(_seen[what])
			out.append(what if n == 1 else "%s (x%d)" % [what, n])
		_lock.unlock()
		return out


## Helpers for tour scripts: shot(name), wait(sec), touch(index, pos, pressed), drag(index, pos, rel).
func shot(shot_name: String) -> void:
	await _shot(shot_name)


func wait(sec: float) -> void:
	await _wait(sec)


## touch()/drag() take window pixels (what Input.parse_input_event expects); see _win().
func touch(index: int, pos: Vector2, pressed: bool) -> void:
	_touch(index, pos, pressed)


func drag(index: int, pos: Vector2, rel: Vector2) -> void:
	_drag(index, pos, rel)


## Canvas (viewport) coordinates -> window pixels: differ on stretched windows (e.g. 2400x1080).
func _win(canvas_pos: Vector2) -> Vector2:
	return get_tree().root.get_final_transform() * canvas_pos


func log_line(t: String) -> void:
	_log(t)


func wait_for_phase(arena: Node, want: int, timeout := 60.0) -> void:
	var t := 0.0
	while arena.get("phase") != want and t < timeout:
		await _wait(0.1)
		t += 0.1


func _log(t: String) -> void:
	print("[autotest] ", t)
	log_lines.append(t)


func _wait(sec: float) -> void:
	await get_tree().create_timer(sec, true, false, true).timeout


func _shot(shot_name: String) -> void:
	if DisplayServer.get_name() == "headless":
		return          # no renderer (tools/qa/run_checks.sh runs tours this way): the checks run, no picture
	await RenderingServer.frame_post_draw
	var img := get_viewport().get_texture().get_image()
	var path := shots_dir.path_join(shot_name + ".png")
	img.save_png(path)
	_log("saved " + path)


func _scene() -> Node:
	return get_tree().current_scene


func _touch(index: int, pos: Vector2, pressed: bool) -> void:
	var ev := InputEventScreenTouch.new()
	ev.index = index
	ev.position = pos
	ev.pressed = pressed
	Input.parse_input_event(ev)


func _drag(index: int, pos: Vector2, rel: Vector2) -> void:
	var ev := InputEventScreenDrag.new()
	ev.index = index
	ev.position = pos
	ev.relative = rel
	Input.parse_input_event(ev)


## Whether a shot aimed at point (camera settled) reaches b first, as Player._try_fire traces it.
func _crosshair_hits(p: Player, b: Fighter, point: Vector3) -> bool:
	for k in 2:
		_aim_at(p, point)
		await get_tree().process_frame
		await get_tree().physics_frame
	var xf := p.camera.global_transform
	var fwd := -xf.basis.z
	var hit := p.trace(xf.origin + fwd * maxf((p.eye_position() - xf.origin).dot(fwd), 0.0), fwd, 60.0)
	return hit.get("collider") is Area3D and (hit.collider as Area3D).get_meta("fighter", null) == b


func _aim_at(p: Player, target: Vector3) -> void:
	# Aim like a skilled player: compensate the camera recoil offset.
	var dir := (target - p.camera.global_position).normalized()
	p.aim_yaw = atan2(-dir.x, -dir.z) - deg_to_rad(p.recoil_yaw)
	p.aim_pitch = asin(clampf(dir.y, -1.0, 1.0)) - deg_to_rad(p.recoil_pitch)
	p.forget_aim_hold()


## The aim's height on b: 0 the chest, 1 the head's centre (below the chest: negative); held: less
## the gun's climb (Player.recoil_pitch), where the assist holds it.
func _aim_height(p: Player, b: Fighter, held := false) -> float:
	var chest: Vector2 = p.call("_aim_angles_for", b.chest_position())
	var head: Vector2 = p.call("_aim_angles_for", b.head_position())
	return (p.aim_pitch - chest.y - (deg_to_rad(p.recoil_pitch) if held else 0.0)) / maxf(head.y - chest.y, 1e-5)


# ---------------------------------------------------------------- screenshots walkthrough

func _run_screens() -> void:
	Game.settings.difficulty = 0
	await _wait(3.0)
	await _shot("01_lobby")
	var lobby := _scene()
	lobby.call("_open_wardrobe")
	await _wait(0.6)
	var card := lobby.find_child("Bundle_neon", true, false)
	if card:
		card.button_pressed = true
		card.emit_signal("pressed")
	await _wait(1.2)
	await _shot("02_bundles")
	lobby.call("_close_wardrobe")
	lobby.call("wear", String(Game.profile.bundle))
	lobby.call("_open_settings")
	await _wait(0.8)
	await _shot("03_settings")
	for n in lobby.get("ui").get_children():
		if n is SettingsPanel:
			(n as SettingsPanel).call("_show_tab", 2)
			await _wait(0.5)
			await _shot("04_settings_controls")
			(n as SettingsPanel).call("_close")
	Game.goto_hud_editor()
	await _wait(1.5)
	await _shot("05_hud_editor")
	Game.goto_arena()
	await _wait(1.2)
	await _shot("06_countdown")
	var arena := _scene()
	var guard := 0.0
	while arena.get("phase") != 1 and guard < 60.0:
		await _wait(0.25)
		guard += 0.25
	await _wait(1.5)
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	p.move_dir = Vector2(0, 1)
	await _wait(1.0)
	await _shot("07_running")
	# Bring the bot into view for a deterministic fight screenshot.
	var fwd := -p.global_basis.z
	b.global_position = arena.call("closest_nav_point", p.global_position + fwd * 13.0)
	await _wait(0.4)
	var vs := get_viewport().get_visible_rect().size
	var fire_c := HudLayout.center(HudLayout.current().fire_r, vs)
	_aim_at(p, b.chest_position())
	_touch(5, _win(fire_c), true)
	for i in 30:
		await _wait(0.05)
		if not b.alive:
			break
		_aim_at(p, b.chest_position() + Vector3(0, randf_range(-0.05, 0.12), 0))
		_drag(5, _win(fire_c + Vector2(randf_range(-2, 2), randf_range(-2, 2))), get_tree().root.get_final_transform().basis_xform(Vector2(randf_range(-1, 1), randf_range(-1, 1))))
		if i == 12:
			await _shot("08_firing")
	var t := 0.0
	while b.alive and p.alive and t < 12.0:
		_aim_at(p, b.head_position() if randf() < 0.3 else b.chest_position())
		await _wait(0.05)
		t += 0.05
	_touch(5, _win(fire_c), false)
	if b.alive and p.alive:
		# At the capture box's frame rate the scripted fight can run out of time: end it, so the
		# walkthrough always reaches the results screen.
		b.take_damage(9999.0, "head", p, p.global_position)
	await _wait(1.2)
	await _shot("09_end")
	# The end delay runs on game time, which lags far behind real time at a few FPS.
	var start := Time.get_ticks_msec()
	while not arena.get("_result_shown") and Time.get_ticks_msec() - start < 90000:
		await _wait(0.5)
	await _wait(1.0)
	await _shot("10_results")
	_log("screens done: player_hp=%d bot_hp=%d" % [roundi(p.hp), roundi(b.hp)])
	get_tree().quit(0)


# ---------------------------------------------------------------- headless match simulation

func _run_sim() -> void:
	Game.settings.difficulty = 1
	Game.goto_arena()
	await _wait(0.5)
	Engine.time_scale = 3.0     # after the scene change, which resets it
	var arena := _scene()
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	var start := Time.get_ticks_msec()
	var path_timer := 0.0
	var path: PackedVector3Array = []
	var idx := 0
	while arena.get("phase") != 2 and Time.get_ticks_msec() - start < 240000:
		await get_tree().physics_frame
		if arena.get("phase") != 1:
			continue
		var sees := p.can_see(b.chest_position())
		if sees and p.global_position.distance_to(b.global_position) < 40.0:
			_aim_at(p, b.chest_position() + Vector3(randf_range(-0.25, 0.25), randf_range(-0.2, 0.25), 0))
			p.set_firing(true)
			p.move_dir = Vector2(sin(Time.get_ticks_msec() / 400.0), 0.0)
			if p.hp < 90 and p.medkits > 0 and not p.healing and randf() < 0.01:
				p.set_firing(false)
				p.use_medkit()
		else:
			p.set_firing(false)
			path_timer -= get_physics_process_delta_time()
			var nav_map: RID = arena.get("nav_map")
			if path_timer <= 0.0 and nav_map.is_valid():
				path_timer = 0.5
				path = NavigationServer3D.map_get_path(nav_map, p.global_position, b.global_position, true)
				idx = 0
			if idx < path.size():
				var to := path[idx] - p.global_position
				to.y = 0.0
				if to.length() < 0.8:
					idx += 1
				else:
					var dir := to.normalized()
					p.aim_yaw = atan2(-dir.x, -dir.z)
					p.aim_pitch = 0.0
					p.move_dir = Vector2(0, 1)
	var st := p.stats
	var bs := b.stats
	_log("SIM RESULT phase=%d elapsed=%.1fs player_hp=%d bot_hp=%d" % [arena.get("phase"), arena.get("elapsed"), roundi(p.hp), roundi(b.hp)])
	_log("player shots=%d hits=%d heads=%d dmg=%d | bot shots=%d hits=%d heads=%d dmg=%d" % [st.shots, st.hits, st.headshots, st.damage, bs.shots, bs.hits, bs.headshots, bs.damage])
	_log("winner=%s" % ("player" if p.alive and not b.alive else ("bot" if b.alive and not p.alive else "timeout")))
	await _wait(3.5)
	_log("results_shown=%s matches=%d" % [arena.get("_result_shown"), Game.profile.matches])
	get_tree().quit(0 if arena.get("phase") == 2 else 1)


func _run_death() -> void:
	Game.goto_arena()
	await _wait(4.5)
	var arena := _scene()
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	p.take_damage(9999.0, "body", b, b.global_position)
	for i in 10:
		await _wait(0.5)
		_log("t=%.1f phase=%d end_t=%.2f shown=%s ts=%.2f" % [0.5 * (i + 1), arena.get("phase"), arena.get("_end_t"), arena.get("_result_shown"), Engine.time_scale])
	get_tree().quit(0)


func _run_pose() -> void:
	Game.goto_arena()
	var arena: Node = null
	for i in 400:
		await _wait(0.1)
		arena = _scene()
		if arena and arena.get("phase") == 1:
			break
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	b.frozen = true
	b.global_position = arena.call("closest_nav_point", p.global_position + Vector3(0, 0, 8))
	b.aim_yaw = PI * 0.0
	await _wait(1.0)
	var hud: Node = arena.get("hud")
	hud.visible = false
	var cam := Camera3D.new()
	arena.add_child(cam)
	cam.fov = 40.0
	var views := [["pose_side", Vector3(2.4, 1.5, 0.0)], ["pose_front", Vector3(0.6, 1.5, 2.6)], ["pose_back", Vector3(0.5, 1.6, -2.4)]]
	for v in views:
		var off: Vector3 = v[1]
		var base := p.global_basis
		cam.global_position = p.global_position + base.x * off.x + Vector3.UP * off.y - base.z * off.z
		cam.look_at(p.global_position + Vector3.UP * 1.25)
		cam.current = true
		await _wait(0.6)
		await _shot(String(v[0]))
	p.set_stance(Fighter.Stance.STAND, true)
	p.set_crouch(true)
	await _wait(0.8)
	cam.global_position = p.global_position + p.global_basis.x * 2.4 + Vector3.UP * 1.2
	cam.look_at(p.global_position + Vector3.UP * 0.9)
	await _wait(0.4)
	await _shot("pose_crouch")
	p.set_crouch(false)
	p.aim_pitch = deg_to_rad(35)
	await _wait(0.6)
	cam.global_position = p.global_position + p.global_basis.x * 2.4 + Vector3.UP * 1.4
	cam.look_at(p.global_position + Vector3.UP * 1.3)
	await _wait(0.4)
	await _shot("pose_aim_up")
	p.aim_pitch = 0.0
	cam.global_position = b.global_position + b.global_basis.x * 1.6 - b.global_basis.z * 2.6 + Vector3.UP * 1.5
	cam.look_at(b.global_position + Vector3.UP * 1.3)
	await _wait(0.6)
	await _shot("pose_bot")
	get_tree().quit(0)


## Plays a real scripted fight until somebody wins (the scripted player aims and chases),
## then captures the end banner and the results screen.
func _run_victory() -> void:
	Game.settings.difficulty = 0
	Game.goto_arena()
	var arena: Node = null
	for i in 600:
		await _wait(0.1)
		arena = _scene()
		if arena and arena.get("phase") == 1:
			break
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	var vs := get_viewport().get_visible_rect().size
	var fire_c := HudLayout.center(HudLayout.current().fire_r, vs)
	var firing := false
	var path: PackedVector3Array = []
	var idx := 0
	var path_t := 0.0
	var t := 0.0
	var shot_taken := false
	while b.alive and p.alive and t < 90.0:
		await _wait(0.05)
		t += 0.05
		if p.can_see(b.chest_position()) and p.global_position.distance_to(b.global_position) < 45.0:
			_aim_at(p, b.head_position() if randf() < 0.25 else b.chest_position())
			p.move_dir = Vector2(sin(t * 2.0) * 0.6, 0.0)
			if not firing:
				_touch(6, _win(fire_c), true)
				firing = true
			if not shot_taken and t > 1.0:
				shot_taken = true
				await _shot("v1_fight")
		else:
			if firing:
				_touch(6, _win(fire_c), false)
				firing = false
			path_t -= 0.05
			var nav_map: RID = arena.get("nav_map")
			if path_t <= 0.0 and nav_map.is_valid():
				path_t = 0.6
				path = NavigationServer3D.map_get_path(nav_map, p.global_position, b.global_position, true)
				idx = 0
			if idx < path.size():
				var to := path[idx] - p.global_position
				to.y = 0.0
				if to.length() < 0.8:
					idx += 1
				else:
					var dir := to.normalized()
					p.aim_yaw = atan2(-dir.x, -dir.z)
					p.aim_pitch = 0.0
					p.move_dir = Vector2(0, 1)
	if firing:
		_touch(6, _win(fire_c), false)
	_log("victory run: player_hp=%d bot_hp=%d t=%.1f" % [roundi(p.hp), roundi(b.hp), t])
	await _wait(1.5)
	await _shot("v2_end")
	var waited := 0.0
	while not arena.get("_result_shown") and waited < 30.0:
		await _wait(0.5)
		waited += 0.5
	await _wait(1.0)
	await _shot("v3_results")
	get_tree().quit(0)


## Renders the arena from a few spots and prints draw calls / primitives / objects per frame
## and node counts after two back-to-back matches (leak check). Needs a real renderer (Xvfb).
func _run_perf() -> void:
	var report := {}
	for round_i in 2:
		Game.goto_arena()
		var arena: Node = null
		for i in 300:
			await _wait(0.1)
			arena = _scene()
			if arena and arena.get("phase") == 1:
				break
		var p: Player = arena.get("player")
		var worst := {"draw_calls": 0, "primitives": 0, "objects": 0}
		for k in 8:
			p.aim_yaw = k * TAU / 8.0
			await _wait(0.4)
			var vp := get_viewport().get_viewport_rid()
			var dc := RenderingServer.viewport_get_render_info(vp, RenderingServer.VIEWPORT_RENDER_INFO_TYPE_VISIBLE, RenderingServer.VIEWPORT_RENDER_INFO_DRAW_CALLS_IN_FRAME)
			var pr := RenderingServer.viewport_get_render_info(vp, RenderingServer.VIEWPORT_RENDER_INFO_TYPE_VISIBLE, RenderingServer.VIEWPORT_RENDER_INFO_PRIMITIVES_IN_FRAME)
			var ob := RenderingServer.viewport_get_render_info(vp, RenderingServer.VIEWPORT_RENDER_INFO_TYPE_VISIBLE, RenderingServer.VIEWPORT_RENDER_INFO_OBJECTS_IN_FRAME)
			worst.draw_calls = maxi(worst.draw_calls, dc)
			worst.primitives = maxi(worst.primitives, pr)
			worst.objects = maxi(worst.objects, ob)
		report["round_%d" % round_i] = {"worst": worst, "nodes": Performance.get_monitor(Performance.OBJECT_NODE_COUNT),
				"objects": Performance.get_monitor(Performance.OBJECT_COUNT), "orphans": Performance.get_monitor(Performance.OBJECT_ORPHAN_NODE_COUNT),
				"static_mem_mb": snappedf(Performance.get_monitor(Performance.MEMORY_STATIC) / 1048576.0, 0.1)}
		_log("PERF round %d %s" % [round_i, JSON.stringify(report["round_%d" % round_i])])
	Game.goto_lobby()
	await _wait(1.0)
	_log("PERF lobby nodes=%d orphans=%d" % [Performance.get_monitor(Performance.OBJECT_NODE_COUNT), Performance.get_monitor(Performance.OBJECT_ORPHAN_NODE_COUNT)])
	get_tree().quit(0)


## Aim-assist checks (headless): a frozen bot stands 14 m in front of the player.
##  1. start 3 deg off the chest, hold FIRE: the pull must bring the crosshair onto the body;
##  2. a drag from the chest: tiny stays on the body, one of about the head's length (also
##     slanted) stops on the head, a long or huge one goes over it (the head stop is small: a
##     headshot needs the crosshair on the head); a resting thumb's jitter keeps the body; the
##     first bullet follows the drag (through the head's middle);
##  3. the bot strafes: with assist the crosshair stays on target more often than without;
##  4. crosshair_on_target (red crosshair) is true on the body, false 8 deg away;
##  5. red just beside the body (the ray itself misses): a shot fired there hits the body.
## Prints AIM lines and exits 1 if a check fails.
func _run_aim() -> void:
	Game.goto_arena()
	var arena: Node = null
	for i in 300:
		await _wait(0.1)
		arena = _scene()
		if arena and arena.get("phase") == 1:
			break
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	b.frozen = true
	b.invulnerable = true
	p.invulnerable = true
	# Same gun every run (the map keeps changing).
	p.set_loadout("ar")
	b.set_loadout("ar")
	# Stand the bot 10-16 m from the player where the player's eye and gun see its head and chest
	# and the crosshair ray (from the shoulder camera) reaches both (cover moves with map work).
	var placed := false
	for dist in [14.0, 12.0, 16.0, 10.0]:
		for ang in [0.0, 12.0, -12.0, 25.0, -25.0, 40.0, -40.0, 60.0, -60.0, 90.0, -90.0, 180.0]:
			var dir := Vector3(0, 0, -1).rotated(Vector3.UP, p.aim_yaw + deg_to_rad(ang))
			b.global_position = arena.call("closest_nav_point", p.global_position + dir * dist)
			b.velocity = Vector3.ZERO
			await _wait(0.25)          # let it settle on the floor before judging the view
			if absf(p.global_position.distance_to(b.global_position) - dist) < 3.0 \
					and p.can_see(b.chest_position()) and p.can_see(b.head_position()) \
					and p.can_see(b.chest_position(), p.model.muzzle_position()) and p.can_see(b.head_position(), p.model.muzzle_position()) \
					and await _crosshair_hits(p, b, b.chest_position()) and await _crosshair_hits(p, b, b.head_position()):
				placed = true
				break
		if placed:
			break
	_log("AIM setup: bot at %.1f m in clear view=%s" % [p.global_position.distance_to(b.global_position), placed])
	await _wait(0.5)
	var fails := 0 if placed else 1
	# 1. pull onto the body while firing
	_aim_at(p, b.chest_position())
	p.aim_yaw += deg_to_rad(3.0)
	p.set_firing(true)
	var acquired := -1.0
	for i in 60:
		await get_tree().physics_frame
		# (a tick's state shows from the next tick on: tick 0 still shows the aim before the offset)
		if i > 0 and p.crosshair_on_target and acquired < 0.0:
			acquired = i / 60.0
	p.set_firing(false)
	_log("AIM pull: on target after %.2fs (want < 0.6s)" % acquired)
	if acquired < 0.0 or acquired > 0.6:
		fails += 1
	# 2. drag sweep from the chest in small steps: the body for a while (a small drag does not take
	#    the head), then the head band (a stop you can find, not a lock: 15-20 % of the screen),
	#    then over the head
	var vh := get_viewport().get_visible_rect().size.y
	var step_px := maxf(2.0, vh / 320.0)
	await _wait(0.3)
	for k in 3:
		_aim_at(p, b.chest_position())
		await get_tree().process_frame
		await get_tree().physics_frame
	var zones := PackedStringArray()
	for i in 400:
		p.add_look(Vector2(0, -step_px), true)
		await get_tree().physics_frame
		zones.append(p.aim_zone if p.aim_zone != "" else "-")
		if zones.size() > 8 and "head" in zones and zones.slice(zones.size() - 8).count("-") == 8:
			break
	var first_head := zones.find("head")
	var last_head := zones.rfind("head")
	var head_run := last_head - first_head + 1 if first_head >= 0 else 0
	var over := first_head >= 0 and zones[zones.size() - 1] == "-"
	var clean := first_head > 0 and zones.slice(0, first_head).count("body") == first_head \
		and zones.slice(first_head, last_head + 1).count("head") == head_run
	var head_share := head_run * step_px / vh
	var body_share := maxi(first_head, 0) * step_px / vh
	_log("AIM drag sweep: body for %.1f%% of the screen, head for %.1f%%, then over the head=%s (want >=5, 15-20, true)" % [
		body_share * 100.0, head_share * 100.0, over])
	if not clean or body_share < 0.05 or head_share < 0.15 or head_share > 0.2 or not over:
		fails += 1
	b.invulnerable = false
	b.endless_hp = true             # hits count, HP stays
	# 2b. real thumbs while firing: a resting thumb's jitter, a tiny and a short flick keep the body
	#     (no drag headshot: the head takes the right amount of drag); flicks of the right length
	#     (also slanted) take a drag headshot and then firing holds the body again (no lasting head
	#     lock); a long one (too much) and a huge one go over the lip, miss the head and stay there
	#     (nothing pulls them back down). [name, up, sideways, zone after, drag headshot]
	var cases := [["jitter", 0.0, 0.0, "body", false], ["tiny", 0.015, 0.0, "body", false], ["short", 0.045, 0.0, "body", false],
		["normal", 0.15, 0.0, "body", true], ["slanted", 0.2, 0.1, "body", true], ["long", 0.34, 0.0, "", false], ["huge", 0.6, 0.0, "", false]]
	var got := PackedStringArray()
	for c: Array in cases:
		await _wait(0.5)
		for k in 3:
			_aim_at(p, b.chest_position())
			await get_tree().process_frame
			await get_tree().physics_frame
		p.weapon().cancel_reload()
		p.weapon().ammo = 30
		p.weapon().cooldown = 0.0
		var dragged0 := p.drag_shots
		p.set_firing(true)
		if String(c[0]) == "jitter":
			for i in 60:
				p.add_look(Vector2(1.5 if i % 2 == 0 else -1.5, -2.0 if i % 2 == 0 else 2.0), true)
				await get_tree().physics_frame
		else:
			for i in 6:
				p.add_look(Vector2(float(c[2]) * vh / 6.0, -float(c[1]) * vh / 6.0), true)
				await get_tree().physics_frame
			await _wait(0.5)
		var zone := p.aim_zone
		p.set_firing(false)
		var drag_hit := p.drag_shots > dragged0
		got.append("%s=%s%s" % [c[0], zone if zone != "" else "over", " after drag headshots" if drag_hit else ""])
		if zone != String(c[3]) or (c[4] != null and drag_hit != bool(c[4])):
			fails += 1
	_log("AIM thumbs: %s (want jitter, tiny, short = body; normal, slanted = body after drag headshots; long, huge = over)" % ", ".join(got))
	# 2b2. slow and uneven thumbs while firing (a careful drag; a touch screen that reports a slow
	#      finger in whole pixels or in steps): every bit of height adds up, so the top of the body
	#      is held all the same (too slow for a drag headshot: no lasting head lock); and a slow drag
	#      DOWN from the chest stays down (firing holds the height the drag left, not the chest).
	#      The height is the hold's: the crosshair less the gun's climb it lets show (Player recoil).
	var slow := PackedStringArray()
	for sc: Array in [["slow 2 s", 0.06, 120, "body"], ["stepped", 0.06, 0, "body"], ["down", -0.03, 60, "body"]]:
		await _wait(0.5)
		for k in 3:
			_aim_at(p, b.chest_position())
			await get_tree().process_frame
			await get_tree().physics_frame
		p.weapon().cancel_reload()
		p.weapon().ammo = 30
		p.weapon().cooldown = 0.0
		p.set_firing(true)
		var total := absf(float(sc[1])) * vh
		var dir := -signf(float(sc[1]))               # up is a negative drag
		if int(sc[2]) == 0:
			var done := 0.0                           # 5 px every 5 ticks
			while done < total:
				p.add_look(Vector2(0, dir * 5.0), true)
				done += 5.0
				for k in 5:
					await get_tree().physics_frame
		else:
			var acc := 0.0                            # whole pixels as they add up
			for i in int(sc[2]):
				acc += total / float(sc[2])
				var whole := floorf(acc)
				if whole >= 1.0:
					p.add_look(Vector2(0, dir * whole), true)
					acc -= whole
				await get_tree().physics_frame
		await _wait(0.5)
		var zone := p.aim_zone
		var height := _aim_height(p, b, true)
		p.set_firing(false)
		slow.append("%s=%s at %.1f (the crosshair %.1f)" % [sc[0], zone if zone != "" else "over", height, _aim_height(p, b)])
		if zone != String(sc[3]) or (String(sc[0]) == "down" and height > 0.0) or (String(sc[0]) != "down" and height < 0.2):
			fails += 1
	_log("AIM slow thumbs: %s (want slow 2 s, stepped = body at 0.2 or over; down = body, below 0: 0 the chest, 1 the head)" % ", ".join(slow))
	# 2c. the first bullet goes where the drag that began with the press stopped, through the
	#     head's middle (an aiming stance holds the head off to one side of the chest)
	var first := {}
	var side_off := [1.0]          # (an array: the hook below writes to it)
	for trial in ["drag", "still"]:
		await _wait(0.5)
		for k in 3:   # the camera sits on the shoulder: re-aim once it has moved
			_aim_at(p, b.chest_position())
			await get_tree().process_frame
			await get_tree().physics_frame
		p.weapon().cancel_reload()
		p.weapon().ammo = 20
		p.weapon().cooldown = 0.0
		var shots0 := int(p.stats.shots)
		var heads0 := int(p.stats.headshots)
		var hits0 := int(p.stats.hits)
		var landed := []
		var on_hit := func(_t: Fighter, _amount: float, head_hit: bool, pos: Vector3, _killed: bool) -> void:
			if landed.is_empty():
				landed.append("%s %+.2f m from the head centre" % ["head" if head_hit else "body", pos.y - b.head_position().y])
		var on_fired := func(_w: WeaponState) -> void:
			if trial == "drag" and side_off[0] >= 1.0:
				var ray: Array = p.call("_shot_ray")
				var o: Vector3 = ray[0]
				var dv: Vector3 = ray[1]
				var hc := b.head_position()
				side_off[0] = absf((o + dv * (hc - o).dot(dv) - hc).dot(dv.cross(Vector3.UP).normalized()))
		p.hit_landed.connect(on_hit)
		p.fired.connect(on_fired)
		p.set_firing(true)
		if trial == "drag":
			for i in 4:                 # a quick flick of 14.4 % with the press (the AR: the head's middle)
				p.add_look(Vector2(0, -0.036 * vh), true)
				await get_tree().physics_frame
		for i in 30:
			await get_tree().physics_frame
			if int(p.stats.shots) > shots0:
				break
		first[trial] = "head" if int(p.stats.headshots) > heads0 else ("body" if int(p.stats.hits) > hits0 else \
			("miss" if int(p.stats.shots) > shots0 else "no shot"))
		p.set_firing(false)
		p.hit_landed.disconnect(on_hit)
		p.fired.disconnect(on_fired)
		if not landed.is_empty():
			_log("AIM first bullet (%s) landed: %s" % [trial, landed[0]])
	_log("AIM first bullet: with a drag=%s, no drag=%s (want head, body); the drag's shot passes %.3f m beside the head centre (want < 0.07)" % [
		first.drag, first.still, side_off[0]])
	if first.drag != "head" or first.still != "body" or side_off[0] >= 0.07:
		fails += 1
	b.endless_hp = false
	b.invulnerable = true
	# 3. strafing target, with and without assist
	var on := {}
	for assist in [false, true]:
		p.assist_on = assist
		await _wait(0.3)
		_aim_at(p, b.chest_position())
		var base: Vector3 = b.global_position
		var hits := 0
		for i in 90:
			b.global_position = base + p.camera.global_basis.x * sin(i / 60.0 * 5.0) * 1.2
			await get_tree().physics_frame
			if p.crosshair_on_target:
				hits += 1
		b.global_position = base
		on[assist] = hits / 90.0
	_log("AIM tracking: on-target %.0f%% with assist vs %.0f%% without (want more with)" % [on[true] * 100.0, on[false] * 100.0])
	if on[true] <= on[false]:
		fails += 1
	# 4. red crosshair flag
	p.assist_on = true
	for k in 3:   # the camera sits on the shoulder, so re-aim once it has moved
		_aim_at(p, b.chest_position())
		await get_tree().process_frame
		await get_tree().physics_frame
	var red_on := p.crosshair_on_target
	p.aim_yaw += deg_to_rad(8.0)
	await get_tree().physics_frame
	await get_tree().physics_frame
	var red_off := p.crosshair_on_target
	_log("AIM red crosshair: on body=%s, 8 deg away=%s" % [red_on, red_off])
	if not red_on or red_off:
		fails += 1
	# 5. red just beside the body (the crosshair's ray misses it): a shot there still hits the body
	b.invulnerable = false          # (hits on an invulnerable target do not count)
	b.endless_hp = true
	var beside := "not found"
	for off in [1.5, 2.0, 2.5, 3.0, 3.5]:
		for k in 3:
			_aim_at(p, b.chest_position())
			await get_tree().process_frame
			await get_tree().physics_frame
		p.aim_yaw += deg_to_rad(off)
		await get_tree().physics_frame
		await get_tree().physics_frame
		if p.crosshair_on_target and not p.call("_crosshair_meets", b):
			p.weapon().cancel_reload()
			p.weapon().ammo = 20
			p.weapon().cooldown = 0.0
			var hits0 := int(p.stats.hits)
			p.call("_try_fire")
			await get_tree().physics_frame
			beside = "%.1f deg off: %s" % [off, "body hit" if int(p.stats.hits) > hits0 else "missed"]
			break
	b.endless_hp = false
	b.invulnerable = true
	_log("AIM red beside the body: %s (want a body hit)" % beside)
	if not beside.ends_with("body hit"):
		fails += 1
	# 6. the look response in free air (Player.LOOK): one stroke of each length from where the
	# finger goes down, in pixels of a 720 high screen, at the default General sensitivity. The
	# reference turned 2.0, 3.9, 13.4, 36, 63, 131 and 218 degrees for these strokes whatever
	# their speed: a slow first stretch, the full rate, then faster and faster. Bringing the finger
	# back to where it went down turns the view back.
	p.assist_on = false
	var sens_was := int(Game.settings.sens_general)
	Game.settings.sens_general = int(Game.DEFAULT_SETTINGS.sens_general)
	var look := PackedStringArray()
	var look_ok := true
	for want: Array in [[30.0, 2.0], [60.0, 3.9], [100.0, 13.9], [200.0, 38.9], [300.0, 66.0], [450.0, 131.4], [600.0, 216.1]]:
		var yaw0 := p.aim_yaw
		var turned := 0.0
		var last_yaw := yaw0
		p.look_begin()
		var left := float(want[0]) * vh / 720.0
		while left > 0.0:                                # a finger's worth of small moves
			var step := minf(left, 7.0 * vh / 720.0)
			p.add_look(Vector2(step, 0.0))
			left -= step
			turned += absf(rad_to_deg(wrapf(p.aim_yaw - last_yaw, -PI, PI)))
			last_yaw = p.aim_yaw
		look.append("%d px=%.1f" % [int(want[0]), turned])
		if absf(turned - float(want[1])) > maxf(0.3, float(want[1]) * 0.03):
			look_ok = false
	var yaw1 := p.aim_yaw
	p.look_begin()
	p.add_look(Vector2(100.0 * vh / 720.0, 0.0))         # one big move out, small ones back
	for i in 20:
		p.add_look(Vector2(-5.0 * vh / 720.0, 0.0))
	var back := rad_to_deg(wrapf(p.aim_yaw - yaw1, -PI, PI))
	var pitch0 := p.aim_pitch
	p.look_begin(false, true)
	p.add_look(Vector2(0.0, -100.0 * vh / 720.0))
	var up := rad_to_deg(p.aim_pitch - pitch0)
	Game.settings.sens_general = sens_was
	p.assist_on = true
	_log("AIM look response: %s deg; out and back 100 px ends %.2f deg off; 100 px up at the full rate = %.1f deg (want 2.0, 3.9, 13.9, 38.9, 66.0, 131.4, 216.1 within 3%%; 0; about 18)"
		% [", ".join(look), absf(back), up])
	if not look_ok or absf(back) > 0.05 or absf(up - 18.0) > 1.0:
		fails += 1
	_log("AIM RESULT fails=%d" % fails)
	get_tree().quit(1 if fails > 0 else 0)
