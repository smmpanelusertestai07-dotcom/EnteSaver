extends Node
## What the outfits with a body of their own (scripts/bundle_body.gd: NIGHT ALPHA since 1.14, BLAZE
## RUNNER, VOID PHANTOM, GOLD STRIKE) cost a SQUAD frame, against today's outfits:
##   tools/qa/capture.sh <dir> 1560x720 script:res://tests/perf_bodies.gd
## A SQUAD training match (4 against 4) with every fighter standing in front of the player's camera,
## closer than the team match's shadow cut (TeamArena.SHADOW_CUT_M: all of them cast shadows) and the
## enemies outlined: the frame counted as tests/shots_map.gd counts it (the Compatibility renderer's
## draw calls with the shadow pass inside, the primitives with the shadow pass's added), on LOW,
## MEDIUM and HIGH, with the same eight fighters in each SET of outfits:
## - TODAY: bodies off (BundleBody.enabled), NIGHT ALPHA in its pieces of character.glb, the bots in
##   the five old outfits (1.13's bots);
## - NEW: NIGHT ALPHA's body, the bots in the three new outfits;
## - ROOKIE and MIXED (for the texture memory): the player in ROOKIE, the bots in the old outfits
##   (bodies off) or in the new ones;
## - GAME: the player in ROOKIE, the bots in what the game dresses them in when the match starts on
##   LW_PERF_LEVEL (0 LOW, 1 MEDIUM: the default; BundleBody.bot_bundles, the five old outfits there);
## then each outfit alone (one enemy in front, everyone else hidden: the frame minus the empty one).
## Another fighter's body steps its levels of detail down sooner on LOW and MEDIUM
## (BundleBody.FAR_LOD_BIAS): without that NEW drew more primitives than TODAY on both.
## PERF lines in the run log, a shot of each set on each level (perf_squad8_<set>_<level>.png).
## Fails when NEW costs a LOW or MEDIUM frame more draw calls or more primitives than TODAY (the
## lane's budget: no worse than today on LOW and MEDIUM).
## The texture memory is logged too. Performance's monitor counts every texture the process holds,
## and every model holds character.glb's (all the old outfits' maps): a set's own figure is the one
## taken before any other set was worn, so LW_PERF_FIRST=<set> picks the set that goes first (each
## tools/qa/capture.sh run is a fresh process). With LW_PERF_TEX_MAX=<MiB> (the figure of a run with
## LW_PERF_FIRST=rookie) the first set's must be no more (TEX_SLACK_MIB: the monitor's noise; one
## body's maps are 2.7 MiB and more): GAME on LOW and on MEDIUM, a SQUAD of bots no dearer than 1.13's.

const SETS := {
	"today": ["wolf", "desert", "neon", "shadow", "royal", "default", "desert", "neon"],
	"new": ["wolf", "blaze", "phantom", "strike", "blaze", "phantom", "strike", "blaze"],
	"rookie": ["default", "desert", "neon", "shadow", "royal", "default", "desert", "neon"],
	"mixed": ["default", "blaze", "phantom", "strike", "blaze", "phantom", "strike", "blaze"],
	"game": [],                      # (the bots' outfits as the game picks them: run)
}
## The sets worn with bodies on.
const WITH_BODIES := ["new", "mixed", "game"]
const TEX_SLACK_MIB := 0.5
const ALONE := ["default", "desert", "neon", "shadow", "royal", "wolf|today", "wolf", "blaze", "phantom", "strike"]
const LEVELS := ["LOW", "MEDIUM", "HIGH"]
const FRAMES := 4                    # frames counted per measure (the largest kept)

var at: Node
var _fails := 0


func run(autotest: Node) -> int:
	at = autotest
	var first := OS.get_environment("LW_PERF_FIRST")
	var order: Array = [first] if SETS.has(first) else []
	for k: String in SETS:
		if not order.has(k):
			order.append(k)
	await at.wait(1.0)
	# the match starts in the first set (the bots' outfits too), so its textures are the only ones
	# loaded; GAME's bots in what TeamArena picks them on the level the match starts on
	var sets := SETS.duplicate(true)
	var level := clampi(int(OS.get_environment("LW_PERF_LEVEL")), 0, 1) if OS.get_environment("LW_PERF_LEVEL") != "" else 1
	var picks := BundleBody.bot_bundles(level)
	for i in 8:
		(sets.game as Array).append("default" if i == 0 else String(picks[i % picks.size()]))
	var first_set: Array = sets[order[0]]
	BundleBody.enabled = order[0] in WITH_BODIES
	Game.practice = false
	Game.settings.graphics = level
	Game.profile.bundle = String(first_set[0])
	var tm := TeamArena.offline_match(4, "training", 0)
	if order[0] != "game":
		for e: Dictionary in tm.roster:
			e.bundle = String(first_set[int(e.slot)])
	Game.team_match = tm
	Game.goto_arena()
	await at.wait(1.5)
	var arena: Node = get_tree().current_scene
	arena.set("prep_left", 0.5)
	await at.wait_for_phase(arena, 1, 60.0)
	await at.wait(0.5)
	var p: Player = arena.get("player")
	var slots: Array = arena.get("slots")
	_check(p != null and slots.size() == 8, "a SQUAD training match: 8 fighters (%d)" % slots.size())
	if p == null or slots.size() != 8:
		return _fails
	if order[0] == "game":
		var dressed := []
		var bodies := 0
		for f: Fighter in slots:
			dressed.append(f.model.bundle)
			if f.model.bundle_body != null and f.model.bundle_body.key != "":
				bodies += 1
		sets.game = dressed
		_check(level >= BundleBody.BOT_BODIES_FROM or bodies == 0,
			"a SQUAD started on %s: no bot in a body (%s)" % [LEVELS[level], str(dressed)])
	var others: Array[Fighter] = []
	for f: Fighter in slots:
		if f != p:
			others.append(f)
		if f is Bot:
			(f as Bot).frozen = true
		f.invulnerable = true
		f.hold_fire = true
	(arena.get("hud") as Node).process_mode = Node.PROCESS_MODE_DISABLED
	var base: Vector3 = arena.call("closest_nav_point", Vector3(0.0, 0.0, 5.2))
	p.global_position = base
	p.aim_yaw = 0.0
	p.aim_pitch = 0.0
	for i in others.size():
		var row := 0 if i < 4 else 1
		var col := i % 4
		var spot := base + Vector3(-2.4 + col * 1.6 + row * 0.8, 0.0, -4.5 - row * 3.0)
		others[i].global_position = arena.call("closest_nav_point", spot)
		others[i].velocity = Vector3.ZERO
		others[i].aim_yaw = PI
	await at.wait(1.0)
	var cost := {}                   # "<set> <level>" -> Vector2i(draw calls, primitives)
	for s: String in order:
		_wear(slots, sets[s] as Array, s in WITH_BODIES)
		await at.wait(0.6)
		var worn := []
		for f: Fighter in slots:
			worn.append(f.model.bundle + ("*" if f.model.bundle_body and f.model.bundle_body.key != "" else ""))
		at.log_line("PERF set %s worn %s (* = a body)" % [s, str(worn)])
		_check(_all_worn(slots, sets[s] as Array, s in WITH_BODIES), "set %s: every fighter wears its outfit" % s)
		for g in LEVELS.size():
			Game.settings.graphics = g
			arena.call("apply_graphics")
			await at.wait(0.6)
			cost["%s %d" % [s, g]] = await _measure("squad8 %s %s" % [s, LEVELS[g]])
			if s == order[0] and g == 1:
				var tex := Performance.get_monitor(Performance.RENDER_TEXTURE_MEM_USED) / 1048576.0
				at.log_line("PERF texture memory with only set %s ever worn: %.1f MiB (video memory %.1f MiB)" % [s,
					tex, Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED) / 1048576.0])
				var cap := OS.get_environment("LW_PERF_TEX_MAX")
				if cap != "":
					_check(tex <= float(cap) + TEX_SLACK_MIB, "set %s, the match started on %s: texture memory %.1f MiB, no more than %.1f (+%.1f)" % [
						s, LEVELS[level], tex, float(cap), TEX_SLACK_MIB])
			await at.shot("perf_squad8_%s_%s" % [s, String(LEVELS[g]).to_lower()])
	for g in [0, 1]:
		var a: Vector2i = cost["today %d" % g]
		var b: Vector2i = cost["new %d" % g]
		_check(b.x <= a.x and b.y <= a.y, "SQUAD on %s: the new outfits cost no more than today's (draw calls %d vs %d, primitives %d vs %d)" % [
			LEVELS[g], b.x, a.x, b.y, a.y])
	# each outfit alone: one enemy in front of the player, everyone else hidden
	var lone := others[4]
	lone.global_position = arena.call("closest_nav_point", base + Vector3(0.0, 0.0, -4.5))
	for g in [0, 1]:
		Game.settings.graphics = g
		arena.call("apply_graphics")
		for f: Fighter in slots:
			f.visible = false
		await at.wait(0.5)
		var empty := await _measure("none %s" % LEVELS[g])
		lone.visible = true
		for id: String in ALONE:
			BundleBody.enabled = not id.ends_with("|today")
			lone.model.apply_bundle(id.get_slice("|", 0))
			await at.wait(0.3)
			var m := await _measure("alone %s %s" % [id, LEVELS[g]])
			at.log_line("PERF character %s %s: draw_calls=%d primitives=%d (its frame minus the empty one)" % [
				id, LEVELS[g], m.x - empty.x, m.y - empty.y])
	BundleBody.enabled = true
	at.log_line("PERF done: %d failed" % _fails)
	return _fails


func _check(ok: bool, what: String) -> void:
	at.log_line(("ok    " if ok else "FAIL  ") + what)
	if not ok:
		_fails += 1


## Dresses the fighters (slot order) in a set; `bodies`: bodies on (NEW) or off (TODAY).
func _wear(slots: Array, outfits: Array, bodies: bool) -> void:
	BundleBody.enabled = bodies
	for i in slots.size():
		(slots[i] as Fighter).model.apply_bundle(String(outfits[i]))


func _all_worn(slots: Array, outfits: Array, bodies: bool) -> bool:
	for i in slots.size():
		var m := (slots[i] as Fighter).model
		var has_body := m.bundle_body != null and m.bundle_body.key != ""
		if m.bundle != String(outfits[i]) or has_body != (bodies and BundleBody.key_of(m.bundle) != ""):
			return false
	return true


## The frame's draw calls (the shadow pass inside) and primitives (the shadow pass's added), the
## largest of FRAMES frames.
func _measure(tag: String) -> Vector2i:
	var vp := get_viewport().get_viewport_rid()
	var V := RenderingServer.VIEWPORT_RENDER_INFO_TYPE_VISIBLE
	var S := RenderingServer.VIEWPORT_RENDER_INFO_TYPE_SHADOW
	var out := Vector2i.ZERO
	var objects := 0
	for i in FRAMES:
		await RenderingServer.frame_post_draw
		var dc := RenderingServer.viewport_get_render_info(vp, V, RenderingServer.VIEWPORT_RENDER_INFO_DRAW_CALLS_IN_FRAME)
		var pr := RenderingServer.viewport_get_render_info(vp, V, RenderingServer.VIEWPORT_RENDER_INFO_PRIMITIVES_IN_FRAME) \
			+ RenderingServer.viewport_get_render_info(vp, S, RenderingServer.VIEWPORT_RENDER_INFO_PRIMITIVES_IN_FRAME)
		objects = maxi(objects, RenderingServer.viewport_get_render_info(vp, V, RenderingServer.VIEWPORT_RENDER_INFO_OBJECTS_IN_FRAME))
		out = Vector2i(maxi(out.x, dc), maxi(out.y, pr))
	at.log_line("PERF %s draw_calls=%d primitives=%d objects=%d texture_mem=%.1f MiB" % [tag, out.x, out.y, objects,
		Performance.get_monitor(Performance.RENDER_TEXTURE_MEM_USED) / 1048576.0])
	return out
