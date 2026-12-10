extends Node
## The lobby's frame time (needs a renderer: run it through tools/qa/capture.sh, which uses Xvfb and
## software OpenGL, or on a device):
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/bench_lobby.gd
## The hero wears LW_BENCH_BUNDLE (default NIGHT ALPHA: the aura's outfit) at the graphics level
## LW_BENCH_GRAPHICS (default 0 = LOW), alone on the podium, the frame rate uncapped (no v-sync,
## no max_fps); after LW_BENCH_WARM s (default 3) it times LW_BENCH_FRAMES frames (default 400)
## and prints one line:
##   BENCH lobby graphics=<n> bundle=<id> frames=<n> median_ms=.. p90_ms=.. mean_ms=.. cpu_ms=..
##   draw_calls=.. primitives=.. objects=..
## (cpu_ms: the renderer's own CPU time a frame, RenderingServer's measured render time). Software
## GL makes every number far larger than a phone's; compare runs on the same machine only (a
## before / after), several times on a busy one. Returns 0 (a measure, no check).

func run(at: Node) -> int:
	var bundle := OS.get_environment("LW_BENCH_BUNDLE")
	if bundle == "":
		bundle = CharacterModel.LEGENDARY_ID
	var graphics := int(OS.get_environment("LW_BENCH_GRAPHICS")) if OS.get_environment("LW_BENCH_GRAPHICS") != "" else 0
	var warm := float(OS.get_environment("LW_BENCH_WARM")) if OS.get_environment("LW_BENCH_WARM") != "" else 3.0
	var n := int(OS.get_environment("LW_BENCH_FRAMES")) if OS.get_environment("LW_BENCH_FRAMES") != "" else 400
	await at.wait(1.5)
	var lobby := get_tree().current_scene as Lobby
	if lobby == null:
		print("BENCH no lobby")
		return 0
	if lobby.dialogs.modal:
		lobby.dialogs.close_modal()
	Game.settings.graphics = graphics
	Game.settings.visual_effects = true
	Game.settings_changed.emit()
	Game.profile.bundle = bundle
	lobby.wear(bundle)
	Engine.max_fps = 0
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	var vp := get_viewport().get_viewport_rid()
	RenderingServer.viewport_set_measure_render_time(vp, true)
	await at.wait(warm)
	var times := PackedFloat32Array()
	times.resize(n)
	var cpu := 0.0
	var last := Time.get_ticks_usec()
	for i in n:
		await get_tree().process_frame
		var now := Time.get_ticks_usec()
		times[i] = (now - last) / 1000.0
		last = now
		cpu += RenderingServer.viewport_get_measured_render_time_cpu(vp)
	var dc := RenderingServer.viewport_get_render_info(vp, RenderingServer.VIEWPORT_RENDER_INFO_TYPE_VISIBLE, RenderingServer.VIEWPORT_RENDER_INFO_DRAW_CALLS_IN_FRAME)
	var pr := RenderingServer.viewport_get_render_info(vp, RenderingServer.VIEWPORT_RENDER_INFO_TYPE_VISIBLE, RenderingServer.VIEWPORT_RENDER_INFO_PRIMITIVES_IN_FRAME)
	var ob := RenderingServer.viewport_get_render_info(vp, RenderingServer.VIEWPORT_RENDER_INFO_TYPE_VISIBLE, RenderingServer.VIEWPORT_RENDER_INFO_OBJECTS_IN_FRAME)
	var sorted := times.duplicate()
	sorted.sort()
	var mean := 0.0
	for t in times:
		mean += t
	mean /= maxf(n, 1)
	print("BENCH lobby graphics=%d bundle=%s frames=%d median_ms=%.2f p90_ms=%.2f mean_ms=%.2f cpu_ms=%.2f draw_calls=%d primitives=%d objects=%d"
		% [graphics, bundle, n, sorted[n / 2], sorted[int(n * 0.9)], mean, cpu / maxf(n, 1), dc, pr, ob])
	return 0
