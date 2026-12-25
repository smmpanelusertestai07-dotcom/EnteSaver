extends Node
## Unit tests for the pure gameplay logic. Run through the scene, so the autoloads exist:
##   godot --headless --path . res://tests/run_tests.tscn

const GuardCode := preload("res://autoload/guard.gd")     # its static helpers, without the autoload
const GameCode := preload("res://autoload/game.gd")       # (the same for Game's)
const NetFeatureCheck := preload("res://tests/net_feature_check.gd")
const LanUnitCheck := preload("res://tests/lan_unit_check.gd")
const DirectCheck := preload("res://tests/direct_check.gd")
const MatchUnitCheck := preload("res://tests/match_unit_check.gd")
const RoundRulesUnit := preload("res://tests/round_rules_unit.gd")
const RoomRulesUnit := preload("res://tests/room_rules_unit.gd")
const TeamLobbyUnit := preload("res://tests/team_lobby_unit.gd")   # DUO / SQUAD: WP-B1 fills it
const TeamHudUnit := preload("res://tests/team_hud_unit.gd")       # DUO / SQUAD: WP-B2 fills it
const TeamRulesUnit := preload("res://tests/team_rules_unit.gd")   # DUO / SQUAD: WP-C fills it
const TeamNetUnit := preload("res://tests/team_net_unit.gd")       # DUO / SQUAD: WP-N fills it
const GroupLobbyUnit := preload("res://tests/group_lobby_unit.gd") # GROUPS: the lobby (UI)
const HudFeedbackUnit := preload("res://tests/hud_feedback_unit.gd") # round 8: the match feedback
const ServerUnit := preload("res://tests/server_unit.gd")       # the game's server: coins, PAID CUSTOM, BUY COINS
const Ui3Unit := preload("res://tests/ui3_unit.gd")             # 1.13: TRANSACTIONS, orders, PAID CUSTOM, chat keep, KeyboardLift
const VoiceUnit := preload("res://tests/voice_unit.gd")             # round 8: the microphone's permission, input, resampling

var _fails := 0
var _passes := 0


func _check(cond: bool, what: String) -> void:
	if cond:
		_passes += 1
	else:
		_fails += 1
		print("FAIL: ", what)


func _near(a: float, b: float, what: String, eps := 0.001) -> void:
	_check(absf(a - b) <= eps, "%s (got %f, want %f)" % [what, a, b])


## A fighter without armour (Lone Wolf gives both level 2 every round; the tests try both).
class Unarmored extends Bot:
	func armor_mult(_zone: String) -> float:
		return 1.0


## A Cloud that keeps what it would send to the relay instead of sending it: [topic, payload
## size, retained] for each message, and every packet (DELETE MY DATA's checks).
class RecordingCloud extends Cloud:
	var published: Array = []
	var packets: Array = []

	func _publish(topic: String, payload: PackedByteArray, retain := false) -> void:
		if _connected:
			published.append([topic, payload.size(), retain])

	func _send_packet(p: PackedByteArray) -> void:
		packets.append(p)


func _ready() -> void:
	_test_damage()
	_test_damage_shown()
	_test_spread()
	_test_weapon_state()
	_test_kit()
	_test_bot_sidearm()
	_test_sidearm_caps()
	_test_hud_layout()
	_test_hud_look()
	_test_hud_touch_areas()
	_test_hud_net_buttons()
	_test_hud_close_up()
	_test_guard()
	_test_signer_digests()
	_test_log_marks()
	_test_settings_sanitize()
	_test_settings_v6()
	_test_minimap()
	_test_fps_options()
	_test_sensitivity_per_sight()
	_test_controls_settings()
	_test_settings_panel()
	_test_in_match_question()
	_test_delete_my_data()
	_test_delete_money()
	_test_auto_graphics()
	_test_perf_governor()
	_test_modes()
	_test_profile_keys()
	_test_profile_migration()
	_test_career()
	_test_history()
	_test_honour()
	_test_results_pages()
	_test_spectating_card()
	_test_signed_cards()
	_test_card_v2()
	_test_blocking()
	_test_id_search()
	_test_online_status()
	_test_net_limits()
	NetFeatureCheck.run(self)     # ping, smoothing, chat, card v3, voice codec (tests/net_feature_check.gd)
	LanUnitCheck.run(self)        # PLAY WITHOUT INTERNET: code, discovery, pairing, tampering (tests/lan_unit_check.gd)
	DirectCheck.run(self)         # the direct UDP path: STUN, sealed packets, fallback (tests/direct_check.gd)
	_test_session_ends()
	_test_session_file()
	_test_release_fixes()
	_test_safe_saves()
	_test_clear_cache()
	_test_music_duck()
	_test_row_tap()
	_test_ask_slots()
	_test_whiz()
	_test_practice_kept()
	_test_no_sprint_firing()
	_test_move_speeds()
	_test_lobby_ui_rules()
	MatchUnitCheck.run(self)      # round cap, end-of-match numbers, out banner, challenge rows (tests/match_unit_check.gd)
	RoundRulesUnit.run(self)      # two-stage clock, zone over time, weapon cooldown, kit (tests/round_rules_unit.gd)
	RoomRulesUnit.run(self)       # a custom room's rules: defaults, cleaning, text, each option (tests/room_rules_unit.gd)
	TeamLobbyUnit.run(self)       # DUO / SQUAD lobby, START, TEAM invites, records (tests/team_lobby_unit.gd)
	TeamHudUnit.run(self)         # DUO / SQUAD match HUD and results (tests/team_hud_unit.gd)
	TeamRulesUnit.run(self)       # DUO / SQUAD rules: knocks, revives, rounds (tests/team_rules_unit.gd)
	TeamNetUnit.run(self)         # DUO / SQUAD between two phones (tests/team_net_unit.gd)
	GroupLobbyUnit.run(self)      # GROUPS in the lobby: bar, START gating, the line-up, texts (tests/group_lobby_unit.gd)
	preload("res://tests/menus_unit.gd").run(self)   # out of the match, round 8 (tests/menus_unit.gd)
	HudFeedbackUnit.run(self)     # round 8: death card, damage numbers, minimap, feed, wall, migration (tests/hud_feedback_unit.gd)
	preload("res://tests/hit_feedback_unit.gd").run(self)   # the hit feedback's fixed look (1.14): marker, numbers, direction, outline, v12 (tests/hit_feedback_unit.gd)
	ServerUnit.run(self)          # the game's server client: signing, retries, polls, paid rooms, buying (tests/server_unit.gd)
	preload("res://tests/paid_guard_unit.gd").run(self)   # G1, the paid guard: only the paid room's own match beats, reports and shows the prize (tests/paid_guard_unit.gd)
	Ui3Unit.run(self)             # 1.13: TRANSACTIONS, orders kept, the pill's total, withdraw, server full, chat keep, typing bar
	VoiceUnit.run(self)           # the microphone through its OS seam (tests/voice_unit.gd)
	preload("res://tests/bundle_unit.gd").run(self)   # the legendary outfit NIGHT ALPHA (tests/bundle_unit.gd)
	preload("res://tests/meshy_char_unit.gd").run(self)   # the Meshy characters on our skeleton (tests/meshy_char_unit.gd)
	preload("res://tests/bundle_body_unit.gd").run(self)   # the outfits with a body of their own: NIGHT ALPHA, BLAZE RUNNER, VOID PHANTOM, GOLD STRIKE (tests/bundle_body_unit.gd)
	preload("res://tests/body_fit_unit.gd").run(self)   # the clips fitted to those bodies: the support hand, the shoes on the floor, the gun clear of the thigh (tests/body_fit_unit.gd)
	preload("res://tests/body_parity_unit.gd").run(self)   # an outfit with a body changes no hit zone, no muzzle, and the sight stays out of the face (tests/body_parity_unit.gd)
	preload("res://tests/relay_unit.gd").run(self)   # the game's own relay: login, CONNACK 5, back-off, presence, pace (tests/relay_unit.gd)
	preload("res://tests/tls_unit.gd").run(self)   # the CAs the game trusts for https and wss: its own list, certs/ca-bundle.crt (tests/tls_unit.gd)
	preload("res://tests/local_runs_unit.gd").run(self)   # local runs never contact the live servers: dead local addresses unless named (tests/local_runs_unit.gd)
	preload("res://tests/restore_unit.gd").run(self)   # RESTORE AFTER A REINSTALL: keys, copy, find, late take, forget, shared ids (tests/restore_unit.gd)
	preload("res://tests/hero_body_unit.gd").run(self)   # 1.14's hero body on the locked gameplay skeleton (tests/hero_body_unit.gd)
	preload("res://tests/autotest_unit.gd").run(self)   # the autotest harness's verdict: a stopped run, SCRIPT ERRORs (tests/autotest_unit.gd)
	preload("res://tests/weapons_unit.gd").run(self)   # the guns' 2026 numbers: stat panel, public orders, magazines, shots to kill, kits (tests/weapons_unit.gd)
	preload("res://tests/gun_models_unit.gd").run(self)   # every gun its own model and icon: budgets, one material, markers (tests/gun_models_unit.gd)
	await _test_pop_text_sizes()
	print("TESTS: %d passed, %d failed" % [_passes, _fails])
	get_tree().quit(1 if _fails > 0 else 0)


## How many sizes the HUD's popping fonts hold in the TextServer (it keeps every size drawn).
func _pop_font_sizes() -> int:
	var ts := TextServerManager.get_primary_interface()
	var n := 0
	for kind: String in ["heavy", "title", "number"]:
		for rid: RID in HudDraw.face(kind).get_rids():
			n += ts.font_get_size_cache_list(rid).size()
	return n


## Text that pops (VICTORY!, the countdown, the score, damage numbers) is drawn at one font size and
## grown by the drawing: a size that followed the pop kept a new set of glyphs at almost every frame
## (some 45 MB a win; the flow soak's growth on CI). Drawn frames, as the HUD draws them.
func _test_pop_text_sizes() -> void:
	var ctl := Control.new()
	ctl.size = Vector2(1280, 720)
	add_child(ctl)
	var pops: Array[float] = [1.0]
	var old_way := [false]
	ctl.draw.connect(func() -> void:
		for p: float in pops:
			if old_way[0]:
				HudDraw.text(ctl, "VICTORY!", Vector2(640, 360), int(144 * p), Color.WHITE, 1, 21, "heavy")
				continue
			HudDraw.text_popped(ctl, "VICTORY!", Vector2(640, 360), 144, p, Color.WHITE, 1, 21, "heavy")
			HudDraw.text_popped(ctl, "VICTORY!", Vector2(640, 360), 144, p, Color.WHITE, 1, 5, "heavy")
			HudDraw.text_popped(ctl, "3", Vector2(640, 220), 108, p, Color.WHITE, 1, 6, "title")
			HudDraw.text_popped(ctl, "2", Vector2(420, 120), 79, p, Color.WHITE, 1, 4, "number")
			HudHits.draw_number(ctl, Vector2(300, 400), 47.0, true, 30, 1.0, p))
	ctl.queue_redraw()
	await get_tree().process_frame
	await get_tree().process_frame
	var before := _pop_font_sizes()
	pops.assign([1.25, 1.217, 1.183, 1.15, 1.117, 1.083, 1.05, 1.017, 1.3, 1.35, 1.32, 1.006])
	ctl.queue_redraw()
	await get_tree().process_frame
	await get_tree().process_frame
	var after := _pop_font_sizes()
	_check(after == before, "popping text keeps its font sizes at any pop (%d sizes, then %d)" % [before, after])
	old_way[0] = true
	ctl.queue_redraw()
	await get_tree().process_frame
	await get_tree().process_frame
	_check(_pop_font_sizes() > after, "a font drawn at a new size keeps it (what the check above counts)")
	ctl.queue_free()


func _test_damage() -> void:
	var ar: Dictionary = Weapons.DEFS.ar
	# (the 2026 numbers: the M4A1 does 54 down to 32.4 between 45.1 and 112.9 m; was 40 to 24
	# between 30 and 80 m. The falloff itself is unchanged, so the checks read the gun's own numbers.)
	var full := float(ar.damage)
	_near(Weapons.damage_at(ar, full, 10.0), full, "AR no falloff inside falloff_start")
	_near(Weapons.damage_at(ar, full, float(ar.range)), float(ar.min_damage), "AR min damage at max range")
	var mid := Weapons.damage_at(ar, full, (float(ar.falloff_start) + float(ar.range)) * 0.5)
	_check(mid < full and mid > float(ar.min_damage), "AR falloff in between")
	_near(Weapons.zone_mult(ar, "head"), 3.6, "AR head multiplier")
	# (changed on purpose in 1.14.0: the reference roster's April 2026 update took the limb
	# multiplier away, legs take what the body takes; they took 0.75 x)
	_near(Weapons.zone_mult(ar, "limb"), 1.0, "legs take what the body takes")
	_near(Weapons.zone_mult(ar, "body"), 1.0, "body multiplier")
	var smg: Dictionary = Weapons.DEFS.smg
	_check(Weapons.zone_mult(smg, "head", 25.0) < Weapons.zone_mult(smg, "head", 5.0), "SMG headshot bonus decays with range")
	# (level 2 armour: the vest stops 35 % flat since the hit numbers 3, the helmet 45 %)
	_near(Weapons.after_armor(100.0, "body", Weapons.VEST_REDUCTION, Weapons.HELMET_REDUCTION), 65.0, "a Lv2 vest stops 35%")
	_near(Weapons.after_armor(100.0, "head", Weapons.VEST_REDUCTION, Weapons.HELMET_REDUCTION), 55.0, "a Lv2 helmet stops 45%")
	_near(Weapons.after_armor(10.0, "zone", 0.35, 0.35), 10.0, "zone ignores armor")
	# (the AK47's armoury bar shows 10 % penetration since 1.14.0: the BIZON is the gun without any)
	_near(Weapons.pen_mult(Weapons.DEFS.bizon, "body"), 1.0, "no penetration: no change")
	var groza: Dictionary = Weapons.DEFS.groza
	# (the GROZA's penetration is its armoury bar's 30 % since 1.14.0; it was 34 %, and 25 % before)
	_near(Weapons.after_armor(100.0 * Weapons.pen_mult(groza, "body"), "body", Weapons.VEST_REDUCTION, Weapons.HELMET_REDUCTION),
		100.0 * (1.0 - Weapons.VEST_REDUCTION * 0.70), "30% penetration: the vest stops 70 % of its share")
	_near(Weapons.pen_mult(groza, "zone"), 1.0, "penetration does nothing outside armour")
	# Hits to kill through Lv2 armour (200 HP), like the reference roster.
	_check(_hits("ar", "body") >= 7 and _hits("ar", "body") <= 9, "M4A1: 7..9 body shots kill (%d)" % _hits("ar", "body"))
	_check(_hits("ar", "head") == 3, "M4A1: 3 headshots kill (%d)" % _hits("ar", "head"))
	_check(_hits("ak", "body") < _hits("ar", "body"), "AK47 hits harder than the M4A1")
	# (many light bullets, fifteen a second)
	_check(_hits("smg", "body") == 13, "MP40: 13 body shots (%d)" % _hits("smg", "body"))
	_check(_hits("pistol", "head") == 1, "hand cannon headshot is a one-tap through a Lv2 helmet")
	_check(_hits("lever", "body") == 2, "M1887: two shells to the body")
	_check(_hits("sg", "body") == 2, "M1014: two shells to the body")
	_check(_hits("kar98k", "head") == 1 and _hits("sniper", "head") == 1, "bolt rifles one-tap the head")
	_check(_hits("sniper", "body") == 2, "the heavy sniper's penetration: two body shots")
	# (changed on purpose in 1.14.0: no limb multiplier any more, see above; leg shots needed more)
	_check(_hits("ar", "limb") == _hits("ar", "body"), "leg shots kill as body shots do")
	for id in Weapons.PICKABLE:
		_check(Weapons.DEFS.has(id), "pickable weapon %s exists" % id)
		var def: Dictionary = Weapons.DEFS.get(id, {})
		_check(def.get("attach") is Array, "%s lists its attachments" % id)
		for key: String in Weapons.STATS:
			var v := float(Weapons.stat_bars(id)[key])
			_check(v >= 0.0 and (v <= 100.0 or key == "MAGAZINE"), "%s's stat bars inside 0..100 (%s %.1f)" % [id, key, v])


## The damage shown is the damage done. For every gun and the fists, against a bot with and without
## armour, shot after shot until it falls (head, body and leg pellets mixed, near and far, the last
## shot more than it had left): every number as the HUD shows it is what the shot took, the
## head-coloured one only the head pellets' part, and all of them add up to exactly the 200 HP lost,
## as do the stats (results DAMAGE, CAREER). Online, hits on the other phone's fighter show no more
## than it has left as this phone's hits leave it.
func _test_damage_shown() -> void:
	var zones := ["body", "head", "limb", "body", "body"]
	for armored: bool in [true, false]:
		for id: String in Weapons.PICKABLE + ["fists", Weapons.SIDEARM]:
			var d: Dictionary = Weapons.DEFS[id]
			var shooter := Bot.new()
			var target: Bot = Bot.new() if armored else Unarmored.new()
			for f: Bot in [shooter, target]:
				f.process_mode = Node.PROCESS_MODE_DISABLED
				add_child(f)
			shooter.set_loadout(id)
			var shown := []               # [the number as the HUD shows it, head colour]
			shooter.hit_landed.connect(func(_t: Fighter, amount: float, head: bool, _p: Vector3, _k: bool) -> void:
				shown.append([maxi(roundi(amount), 1), head]))
			var parts_ok := true
			var shots := 0
			while target.alive and shots < 200:
				var hits := []
				var want := {"head": 0.0, "body": 0.0}
				for i in int(d.pellets):
					var zone: String = zones[(shots + i) % zones.size()]
					var dist: float = [2.0, 9.0, 24.0][shots % 3]
					var raw := Weapons.damage_at(d, float(d.damage), dist) * Weapons.zone_mult(d, zone, dist) * Weapons.pen_mult(d, zone)
					hits.append([target, zone, raw, Vector3.ZERO])
					want["head" if zone == "head" else "body"] += target.hit_points(raw, zone)
				var n0 := shown.size()
				var hp0 := target.hp
				shooter.land_hits(hits)
				var got := {"head": 0, "body": 0}
				for k in range(n0, shown.size()):
					got["head" if shown[k][1] else "body"] += int(shown[k][0])
				if target.alive:
					parts_ok = parts_ok and got.head == roundi(want.head) and got.body == roundi(want.body)
				parts_ok = parts_ok and got.head + got.body == roundi(hp0 - target.hp)
				shots += 1
			var total := 0
			for s: Array in shown:
				total += int(s[0])
			var what := "%s vs a bot %s" % [d.name, "in armour" if armored else "without armour"]
			_check(not target.alive and total == roundi(Fighter.MAX_HP),
				"%s: the numbers shown add up to the 200 HP it lost (%d in %d shots)" % [what, total, shots])
			_check(parts_ok, "%s: each shot shows what it took, the head part alone in head colour" % what)
			_check(roundi(float(shooter.stats.damage)) == total, "%s: the stats count what the numbers showed (%d)" % [what, roundi(float(shooter.stats.damage))])
			shooter.free()
			target.free()
	# Online: the other phone applies the hits; this phone shows what they will take there.
	var me := Bot.new()
	me.is_player = true
	var other := RemoteFighter.new()
	for f: Bot in [me, other]:
		f.process_mode = Node.PROCESS_MODE_DISABLED
		add_child(f)
	me.set_loadout("ak")
	other.set_loadout("ak")
	var sum := [0.0]
	me.hit_landed.connect(func(_t: Fighter, amount: float, _h: bool, _p: Vector3, _k: bool) -> void: sum[0] += amount)
	for i in 30:
		me.land_hits([[other, "head" if i % 3 == 0 else "body", 46.0 * (2.5 if i % 3 == 0 else 1.0), Vector3.ZERO]])
	_check(is_equal_approx(sum[0], Fighter.MAX_HP) and other.hp_left == 0.0,
		"online: the numbers stop at the HP the other phone has left (%d)" % roundi(sum[0]))
	var state := RemoteFighter.pack(other)
	state[8] = Fighter.MAX_HP
	other.apply_state(state)
	_check(other.hp_left == 0.0, "online: a report sent before the hits got there does not give the HP back")
	other._hit_sent_at = -99.0
	state[8] = 120.0
	other.apply_state(state)
	var resynced := other.hp_left == 120.0
	state[8] = 150.0
	other._hit_sent_at = Time.get_ticks_msec() / 1000.0
	other.apply_state(state)
	_check(resynced and other.hp_left == 150.0, "online: back in step with its reports once they caught up, heals count")
	me.free()
	other.free()


## Hits of `id` (all pellets, no falloff) that take 200 HP through Lv2 armour on `zone`.
func _hits(id: String, zone: String) -> int:
	var d: Dictionary = Weapons.DEFS[id]
	var raw := float(d.damage) * int(d.pellets) * Weapons.zone_mult(d, zone) * Weapons.pen_mult(d, zone)
	return ceili(200.0 / Weapons.after_armor(raw, zone, Weapons.VEST_REDUCTION, Weapons.HELMET_REDUCTION) - 0.0001)


func _test_spread() -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 42
	var fwd := Vector3(0.3, -0.1, -1.0).normalized()
	var max_ang := 0.0
	for i in 500:
		var d := Weapons.spread_dir(fwd, 3.0, rng)
		_check(d.is_normalized(), "spread dir normalized")
		max_ang = maxf(max_ang, rad_to_deg(fwd.angle_to(d)))
	_check(max_ang <= 3.0001, "spread stays inside 3 deg cone (max %f)" % max_ang)
	_check(max_ang > 2.0, "spread uses the cone (max %f)" % max_ang)
	_check(Weapons.spread_dir(fwd, 0.0, rng).is_equal_approx(fwd), "zero spread keeps direction")
	var up := Weapons.spread_dir(Vector3.UP, 2.0, rng)
	_check(up.is_normalized(), "spread works straight up")


func _test_weapon_state() -> void:
	var w := WeaponState.new("ar")
	_check(w.ammo == 30 and w.reserve == 120 and w.can_fire(), "AR starts full with reserve")
	w.on_fire()
	_check(w.ammo == 29 and not w.can_fire(), "cooldown after shot")
	w.tick(0.17)
	_check(w.can_fire(), "can fire after interval")
	_check(w.bloom == 0.0, "the first bullets stay on the dot")
	for i in 40:
		w.on_fire()
	_check(w.bloom > 0.0, "bloom grows")
	_check(w.bloom <= float(w.def.spread_max) + 0.0001, "bloom capped")
	w.ammo = 0
	_check(not w.can_fire(), "empty mag can't fire")
	_check(w.start_reload(), "reload starts")
	_check(not w.start_reload(), "reload not restarted")
	var done := false
	for i in 30:
		if w.tick(0.1):
			done = true
	_check(done and w.ammo == 30 and not w.reloading, "reload completes and refills")
	_check(w.reserve == 90, "reload takes ammo from the reserve (got %d)" % w.reserve)
	var f := WeaponState.new("fists")
	_check(f.infinite() and f.can_fire() and not f.start_reload(), "fists never run dry")
	_check(not w.start_reload(), "full mag doesn't reload")
	var pw := WeaponState.new("pistol")
	pw.on_fire()
	pw.tick(1.0)
	_check(pw.bloom == 0.0 and pw.burst == 0, "bloom/burst recover")


## The kit, the same in every mode: the round's gun at 0, the fists at 1 (an older build still
## reads both), the sidearm at 2, the same whatever the gun; SWITCH cycles gun -> sidearm -> fists;
## before a pick only the fists can be in hand (the sidearm comes with the gun); the sidearm is out
## of the pick grid, weaker per shot than every pickable pistol, 17 rounds and two spare magazines,
## no gun up quicker; it fires, runs dry and reloads like any gun; a new round refills it.
func _test_kit() -> void:
	var sd: Dictionary = Weapons.DEFS[Weapons.SIDEARM]
	var weakest := INF
	for id: String in Weapons.PICKABLE:
		if String(Weapons.DEFS[id]["class"]) == "PISTOL":
			weakest = minf(weakest, float(Weapons.DEFS[id].damage))
	# (changed on purpose in 1.14.0: the armoury's light 9 mm holds 17 rounds; it held 12)
	_check(not Weapons.PICKABLE.has(Weapons.SIDEARM) and float(sd.damage) < weakest * 0.6 and int(sd.mag) == 17
		and int(sd.reserve) in [17, 34] and String(sd["class"]) == "PISTOL" and Weapons.CYCLE == [Weapons.GUN, Weapons.SIDE, Weapons.FISTS],
		"the sidearm: not in the pick grid, well under the pickable pistols per shot (%.0f vs %.0f), 17 + %d rounds" % [sd.damage, weakest, sd.reserve])
	# (changed on purpose in numbers 4: a gun comes up by its kind, the handguns alike in 0.30 s; the sidearm was the quickest alone)
	for id: String in Weapons.PICKABLE:
		if String(Weapons.DEFS[id]["class"]) == "PISTOL":
			_check(float(sd.equip) == float(Weapons.DEFS[id].equip), "the sidearm draws as quick as the %s" % id)
		else:
			_check(float(sd.equip) < float(Weapons.DEFS[id].equip), "the sidearm draws quicker than the %s" % id)
	for id: String in ["ar", "lever", "sniper"]:
		var f := Bot.new()
		f.set_loadout(id)
		_check(f.weapons.size() == 3 and f.gun().id == id and f.weapons[1].id == "fists" and f.sidearm().id == Weapons.SIDEARM
			and f.current == Weapons.GUN, "the kit with the %s: [gun, fists, sidearm], the gun in hand" % id)
		f.free()
	var p := Player.new()
	add_child(p)
	p.process_mode = Node.PROCESS_MODE_DISABLED
	p.set_loadout("smg")
	var order: Array[int] = []
	for i in 4:
		p.switch_weapon(p.next_weapon())
		order.append(p.current)
	_check(order == [Weapons.SIDE, Weapons.FISTS, Weapons.GUN, Weapons.SIDE], "SWITCH cycles gun -> sidearm -> fists -> gun (%s)" % [order])
	_check(p.weapon().id == Weapons.SIDEARM and p.weapon().cooldown <= float(sd.equip) + 0.001, "the sidearm in hand after its quick draw")
	var w := p.weapon()
	w.cooldown = 0.0
	var shots := 0
	while w.can_fire() and shots < 50:
		w.on_fire()
		w.cooldown = 0.0
		shots += 1
	_check(shots == 17 and w.ammo == 0 and not w.can_fire(), "seventeen rounds to a magazine (%d)" % shots)
	_check(p.start_reload() and w.reloading, "an empty sidearm reloads")
	for i in 20:
		w.tick(0.1)
	_check(w.ammo == 17 and w.reserve == int(sd.reserve) - 17 and not w.reloading, "a reload takes a spare magazine (%d / %d)" % [w.ammo, w.reserve])
	p.switch_weapon(Weapons.GUN)
	_check(p.gun().ammo == int(Weapons.DEFS.smg.mag), "the gun keeps its own magazine")
	p.await_pick()
	_check(p.awaiting_pick and p.current == Weapons.FISTS and p.next_weapon() == Weapons.FISTS, "before the pick SWITCH stays on the fists")
	p.switch_weapon(Weapons.SIDE)
	p.switch_weapon(Weapons.GUN)
	_check(p.current == Weapons.FISTS and not p.can_draw(Weapons.SIDE), "the sidearm comes with the gun: not before the pick")
	p.set_loadout("sg")
	_check(not p.awaiting_pick and p.current == Weapons.GUN and p.sidearm().ammo == 17 and p.sidearm().reserve == int(sd.reserve),
		"the pick gives the kit back, the sidearm full")
	p.knocked = true
	p.switch_weapon(Weapons.SIDE)
	_check(p.current == Weapons.GUN, "a knocked fighter draws nothing")
	p.knocked = false
	p.switch_weapon(Weapons.SIDE)
	_check(p.current == Weapons.SIDE, "up again, the kit is there")
	p.free()


## The bot draws the sidearm when its gun runs empty with the enemy close (not far off), goes back
## to the gun when the sidearm is empty or the enemy is past SIDEARM_KEEP_M, and holds the fists
## only when both are dry.
func _test_bot_sidearm() -> void:
	var b := Bot.new()
	add_child(b)
	b.process_mode = Node.PROCESS_MODE_DISABLED
	b.set_loadout("ar")
	b.gun().ammo = 0
	b._choose_arm(Bot.SIDEARM_DRAW_M + 4.0)
	var far_keeps := b.current == Weapons.GUN
	b._choose_arm(Bot.SIDEARM_DRAW_M - 2.0)
	_check(far_keeps and b.current == Weapons.SIDE, "the bot draws the sidearm on an empty magazine up close, not far off")
	b._choose_arm(Bot.SIDEARM_DRAW_M)
	_check(b.current == Weapons.SIDE, "and keeps it while the enemy stays close")
	b._choose_arm(Bot.SIDEARM_KEEP_M + 1.0)
	_check(b.current == Weapons.GUN, "back to the gun once the enemy is far")
	b.switch_weapon(Weapons.SIDE)
	b.sidearm().ammo = 0
	b._choose_arm(3.0)
	_check(b.current == Weapons.GUN, "back to the gun when the sidearm is empty")
	b._choose_arm(3.0)
	_check(b.current == Weapons.GUN, "an empty sidearm is not drawn again")
	# The sidearm's magazine emptied and its reload begun (the end-of-frame reload): still back to
	# the gun while it has rounds, not a reload of the sidearm in the open.
	b.sidearm().ammo = 5
	b.switch_weapon(Weapons.SIDE)
	b.sidearm().ammo = 0
	var side_reloads := b.sidearm().start_reload()
	b._choose_arm(3.0)
	_check(side_reloads and b.current == Weapons.GUN and not b.sidearm().reloading,
		"an emptied sidearm whose reload has begun: back to the gun all the same")
	# _arm_up (every path of _think): off a fight in sight (the zone run, a team errand, a chase)
	# the sidearm goes away for the gun; in one, _choose_arm.
	b.sidearm().ammo = 5
	b.switch_weapon(Weapons.SIDE)
	b.state = Bot.S.CHASE
	b.see_target = false
	b._arm_up()
	_check(b.current == Weapons.GUN, "off the fight the sidearm goes away for the gun")
	var foe := Bot.new()
	add_child(foe)
	foe.process_mode = Node.PROCESS_MODE_DISABLED
	foe.global_position = b.global_position + Vector3(3.0, 0.0, 0.0)
	b.target = foe
	b.state = Bot.S.ENGAGE
	b.see_target = true
	b._arm_up()
	_check(b.current == Weapons.SIDE, "in a fight up close with the gun empty, the sidearm")
	b.sidearm().ammo = 0
	b._arm_up()
	_check(b.current == Weapons.GUN, "its magazine emptied in that fight: the gun again, before any reload")
	b.target = null
	foe.free()
	b.gun().reserve = 0
	b.sidearm().reserve = 0
	b._choose_arm(3.0)
	_check(b.current == Weapons.FISTS, "the fists only when both are dry")
	b.free()


## Online, the other phone's hits are capped by this round's gun and the fists, and by the sidearm
## only while its states have the sidearm in hand (or had it within HELD_GRACE_MS: a hit may come
## before the state that says the hand changed): a shotgun round's pellet cap is not loosened while
## the shotgun is held. The state carries the kit index and the copy shows the sidearm in hand.
func _test_sidearm_caps() -> void:
	var a: Node3D = load("res://scripts/arena.gd").new()
	var r := RemoteFighter.new()
	r.process_mode = Node.PROCESS_MODE_DISABLED
	add_child(r)
	r.set_loadout("sg")
	a.set("bot", r)
	a.set("picked_weapon", "sg")
	var sd: Dictionary = Weapons.DEFS[Weapons.SIDEARM]
	var gun_head := Weapons.hit_cap([Weapons.DEFS.sg, Weapons.DEFS.fists], "head") * 1.02
	_near(a.call("_max_remote_hit", "head"), gun_head, "the shotgun held: one pellet or a punch to the head at most, as before")
	var st := PackedFloat32Array([0, 1, 0, 0, 0, 0, 8, Weapons.SIDE, 200, 1])
	r.apply_state(st)
	var side_head := float(sd.damage) * float(sd.head_mult) * 1.02
	_check(r.current == Weapons.SIDE and r.weapon().id == Weapons.SIDEARM, "the other phone's sidearm is in its copy's hand")
	_near(a.call("_max_remote_hit", "head"), maxf(gun_head, side_head), "the sidearm held: its head shot passes")
	var rate_side := Weapons.hit_rate([Weapons.DEFS.sg, Weapons.DEFS.fists, sd])
	_check(rate_side.x >= 1.5 / float(sd.interval), "hit reports as fast as the sidearm fires pass")
	st[7] = Weapons.GUN
	r.apply_state(st)
	_check(r.current == Weapons.GUN and r.held_recently(Weapons.SIDE), "back on the gun, the sidearm counts a moment longer")
	r._held_ms[Weapons.SIDE] = Time.get_ticks_msec() - RemoteFighter.HELD_GRACE_MS - 10
	_near(a.call("_max_remote_hit", "head"), gun_head, "the gun held again: the gun's cap, not loosened")
	st[7] = 7.0
	r.apply_state(st)
	_check(r.current == Weapons.SIDE, "an index past the kit is clamped to it")
	var b := Bot.new()
	b.set_loadout("ar")
	_check(b.net_arms().size() == 2, "a fighter with the gun out: the gun and the fists bound its hits")
	b.current = Weapons.SIDE
	_check(b.net_arms().size() == 3 and Weapons.hit_cap(b.net_arms(), "head") == Weapons.hit_cap([Weapons.DEFS.ar], "head"),
		"the sidearm out adds its numbers, never above the rifle's")
	b.free()
	r.free()
	a.free()


func _test_hud_layout() -> void:
	var lay := HudLayout.resolve({"fire_r": {"x": 2.0, "y": -1.0, "s": 9.0, "o": 3.0}, "jump": {"o": 0.12},
		"crouch": {"o": 0.0}, "scope": {"x": "left", "a": "up"}, "bogus": {}})
	_check(lay.has("fire_r") and not lay.has("bogus"), "layout keeps only known widgets")
	_check(lay.fire_r.x == 0.98 and lay.fire_r.y == 0.04, "layout clamps position")
	_check(is_equal_approx(lay.fire_r.s, HudLayout.size_range("fire_r").y), "layout clamps size")
	var big := HudLayout.resolve({"fire_r": {"s": 0.5}, "jump": {"s": 0.3}, "weapons": {"s": 0.2}})
	_check(is_equal_approx(big.fire_r.s, 0.45) and is_equal_approx(big.jump.s, 0.3) and is_equal_approx(big.weapons.s, 0.2),
		"sizes saved with the older (bigger) defaults stay as the player made them")
	_check(lay.fire_r.o == 1.0 and is_equal_approx(lay.jump.o, 0.12), "layout clamps opacity to 10..100 %")
	_check(lay.crouch.o == HudLayout.DEFAULTS.crouch.o, "an invisible (0 %) control falls back to the default opacity")
	_check(lay.scope.x == HudLayout.DEFAULTS.scope.x and lay.scope.a == HudLayout.DEFAULTS.scope.a, "wrongly typed values are ignored")
	var back := HudLayout.resolve(HudLayout.to_save(lay))
	_check(int(HudLayout.to_save(lay)._v) == HudLayout.VERSION and is_equal_approx(back.jump.o, lay.jump.o)
		and is_equal_approx(back.fire_r.x, lay.fire_r.x), "saved layout loads back the same")
	var saved := Game.hud_layout
	Game.hud_layout = {"fire_r": {"x": 0.3}}
	_check(HudLayout.current().fire_r.x == HudLayout.DEFAULTS.fire_r.x, "a layout from an older HUD version is ignored")
	Game.hud_layout = {"_v": [], "fire_r": {"x": 0.3}}
	_check(HudLayout.current().fire_r.x == HudLayout.DEFAULTS.fire_r.x, "a layout with a wrongly typed version is ignored")
	Game.hud_layout = saved
	var def := HudLayout.resolve({})
	var phone := Vector2(2400, 1080)
	for vs: Vector2 in [Vector2(1280, 720), phone, Vector2(1560, 720)]:
		var screen := Rect2(Vector2.ZERO, vs)
		var off_screen := PackedStringArray()
		var drift := PackedStringArray()
		var unanchored := PackedStringArray()
		for id: String in HudLayout.DEFAULTS:
			var w: Dictionary = def[id]
			var c := HudLayout.center(w, vs)
			var moved := w.duplicate()
			HudLayout.place(moved, c, vs)
			if not HudLayout.center(moved, vs).is_equal_approx(c):
				drift.append(id)
			if id != "joystick" and not screen.encloses(HudLayout.hit_rect(id, w, vs)):
				off_screen.append(id)
			if w.a != "c" and id != "joystick":
				# Anchored widgets keep their distance to their edge, in screen heights.
				var ref := HudLayout.center(w, phone)
				var edge := c.x if w.a == "l" else vs.x - c.x
				var ref_edge := ref.x if w.a == "l" else phone.x - ref.x
				if absf(edge / vs.y - ref_edge / phone.y) > 0.002:
					unanchored.append(id)
		_check(off_screen.is_empty(), "default widgets fit on a %s screen %s" % [vs, off_screen])
		_check(drift.is_empty(), "place() then center() gives the same spot on %s %s" % [vs, drift])
		_check(unanchored.is_empty(), "edge-anchored widgets keep their edge distance on %s %s" % [vs, unanchored])
		var main := HudLayout.weapon_main(def.weapons, vs)
		var slots := HudLayout.weapon_slots(def.weapons, vs)
		_check(slots.size() == 3 and slots[0].end.x < slots[1].position.x and slots[1].end.x < slots[2].position.x,
			"three non-overlapping weapon slots on %s" % vs)
		_check(main.end.y <= slots[0].position.y and screen.encloses(main.merge(slots[2])), "weapon panel: main slot above the small ones, on screen (%s)" % vs)
	_check(HudLayout.center(def.fire_r, Vector2(1560, 720)).x > 1200.0, "layout scales to wide (19.5:9) screens")
	# The settings pictures' callouts (SettingsPanel.SPOTS, measured on a 1280x720 picture) ring the
	# default HUD's buttons.
	var pic := Vector2(1280, 720)
	var off_spot := PackedStringArray()
	for id: String in ["fire_r", "fire_l", "scope", "freelook", "reload", "swap", "sprint", "joystick"]:
		var c := HudLayout.center(def[id], pic) / pic
		var sp: Dictionary = SettingsPanel.SPOTS[id]
		if absf(c.x - float(sp.x)) > 0.004 or absf(c.y - float(sp.y)) > 0.004 or absf(HudLayout.radius(def[id], pic) / pic.y - float(sp.r)) > 0.004:
			off_spot.append(id)
	_check(off_spot.is_empty(), "the settings pictures' callouts sit on the default HUD's buttons %s" % off_spot)


## Round 9's HUD look: the weapon panel as wide as the reference's and in the corner (a saved
## layout with the panel at its earlier default place follows), CHANGE GUN an icon button of its
## own with a full touch area (beside the panel in a layout saved before), the feed's verbs in
## sentence case.
func _test_hud_look() -> void:
	var def := HudLayout.resolve({})
	var pic := Vector2(1280, 720)
	var main := HudLayout.weapon_main(def.weapons, pic)
	_check(absf(main.size.x / pic.x - 0.19) < 0.004 and pic.x - main.end.x < 4.0 and absf(main.get_center().x / pic.x - 0.91) <= 0.01,
		"the weapon panel is 0.19 of a 16:9 frame wide, in the corner (centre x %.3f)" % (main.get_center().x / pic.x))
	var old := HudLayout.resolve({"weapons": {"x": 0.9184, "y": 0.1535, "s": 0.13, "o": 0.5, "a": "r"}})
	_check(old.weapons.x == HudLayout.DEFAULTS.weapons.x and is_equal_approx(old.weapons.s, 0.13) and is_equal_approx(old.weapons.o, 0.5),
		"a saved weapon panel at its earlier default place follows the new one, keeping its size")
	var kept := HudLayout.resolve({"weapons": {"x": 0.7, "y": 0.3, "a": "r"}})
	_check(is_equal_approx(kept.weapons.x, 0.7) and is_equal_approx(kept.weapons.y, 0.3), "a weapon panel the player moved stays where it was put")
	# CHANGE GUN: a button of its own (the target dummy only), a small disc left of the weapon panel
	# at the default layout (clear of it, level with the main slot: the place the reference gives
	# its training hall's own small icon), a full touch target; a layout saved before it was a
	# widget has it beside that layout's panel, a layout that has its place keeps it. (No default
	# touch areas overlap: _test_hud_touch_areas covers it with the others.)
	var rw: Dictionary = def.repick
	for vs: Vector2 in [Vector2(1280, 800), pic, Vector2(1560, 720), Vector2(1760, 720), Vector2(2400, 1080)]:
		var c := HudLayout.center(rw, vs)
		var row := HudLayout.weapon_slots(def.weapons, vs)
		var slot1 := HudLayout.weapon_main(def.weapons, vs)
		var reach := HudLayout.touch_radius(rw, vs) * 1.15
		var left_edge := minf(slot1.position.x, row[0].position.x)
		_check(HudLayout.kind("repick") == "button" and "repick" in HudLayout.ORDER and "repick" in HUD.BUTTONS
			and c.x + reach < left_edge - 4.0 and c.y > slot1.position.y and c.y < slot1.end.y + 0.012 * vs.y
			and left_edge - c.x < 0.15 * HudLayout.unit(vs) and reach * 2.0 >= UI.TOUCH_MIN
			and HudLayout.radius(rw, vs) * 2.0 < 0.07 * HudLayout.unit(vs) + 0.5,
			"CHANGE GUN: a small button left of the weapon panel, a full touch target (%d px) on %s" % [roundi(reach * 2.0), vs])
	_check(absf(HudLayout.center(rw, pic).x / pic.x - 0.732) < 0.01 and absf(HudLayout.center(rw, pic).y / pic.y - 0.145) < 0.01,
		"CHANGE GUN sits at the frame's (0.732, 0.145) on 16:9 (%s)" % [HudLayout.center(rw, pic) / pic])
	var moved_panels := [{"x": 0.09, "y": 0.5, "a": "l"}, {"x": 0.5, "y": 0.6, "a": "c"}, {"x": 0.7, "y": 0.3, "a": "r"},
		{"x": 0.9224, "y": 0.1535, "s": 0.2, "a": "r"}, {"x": 0.98, "y": 0.04, "s": 0.15, "a": "r"}, {"x": 0.3, "y": 0.96, "s": 0.2, "a": "l"}]
	var beside := true
	for mp: Dictionary in moved_panels:
		var lay := HudLayout.resolve({"weapons": mp})
		for vs: Vector2 in [pic, Vector2(1560, 720)]:
			var c := HudLayout.center(lay.repick, vs)
			var reach := HudLayout.touch_radius(lay.repick, vs) * 1.15
			var row := HudLayout.weapon_slots(lay.weapons, vs)
			var panel := HudLayout.weapon_main(lay.weapons, vs).merge(row[2]).grow(4)
			var near := Vector2(clampf(c.x, panel.position.x, panel.end.x), clampf(c.y, panel.position.y, panel.end.y))
			var level := c.y > panel.position.y and c.y < panel.end.y          # (beside it, not above or under)
			var left_end := String(mp.a) == "l" and float(mp.x) < 0.2
			if near.distance_to(c) < reach or near.distance_to(c) > 1.3 * float(lay.weapons.s) * HudLayout.unit(vs) or not level \
					or (c.x > panel.end.x) != left_end or not Rect2(Vector2.ZERO, vs).has_point(c):
				beside = false
	_check(beside, "a layout saved before CHANGE GUN was a widget has it beside its weapon panel (clear of it, within 1.3 slot heights)")
	var own := HudLayout.resolve({"weapons": {"x": 0.09, "y": 0.5, "a": "l"}, "repick": {"x": 0.5, "y": 0.5, "s": 0.065, "o": 0.9, "a": "c"}})
	_check(is_equal_approx(own.repick.x, 0.5) and is_equal_approx(own.repick.y, 0.5) and own.repick.a == "c"
		and HudLayout.resolve(HudLayout.to_save(own)).repick.x == own.repick.x, "a CHANGE GUN the player placed stays where it was put")
	_check(not HUD.button_enabled("repick") and String(HudLayout.LABELS.repick) == "CHANGE GUN",
		"CHANGE GUN is no part of a match's HUD (the settings' HUD picture leaves it out); the editor names it")
	_check(HUD.feed_verb("", false) == "Eliminated" and HUD.feed_verb("", true) == "Headshot" and HUD.feed_verb("KNOCKED", false) == "Knocked",
		"the kill feed's verbs are drawn in sentence case")
	_check(ResourceLoader.exists(HudDraw.ICON_DIR + "v_change_gun.png") and HudDraw.tex("v_change_gun") != null, "CHANGE GUN has its own glyph")


## The default HUD's touch areas never overlap (as HUD._widget_at tests them: round buttons to
## 1.15 x their touch radius, the weapon panel's slots grown 4 px), only the gear on the panel's
## corner on purpose, and keep clear of the score bar, from 16:10 to 22:9; a saved layout with PRONE
## at its old place takes the new one; a camera cutout moves the edge-anchored widgets in.
func _test_hud_touch_areas() -> void:
	var def := HudLayout.resolve({})
	for vs: Vector2 in [Vector2(1280, 800), Vector2(1280, 720), Vector2(1440, 720), Vector2(1560, 720), Vector2(1600, 720), Vector2(1760, 720)]:
		var u := HudLayout.unit(vs)
		var areas := {}          # id -> [circles as Vector3(x, y, r)] or [Rect2]
		for id: String in HudLayout.DEFAULTS:
			var w: Dictionary = def[id]
			match HudLayout.kind(id):
				"button":
					var c := HudLayout.center(w, vs)
					areas[id] = [Vector3(c.x, c.y, HudLayout.touch_radius(w, vs) * 1.15)]
				"panel":
					var slots := HudLayout.weapon_slots(w, vs)
					areas[id] = [HudLayout.weapon_main(w, vs).grow(4), slots[0].grow(4), slots[1].grow(4), slots[2].grow(4)]
				"square":
					areas[id] = [HudLayout.minimap_rect(w, vs)]
		var score := Rect2(Vector2(vs.x * 0.5 - 0.33 * u, 0.0), Vector2(0.66 * u, 0.09 * u))
		var overlaps := PackedStringArray()
		var ids := areas.keys()
		for i in ids.size():
			for j in range(i + 1, ids.size()):
				if [ids[i], ids[j]] in [["settings", "weapons"], ["weapons", "settings"]]:
					continue
				if _areas_meet(areas[ids[i]], areas[ids[j]]):
					overlaps.append("%s+%s" % [ids[i], ids[j]])
			if HudLayout.kind(ids[i]) == "button" and _areas_meet(areas[ids[i]], [score]):
				overlaps.append("%s+score bar" % ids[i])
		_check(overlaps.is_empty(), "no two default touch areas overlap on %s %s" % [vs, overlaps])
	var old := HudLayout.resolve({"prone": {"x": 0.673, "y": 0.073, "s": 0.12, "o": 0.5, "a": "c"}, "jump": {"x": 0.5, "y": 0.5, "a": "c"}})
	_check(old.prone.x == HudLayout.DEFAULTS.prone.x and old.prone.a == "r" and is_equal_approx(old.prone.s, 0.12)
		and is_equal_approx(old.prone.o, 0.5) and old.jump.x == 0.5, "a saved PRONE at its old place moves to the new one, keeping its size")
	HudLayout.inset = Vector2(64, 0)
	var vs := Vector2(1560, 720)
	var shifted := HudLayout.center(def.medkit, vs).x - 64.0      # (a left-anchored widget)
	HudLayout.inset = Vector2.ZERO
	var plain := HudLayout.center(def.medkit, vs).x
	HudLayout.inset = Vector2(64, 30)
	var inside := true
	for id: String in HudLayout.DEFAULTS:
		var r := HudLayout.hit_rect(id, def[id], vs)
		var moved: Dictionary = def[id].duplicate()
		HudLayout.place(moved, HudLayout.center(def[id], vs), vs)
		inside = inside and r.position.x >= 64.0 and r.end.x <= vs.x - 30.0 and HudLayout.center(moved, vs).is_equal_approx(HudLayout.center(def[id], vs))
	HudLayout.inset = Vector2.ZERO
	_check(is_equal_approx(shifted, plain) and inside, "a camera cutout moves the edge-anchored widgets in by its width, nothing stays under it")


## The network layer's buttons (HudNet): SPEAKER, MIC, QUICK CHAT and MARKER are layout widgets the
## HUD editor lists after the HUD's own (HudLayout.NET); every one is drawn at its widget's size (TALK,
## CHAT and MUTE at SPEAKER's) with a full touch area; where a custom layout put one of the HUD's own
## buttons under one of them, the nearer centre takes the tap.
func _test_hud_net_buttons() -> void:
	var listed := true
	for id: String in HudLayout.NET:
		listed = listed and HudLayout.DEFAULTS.has(id) and not id in HudLayout.ORDER and HudLayout.LABELS.has(id) and HudLayout.kind(id) == "button"
	_check(listed and HudLayout.NET.size() == 4, "the network layer's four placed buttons are layout widgets with a name, listed after the HUD's own")
	var hud := HUD.new()
	add_child(hud)
	var vs := hud.size
	var lay := HudLayout.resolve({})
	hud.layout = lay
	var net := HudNet.attach(hud, true, true)            # (the editor's preview: every button, no service)
	var c := net.button_centers()
	var sized := c.size() >= 6
	for id: String in c:
		var w: Dictionary = lay[id] if lay.has(id) else lay.speaker
		sized = sized and is_equal_approx(net._radius(id), HudLayout.radius(w, vs)) and net.reach(id) * 2.0 >= UI.TOUCH_MIN \
			and net.button_at(c[id] + Vector2(net.reach(id) - 1.0, 0)) == id
	_check(sized and is_equal_approx(net._radius("chat"), net._radius("speaker")) and net.get_index() < hud.panels.get_index(),
		"the network layer's buttons are drawn at their layout size with a full touch area, under the weapon pick (%s)" % str(c.keys()))
	lay.speaker.s = 0.1
	lay.speaker.o = 0.5
	_check(is_equal_approx(net._radius("speaker"), 0.05 * HudLayout.unit(vs)) and is_equal_approx(net._radius("mute"), net._radius("speaker"))
		and is_equal_approx(net._opacity("chat"), 0.5) and is_equal_approx(net._opacity("marker"), float(lay.marker.o)),
		"a size and an opacity set in the HUD editor are the button's (CHAT and MUTE follow SPEAKER)")
	# A custom layout with PRONE 23 px beside MARKER (the audit's case): each centre keeps its taps.
	var me := Player.new()
	hud.player = me
	var mc: Vector2 = c.marker
	HudLayout.place(lay.prone, mc + Vector2(23, 0), vs)
	var pc := HudLayout.center(lay.prone, vs)
	_check(net.button_at(pc) == "marker" and net.takes(pc) == "" and hud._widget_at(pc, vs) == "prone" and net.takes(mc) == "marker"
		and net.takes(mc - Vector2(20, 0)) == "marker",
		"a HUD button under a network button: the nearer centre takes the tap (at PRONE %s, at MARKER %s)" % [net.takes(pc), net.takes(mc)])
	hud.match_over = true
	_check(net.takes(pc) == "marker", "with the HUD's controls off the network button keeps its whole circle")
	hud.player = null
	me.free()
	hud.free()
	# An offline match (TRAINING against a bot): the layer shows nothing, no ping chip either.
	var off_hud := HUD.new()
	add_child(off_hud)
	off_hud.layout = HudLayout.resolve({})
	var off := HudNet.attach(off_hud, false)
	_check(not off.ping_shown() and off.ping_ms() == -1 and off.button_centers().is_empty() and off.link_tag() == "",
		"an offline match shows no ping and no network buttons")
	off_hud.free()


## The reference's close-up notes (round 10): a layout saved by 1.10.x or by 1.11.0 loads with every
## widget where and as big as it was saved (only a widget still at an old default place that
## HudLayout.MOVED lists follows its new default, keeping its size and opacity); RELOAD and SWITCH,
## on by default, keep 1.11.0's places up and left of SCOPE (the reference's place for its quick
## buttons, which it ships off, lies where aim drags start: they act on touch-down) at the reference's
## size; the small utility buttons drawn about 41 px at 720 with a full touch area; the weapon panel's
## magazine bar; FIRE grows while held (eased, back on release) while its touch area stays as it was.
func _test_hud_close_up() -> void:
	# [x, y, s, o, a] of every widget as 1.10.2 saved it untouched (its defaults) ...
	var v1102 := {"joystick": [0.135, 0.75, 0.23, 0.8, "l"], "fire_r": [0.8624, 0.687, 0.17, 0.9, "r"],
		"fire_l": [0.044, 0.64, 0.13, 0.85, "l"], "scope": [0.964, 0.53, 0.104, 0.85, "r"], "freelook": [0.964, 0.4, 0.09, 0.85, "r"],
		"wall": [0.7904, 0.757, 0.098, 0.85, "r"], "jump": [0.964, 0.7, 0.115, 0.85, "r"], "crouch": [0.964, 0.9, 0.115, 0.85, "r"],
		"prone": [0.8952, 0.9, 0.115, 0.85, "r"], "sprint": [0.136, 0.49, 0.115, 0.85, "l"], "medkit": [0.1832, 0.897, 0.104, 0.85, "l"],
		"grenade": [0.7408, 0.9, 0.1, 0.85, "r"], "reload": [0.9, 0.47, 0.09, 0.85, "r"], "swap": [0.848, 0.47, 0.09, 0.85, "r"],
		"settings": [0.148, 0.04, 0.06, 0.9, "l"], "weapons": [0.9184, 0.1535, 0.108, 0.95, "r"], "minimap": [0.0625, 0.137, 0.27, 0.95, "l"],
		"speaker": [0.148, 0.125, 0.066, 0.9, "l"], "mic": [0.148, 0.21, 0.066, 0.9, "l"], "quickchat": [0.61, 0.355, 0.055, 0.9, "c"],
		"marker": [0.66, 0.354, 0.06, 0.9, "c"]}
	# ... as 1.11.0 saved it (the panel at its new place, CHANGE GUN a widget), and a player's own 1.11.0
	# layout (moved, and sized to the ends of what the editor allowed then).
	var v1110 := v1102.duplicate(true)
	v1110.weapons = [0.9224, 0.1535, 0.108, 0.95, "r"]
	v1110.repick = [0.7856, 0.145, 0.065, 0.95, "r"]
	var own := v1110.duplicate(true)
	own.reload = [0.55, 0.62, 0.18, 0.4, "c"]
	own.swap = [0.3, 0.3, 0.045, 0.6, "l"]
	own.speaker = [0.2, 0.3, 0.132, 0.9, "l"]
	own.marker = [0.7, 0.5, 0.03, 0.9, "c"]
	own.settings = [0.97, 0.05, 0.12, 0.9, "r"]
	own.scope = [0.9, 0.3, 0.052, 0.85, "r"]
	var bad := PackedStringArray()
	for saved_as: Array in [["1.10.2", v1102], ["1.11.0", v1110], ["own 1.11.0", own]]:
		var save := {"_v": HudLayout.VERSION}
		var table: Dictionary = saved_as[1]
		for id: String in table:
			var w: Array = table[id]
			save[id] = {"x": w[0], "y": w[1], "s": w[2], "o": w[3], "a": w[4]}
		var got := HudLayout.resolve(save)
		for id: String in table:
			var w: Array = table[id]
			var moved := HudLayout._at_old_default(id, save[id])
			var want_x: float = HudLayout.DEFAULTS[id].x if moved else float(w[0])
			var want_y: float = HudLayout.DEFAULTS[id].y if moved else float(w[1])
			if not (is_equal_approx(float(got[id].x), want_x) and is_equal_approx(float(got[id].y), want_y)
					and is_equal_approx(float(got[id].s), float(w[2])) and is_equal_approx(float(got[id].o), float(w[3]))
					and String(got[id].a) == (String(HudLayout.DEFAULTS[id].a) if moved else String(w[4]))):
				bad.append("%s %s" % [saved_as[0], id])
	_check(bad.is_empty(), "saved layouts of 1.10.2 and 1.11.0 load where and as big as they were saved %s" % bad)
	var def := HudLayout.resolve({})
	var pic := Vector2(1280, 720)
	var quick_ok := true
	for q: Array in [["reload", 0.875], ["swap", 0.81]]:
		var c := HudLayout.center(def[q[0]], pic) / pic
		quick_ok = (quick_ok and absf(c.x - float(q[1])) < 0.005 and absf(c.y - 0.47) < 0.005
			and is_equal_approx(float(def[q[0]].s), 0.086))
	_check(quick_ok, "RELOAD and SWITCH (on by default) keep 1.11.0's places up and left of SCOPE on 16:9, the reference's size")
	# Out of the aim area: wholly in FIRE's column and above it, never between the crosshair and
	# FIRE, where a drag that starts on one of them would swap or reload instead of turning.
	var in_aim := PackedStringArray()
	for sv: Vector2 in [Vector2(1280, 800), pic, Vector2(1560, 720), Vector2(1760, 720), Vector2(2400, 1080)]:
		var fire_at := HudLayout.center(def.fire_r, sv)
		var fire_reach := HudLayout.touch_radius(def.fire_r, sv) * 1.15
		for id: String in ["reload", "swap"]:
			var at := HudLayout.center(def[id], sv)
			var reach := HudLayout.touch_radius(def[id], sv) * 1.15
			if at.x - reach < fire_at.x - fire_reach or at.y + reach > fire_at.y - fire_reach:
				in_aim.append("%s on %s" % [id, sv])
	_check(in_aim.is_empty(), "RELOAD and SWITCH sit in FIRE's column above it, out of the aim area %s" % in_aim)
	var small_ok := PackedStringArray()
	for id: String in ["settings", "speaker", "mic", "quickchat", "repick"]:
		var d := HudLayout.radius(def[id], pic) * 2.0
		if d > 42.0 or d < 38.0 or HudLayout.touch_radius(def[id], pic) * 1.15 * 2.0 < UI.TOUCH_MIN:
			small_ok.append("%s %.1f" % [id, d])
	_check(small_ok.is_empty(), "the small utility buttons are drawn about 41 px at 720, each a full touch target %s" % small_ok)
	var b1: Dictionary = HUD.ammo_bar(30, 30)
	var b2: Dictionary = HUD.ammo_bar(18, 42)
	var b3: Dictionary = HUD.ammo_bar(16, 30)
	var b4: Dictionary = HUD.ammo_bar(0, 30)
	_check(is_equal_approx(float(b1.frac), 1.0) and not bool(b1.low) and bool(b2.low) and absf(float(b2.frac) - 18.0 / 42.0) < 0.001
		and not bool(b3.low) and bool(b4.low) and float(b4.frac) == 0.0 and float(HUD.ammo_bar(3, 0).frac) == 0.0,
		"the magazine bar: what is left of the magazine, orange from half a magazine down")
	# The two-tone disc: the inner disc darker than the band, as dark as the fill on average.
	var tone_ok := true
	for alpha: float in [HudDraw.BTN_BG.a * 0.85, HudDraw.SMALL_BG.a * 0.9, HudDraw.BTN_BG_PRESSED.a, 0.2, 0.95]:
		var t := HudDraw.two_tone_alphas(alpha)
		var inner := 1.0 - (1.0 - t.x) * (1.0 - t.y)
		var k := HudDraw.DISC_INNER * HudDraw.DISC_INNER
		tone_ok = tone_ok and inner > t.x + 0.05 and absf(k * inner + (1.0 - k) * t.x - alpha) < 0.002 and t.y >= 0.0
	_check(tone_ok, "the buttons' two-tone disc: the inner %.2f of the radius darker than the band, as dark as the fill on average" % HudDraw.DISC_INNER)
	_check(ResourceLoader.exists(HudDraw.ICON_DIR + "v_scope_on.png") and HudDraw.tex("v_scope_on") != null and "v_scope_on" in HUD.EXTRA_ICONS,
		"SCOPE has its own glyph while aiming (the corner brackets turned into triangles)")
	var hud := HUD.new()
	add_child(hud)
	hud.layout = def
	var vs := hud.size
	var fc := HudLayout.center(def.fire_r, vs)
	var edge := HudLayout.touch_radius(def.fire_r, vs) * 1.1
	hud._held["fire_r"] = true
	hud._process(0.04)
	var half := hud.fire_scale()
	hud._process(0.06)
	var grown := hud.fire_scale()
	var touch_held := hud._widget_at(fc + Vector2(edge, 0), vs) == "fire_r" and hud._widget_at(fc + Vector2(0, edge), vs) == "fire_r"
	hud._held.erase("fire_r")
	hud._process(0.1)
	_check(half > 1.02 and half < HUD.FIRE_GROW - 0.02 and is_equal_approx(grown, HUD.FIRE_GROW) and is_equal_approx(hud.fire_scale(), 1.0)
		and touch_held and hud._widget_at(fc + Vector2(edge, 0), vs) == "fire_r",
		"FIRE grows x%.2f while held (eased in %.2f s, back on release), its touch area unchanged" % [HUD.FIRE_GROW, HUD.FIRE_GROW_S])
	hud.free()


## Whether two lists of touch areas (Vector3 circles x, y, r or Rect2) meet anywhere.
func _areas_meet(a: Array, b: Array) -> bool:
	for p: Variant in a:
		for q: Variant in b:
			if p is Vector3 and q is Vector3:
				if Vector2(p.x, p.y).distance_to(Vector2(q.x, q.y)) < p.z + q.z:
					return true
			elif p is Rect2 and q is Rect2:
				if (p as Rect2).intersects(q as Rect2):
					return true
			else:
				var c: Vector3 = p if p is Vector3 else q
				var r: Rect2 = q if p is Vector3 else p
				var near := Vector2(clampf(c.x, r.position.x, r.end.x), clampf(c.y, r.position.y, r.end.y))
				if near.distance_to(Vector2(c.x, c.y)) < c.z:
					return true
	return false


func _test_guard() -> void:
	var n := SecureNum.new(200.0)
	_near(n.value(), 200.0, "secure number keeps its value")
	n.set_value(n.value() - 37.5)
	_near(n.value(), 162.5, "secure number arithmetic")
	var flags_before := Guard.flags.size()
	n.set("_enc", int(n.get("_enc")) ^ 0x5A5A)
	_near(n.value(), 0.0, "tampered secure number reads as 0")
	_check(Guard.flags.has("memory"), "tampering is flagged")
	Guard.flags.resize(flags_before)
	# Every bit of the stored word counts, the top ones too, and from any value (0 included).
	for start in [200.0, 0.0, -50.0]:
		for bit in [0, 31, 61, 62, 63]:
			var m := SecureNum.new(start)
			m.set("_enc", int(m.get("_enc")) ^ (1 << bit))
			_near(m.value(), 0.0, "secure number %s with bit %d of its word changed reads as 0" % [start, bit])
			_check(Guard.flags.has("memory"), "secure number %s: a change of bit %d is flagged" % [start, bit])
			Guard.flags.resize(flags_before)
	var top := SecureNum.new(1.0e6)
	_near(top.value(), 1.0e6, "the largest secure number keeps its value")
	top.set_value(-1.0e9)
	_near(top.value(), -1.0e6, "a secure number below the range is stored as the lowest")
	_check(Guard.flags.size() == flags_before, "the range's own ends are never flagged")
	top.set_value(NAN)
	_near(top.value(), 0.0, "a NaN is kept as 0 on any CPU")
	_near(SecureNum.new(INF).value(), 1.0e6, "an infinity is kept as the range's end")
	_check(Guard.flags.size() == flags_before, "a NaN or an infinity is never flagged as an edit")
	var data := {"name": "ROOKIE", "xp": 1250, "wins": 3}
	var signed := Guard.sign_dict(data)
	_check(signed.has("_sig"), "profile gets a signature")
	var parsed: Dictionary = JSON.parse_string(JSON.stringify(signed))
	_check(Guard.verify_dict(parsed).ok, "signature survives a JSON round trip (ints become floats)")
	parsed["xp"] = 999999
	_check(not Guard.verify_dict(parsed).ok, "edited profile is rejected")
	_check(not Guard.verify_dict({"name": "OLD", "xp": 99999}).ok, "an unsigned profile is rejected")
	_check(not Guard.verify_dict({"name": "OLD", "_sig": 12345}).ok and not Guard.verify_dict({"_sig": []}).ok,
		"a profile with a malformed signature is rejected")
	_check(GuardCode.speed_window(3.0, 3.0) == 0 and GuardCode.speed_window(3.0, 3.3) == 0, "speed check: a normal clock passes")
	_check(GuardCode.speed_window(3.0, 1.5) == 1 and GuardCode.speed_window(3.0, 6.0) == 1, "speed check: a 2x faster or slower game clock strikes")
	_check(GuardCode.speed_window(3.0, -2.0) == -1 and GuardCode.speed_window(3.0, 0.0) == -1, "speed check: a wall clock set backwards gives no verdict")
	_check(Game.clean_name("  [color=red]hacker[/color]\u0007\u202e") == "COLORREDHACKER", "player names keep only A-Z 0-9 space _ - . (14 max)")
	var saved_profile := Game.profile.duplicate(true)
	Game.profile.merge({"name": "", "bundle": "nope", "matches": -5, "wins": 9, "kills": -1, "xp": -40}, true)
	Game._sanitize_profile()
	_check(Game.profile.name == "ROOKIE" and Game.profile.bundle == "default", "profile: empty name and unknown outfit fall back")
	_check(Game.profile.matches == 0 and Game.profile.wins == 0 and Game.profile.kills == 0 and Game.profile.xp == 0,
		"profile: counts are never negative and wins never exceed matches")
	Game.profile = saved_profile


func _test_signer_digests() -> void:
	var hex := "0123456789abcdef".repeat(4)
	var colons := ":".join(PackedStringArray(Array(range(0, 64, 2)).map(func(i: int) -> String: return hex.substr(i, 2).to_upper())))
	var d := GuardCode.signer_digests(hex)
	_check(d.size() == 1 and d[0].size() == 32 and d[0][0] == 0x01 and d[0][31] == 0xef, "signer file: a hex digest becomes 32 bytes")
	_check(GuardCode.signer_digests(colons + "\n") == d, "signer file: keytool's AB:CD:.. form gives the same bytes")
	var two := GuardCode.signer_digests(hex + "\n\n" + "ab".repeat(32) + "\n")
	_check(two.size() == 2 and two[1][0] == 0xab, "signer file: one accepted certificate per line")
	_check(GuardCode.signer_digests("").is_empty() and GuardCode.signer_digests(hex.left(62)).is_empty(), "signer file: empty or short text is rejected")
	_check(GuardCode.signer_digests(hex + "\n" + hex.left(63) + "z").is_empty(), "signer file: a non-hex line rejects the file")
	_check(Guard._signature_state() == "not android", "signature check only runs on Android")


## The lines of the game's progress markers ("[LoneWolf] ...") and integrity warnings ("[Guard] ...")
## while it is added (OS.add_logger): _test_log_marks.
class MarkLines extends Logger:
	var lines: Array[String] = []

	func _log_message(message: String, _error: bool) -> void:
		if message.contains("[LoneWolf]") or message.contains("[Guard]"):
			lines.append(message.strip_edges())

	func _log_error(_function: String, _file: String, _line: int, code: String, rationale: String, _editor_notify: bool,
			_error_type: int, _script_backtraces: Array[ScriptBacktrace]) -> void:
		if (code + rationale).contains("[Guard]"):
			lines.append((code + rationale).strip_edges())


## The integrity results and the progress markers go to the log only where Guard.logs_marks: in this
## run (a debug build) and in the emulator test's build (the custom feature "qa", which only the
## export preset the CI exports has); a player's release build logs none of them, and a flag counts
## there all the same.
func _test_log_marks() -> void:
	_check(Guard.logs_marks and OS.has_feature("debug"), "log: a debug build (this run) logs the markers and the integrity results")
	var keep_marks: Dictionary = Game._marks.duplicate()
	var flags_before := Guard.flags.size()
	var spot := Control.new()
	add_child(spot)
	var seen := MarkLines.new()
	OS.add_logger(seen)
	Guard.logs_marks = false          # a player's release build
	Game.mark("unit quiet")
	Game.mark_ui("unit_quiet", spot, Vector2(4, 4))
	Guard.flag("unit quiet")
	var quiet := seen.lines.duplicate()
	var quiet_flagged := Guard.flags.has("unit quiet")
	Guard.logs_marks = true
	Game.mark("unit loud")
	Game.mark("unit loud")
	Game.mark_ui("unit_loud", spot, Vector2(4, 4))
	Game.mark_ui("unit_loud", spot, Vector2(4, 4))
	Guard.flag("unit loud")
	Game.mark("unit quiet")
	OS.remove_logger(seen)
	Guard.flags.resize(flags_before)
	Game._marks = keep_marks
	spot.free()
	_check(quiet.is_empty() and quiet_flagged,
		"log: a release build prints no marker, no control's place and no integrity result, and the flag still counts (%s)" % str(quiet))
	var loud := seen.lines
	_check(loud.size() == 5 and loud[0] == "[LoneWolf] unit loud" and loud[1].begins_with("[LoneWolf] ui unit_loud ")
		and loud[2].contains("[Guard] integrity check failed: unit loud") and loud[3] == "[LoneWolf] integrity flag: unit loud",
		"log: a build that logs prints each marker and control once, and the integrity result (%s)" % str(loud))
	_check(loud.size() == 5 and loud[4] == "[LoneWolf] unit quiet", "log: a marker the quiet build left out is printed once the build logs (%s)" % str(loud))
	# only the emulator test's export preset has the feature qa (a player's APK or bundle never)
	var presets := ConfigFile.new()
	var read := presets.load("res://export_presets.cfg") == OK
	var names: Array[String] = []
	var qa: Array[String] = []
	for sec: String in presets.get_sections():
		if sec.begins_with("preset.") and not sec.ends_with(".options"):
			var preset := String(presets.get_value(sec, "name", ""))
			names.append(preset)
			if "qa" in String(presets.get_value(sec, "custom_features", "")).replace(" ", "").split(",", false):
				qa.append(preset)
	_check(read and qa == ["Android-x86_64"] and names.has("Android") and names.has("Android-AAB"),
		"log: of the export presets only the emulator test's Android-x86_64 has the feature qa (%s of %s)" % [qa, names])
	# ... and it is the one the CI exports for that test (when the repository's workflow is there)
	var ci_path := ProjectSettings.globalize_path("res://").path_join("../.github/workflows/lonewolf-arena.yml").simplify_path()
	if FileAccess.file_exists(ci_path):
		var ci := FileAccess.get_file_as_string(ci_path)
		_check(ci.contains("--export-release \"Android-x86_64\" build/LoneWolfArena.apk")
			and ci.contains("emulator_test.sh LoneWolfArena/build/LoneWolfArena.apk"),
			"log: the CI's emulator test installs the APK of the preset with the feature qa")


func _test_settings_sanitize() -> void:
	var saved := Game.settings.duplicate(true)
	Game.settings.sens_reddot = 5000
	Game.settings.sens_general = -40
	Game.settings.difficulty = 9
	Game.settings.graphics = -1
	Game.settings.fps = 7
	Game.settings.last_pick = "railgun"
	Game._sanitize_settings()
	_check(Game.settings.sens_reddot == 200, "edited red-dot sensitivity is clamped to 200")
	_check(Game.settings.sens_general == 0, "edited sensitivity is clamped to 0..200")
	_check(Game.settings.difficulty == 2 and Game.DIFFICULTY_NAMES.size() > Game.settings.difficulty, "difficulty stays a valid index")
	_check(Game.settings.graphics == 0, "graphics level clamped")
	_check(Game.settings.fps == 60, "unknown frame rate falls back to 60")
	_check(Game.settings.last_pick == Weapons.DEFAULT_PICK, "unknown weapon pick falls back to the default")
	Game.settings = saved


## The minimap (HudMinimap.view_xform): turned with the view, a point ahead of the player is drawn
## above it and one to its right to its right, whatever way it faces, and the player sits in the
## middle; north up keeps north up and stops at the map's edge. The setting minimap_turns: TURNS
## WITH VIEW on a new install and for every file from before version 7, NORTH UP kept once chosen,
## a wrong value back to the default; DISPLAY's row sets it.
func _test_minimap() -> void:
	var side := 280.0
	var mr := Rect2(-21, -15, 42, 30)
	var c := Vector2(side, side) * 0.5
	var ok_ahead := true
	var ok_right := true
	var ok_mid := true
	var ok_len := true
	for i in 12:
		var yaw := -PI + TAU * i / 12.0 + 0.1
		var pp := Vector2(3.0 - i, 2.0 + 0.5 * i)
		var fwd := Vector2(-sin(yaw), -cos(yaw))
		var right := Vector2(cos(yaw), -sin(yaw))         # (the camera's right in X/Z)
		var xf := HudMinimap.view_xform(pp, yaw, side, mr, true)
		var me := xf * pp
		var ahead := xf * (pp + fwd * 5.0)
		var to_right := xf * (pp + right * 5.0)
		ok_mid = ok_mid and (xf * mr.get_center()).distance_to(c) < 0.01
		ok_ahead = ok_ahead and ahead.y < me.y - 25.0 and absf(ahead.x - me.x) < 0.01
		ok_right = ok_right and to_right.x > me.x + 25.0 and absf(to_right.y - me.y) < 0.01
		ok_len = ok_len and is_equal_approx((ahead - me).length(), 5.0 * side / HudMinimap.view_m(mr))
		ok_ahead = ok_ahead and HudMinimap.view_dir(xf, fwd).is_equal_approx(Vector2(0, -1))
	_check(ok_mid, "a turned minimap shows the whole map round its centre (round 8)")
	_check(ok_ahead, "turned with the view: a point ahead of the player is drawn straight above it, its arrow points up")
	_check(ok_right, "turned with the view: a point to the player's right is drawn to its right")
	_check(ok_len, "turning keeps the scale (view_m metres edge to edge)")
	# North up: north (-Z) is up whatever way the player faces; the window stops at the map's edge.
	var n_yaw := 1.2
	var n_pp := Vector2(-20, 0)
	var n_xf := HudMinimap.view_xform(n_pp, n_yaw, side, mr, false)
	_check(HudMinimap.view_dir(n_xf, Vector2(0, -1)).is_equal_approx(Vector2(0, -1))
		and (n_xf * Vector2(n_pp.x + 1, n_pp.y)).x > (n_xf * n_pp).x, "north up: north is up and east is right")
	_check((n_xf * mr.position).x > 0.0 and (n_xf * mr.end).x < side and (n_xf * n_pp).x < c.x,
		"north up: the whole map fits and the player near the west edge is drawn left of the middle")
	var n_dir := HudMinimap.view_dir(n_xf, Vector2(-sin(n_yaw), -cos(n_yaw)))
	_check(n_dir.is_equal_approx(Vector2(-sin(n_yaw), -cos(n_yaw))), "north up: the player's arrow turns instead")
	var wr := HudMinimap.view_world_rect(HudMinimap.view_xform(Vector2.ZERO, PI / 4.0, side, mr, true), side)
	_near(wr.size.x, HudMinimap.view_m(mr) * sqrt(2.0), "a turned map at 45 degrees shows the window's diagonal", 0.01)
	# Marks go through the same transform: an enemy ahead is drawn above, facing as drawn.
	var foe := Fighter.new()
	var me_f := Fighter.new()
	add_child(foe)
	add_child(me_f)
	foe.alive = true
	me_f.position = Vector3(2, 0, 3)
	me_f.aim_yaw = 0.7
	foe.aim_yaw = 0.7
	foe.position = me_f.position + Vector3(-sin(0.7), 0, -cos(0.7)) * 6.0
	var xf2 := HudMinimap.view_xform(Vector2(2, 3), 0.7, side, mr, true)
	var marks := HudMinimap.enemy_marks([foe, me_f], me_f, null, {foe: true}, xf2)
	var me2 := xf2 * Vector2(2, 3)
	_check(marks.size() == 1 and (marks[0].pos as Vector2).y < me2.y - 30.0 and absf((marks[0].pos as Vector2).x - me2.x) < 0.01
		and (marks[0].dir as Vector2).is_equal_approx(Vector2(0, -1)), "an enemy ahead, facing the same way, is drawn above the player pointing up")
	foe.free()
	me_f.free()
	# The setting.
	var saved := Game.settings.duplicate(true)
	var d: Dictionary = Game.DEFAULT_SETTINGS
	_check(d.minimap_turns == true and "minimap_turns" in Game.BOOL_SETTINGS, "a new install's minimap turns with the view")
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings(JSON.parse_string(JSON.stringify({"settings_version": 6, "vol_sfx": 40})))
	_check(Game.settings.minimap_turns == true and Game.settings.vol_sfx == 40 and HudMinimap.turns(), "a version 6 file gets the turning minimap")
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings({"settings_version": 6, "minimap_turns": false})
	_check(Game.settings.minimap_turns == true, "before version 7 the minimap was never a choice: a stray value there gives way to the default")
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings(JSON.parse_string(JSON.stringify({"settings_version": 7, "minimap_turns": false})))
	_check(Game.settings.minimap_turns == false and not HudMinimap.turns(), "NORTH UP chosen is kept")
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings({"settings_version": 7, "minimap_turns": "north"})
	_check(Game.settings.minimap_turns == true, "a minimap value that is not true or false falls back to the default")
	_check(SettingsPanel.MINIMAP_NAMES == ["TURNS WITH VIEW", "NORTH UP"] and SettingsPanel.MINIMAP_NOTES.size() == 2,
		"DISPLAY's MINIMAP row: TURNS WITH VIEW, NORTH UP")
	var at := Game.autotest
	Game.autotest = "unit"
	Game.settings = d.duplicate(true)
	Game.settings.merge(Game.FIXED_SETTINGS, true)
	var panel := SettingsPanel.new()
	add_child(panel)
	panel._show_tab(0)
	var seg := panel.find_child("Toggle_minimap_turns", true, false) as Control
	_check(seg != null and (seg.get_child(0) as Button).button_pressed, "DISPLAY shows the MINIMAP row, TURNS WITH VIEW lit")
	if seg:
		(seg.get_child(1) as Button).pressed.emit()
	_check(Game.settings.minimap_turns == false, "NORTH UP in DISPLAY sets the minimap north up")
	panel.free()
	Game.autotest = at
	Game.settings = saved


## The settings of version 6, the reference's set: what is gone (FPS counter, crosshair colour and
## size, fire-button drag, master volume), the vibration rows, the reference's defaults (joystick
## DYNAMIC, free look button off) beside the owner's (LEFT FIRE always, RELOAD and SWITCH on),
## ranges, on/off values and the migration of older files.
func _test_settings_v6() -> void:
	var saved := Game.settings.duplicate(true)
	var d: Dictionary = Game.DEFAULT_SETTINGS
	_check(Game.SETTINGS_VERSION == 12 and d.settings_version == 12, "settings version 12 (version 8: LEFT FIRE while aiming, tests/hud_feedback_unit.gd; version 9: the reference's sensitivity scale; version 10: PAID CHALLENGE INVITES, tests/server_unit.gd; version 11: HIT FEEDBACK; version 12: its settings gone, one fixed look, tests/hit_feedback_unit.gd)")
	_check(d.mode == "training" and d.graphics_auto == true and d.graphics == 1 and d.fps == 60 and d.sens_general == 65
		and d.sens_reddot == 85 and d.sens_2x == 65 and d.sens_sniper == 75 and d.sens_freelook == 65 and d.difficulty == 1
		and d.vol_sfx == 90 and d.vol_music == 45 and d.vol_voice == 80 and d.last_pick == "ar", "the settings kept keep their defaults")
	_check(d.dynamic_joystick == true and d.freelook_button == false, "the reference's defaults: the joystick follows the thumb, no free look button")
	_check(d.left_fire == 1 and d.reload_button == true and d.switch_button == true, "LEFT FIRE while aiming (v8, the reference's), the owner's RELOAD and SWITCH on")
	_check(d.vibrate_footsteps == true and d.vibrate_damage == false and d.vibrate_shooting == false and d.vibration == true,
		"vibration as the reference's rows: enemy footsteps on, taking damage and shooting off, out of a match on")
	for k in ["show_fps", "crosshair_color", "crosshair_size", "sens_fire", "vol_master"]:
		_check(not d.has(k) and not Game.SETTING_RANGES.has(k) and not (k in Game.BOOL_SETTINGS), "%s is no longer a setting" % k)
	_check(Game.FIXED_SETTINGS.show_fps == false and Game.FIXED_SETTINGS.sens_fire == 100 and not Game.FIXED_SETTINGS.has("damage_numbers")
		and not Game.FIXED_SETTINGS.has("dynamic_crosshair") and d.damage_numbers == true and d.dynamic_crosshair == true,
		"no FPS counter, FIRE drags at the view's own sensitivity: fixed; damage numbers and the dynamic crosshair are settings (v8, on)")
	_check(Game.crosshair_color() == Color.WHITE and is_equal_approx(Game.crosshair_scale(), Game.CROSSHAIR_SCALE),
		"the crosshair is white at its standard size")
	_near(Game.CROSSHAIR_SCALE, lerpf(0.75, 1.35, 0.5), "the crosshair keeps the size the HUD drew before")
	_check(Game.VIBRATE_KEYS.values().all(func(k: String) -> bool: return d.has(k) and k in Game.BOOL_SETTINGS),
		"every kind of buzz has its on/off setting")
	# What each kind of buzz needs.
	Game.settings = d.duplicate(true)
	_check(Game.vibration_on("footsteps") and not Game.vibration_on("damage") and not Game.vibration_on("shooting")
		and Game.vibration_on("lobby") and not Game.vibration_on("nope"), "a new install buzzes for footsteps and in the lobby only")
	Game.settings.merge({"vibrate_damage": true, "vibrate_footsteps": false}, true)
	_check(Game.vibration_on("damage") and not Game.vibration_on("footsteps"), "each row turns its own buzz on and off")
	# Ranges and on/off values.
	Game.settings = d.duplicate(true)
	Game.settings.merge({"sens_freelook": -3, "sens_2x": 900, "vibrate_damage": "yes", "vibration": 0, "graphics_auto": [],
		"dynamic_joystick": false, "mode": "battle", "vol_sfx": 140}, true)
	Game._sanitize_settings()
	var s := Game.settings
	_check(s.sens_freelook == 0 and s.sens_2x == 200 and s.vol_sfx == 100, "free look and 2x stay in 0..200, a volume in 0..100")
	_check(s.vibrate_damage == false and s.vibration == true and s.graphics_auto == true and s.dynamic_joystick == false,
		"an on/off setting that is not true or false falls back to its default; a real one is kept")
	_check(s.mode == "training", "an unknown mode falls back to TRAINING GROUND")
	s.mode = 7
	Game._sanitize_settings()
	_check(s.mode == "training", "a mode must be a mode's name")
	# A version 4 file (through JSON, as saved): the values that were fixed then have no say, a
	# picked graphics level keeps AUTO off. Its sensitivities were numbers of the old scale: they
	# start again on version 9's defaults (the reference's scale).
	var v4: Dictionary = JSON.parse_string(JSON.stringify({"settings_version": 4, "graphics": 2, "sens_general": 150,
		"sens_reddot": 120, "sens_sniper": 60, "vibration": false, "show_fps": true, "crosshair_color": 2,
		"crosshair_size": 50, "sens_fire": 30, "dynamic_joystick": false, "difficulty": 2, "damage_numbers": false, "bogus": 1}))
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings(v4)
	s = Game.settings
	_check(s.settings_version == Game.SETTINGS_VERSION and s.graphics == 2 and s.difficulty == 2, "a version 4 file keeps its settings")
	_check(s.sens_general == 65 and s.sens_reddot == 85 and s.sens_sniper == 75 and s.sens_freelook == 65 and s.sens_2x == 65,
		"its sensitivities of the old scale start again on the defaults (%s, %s, %s, %s, %s)" % [s.sens_general, s.sens_reddot, s.sens_sniper, s.sens_freelook, s.sens_2x])
	_check(s.vibration == true and s.vibrate_footsteps == true and s.show_fps == false and s.sens_fire == 100 and s.dynamic_joystick == true
		and not s.has("crosshair_color") and not s.has("crosshair_size"), "a version 4 file's fixed values give way to version 6's")
	_check(s.graphics_auto == false, "a player who picked a graphics level keeps it (AUTO off)")
	_check(s.mode == "training" and s.damage_numbers == true and not s.has("bogus"), "fixed behaviour wins, unknown keys are dropped")
	_check(typeof(s.sens_freelook) == TYPE_INT and typeof(s.graphics) == TYPE_INT, "numbers read from JSON are whole numbers again")
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings({"settings_version": 4, "graphics": 1})
	_check(Game.settings.graphics_auto == true and Game.settings.sens_freelook == 65, "at the default graphics level AUTO stays on")
	# A version 5 file: what version 6 dropped goes, a master volume turned down goes into the others,
	# the joystick and free look take the reference's defaults, vibration off stays off everywhere.
	var v5: Dictionary = JSON.parse_string(JSON.stringify({"settings_version": 5, "mode": "lonewolf", "graphics_auto": false,
		"show_fps": true, "vibration": false, "crosshair_color": 3, "crosshair_size": 140, "sens_fire": 80,
		"sens_freelook": 90, "sens_2x": 110, "sens_general": 150, "dynamic_joystick": false, "freelook_button": true,
		"vol_master": 50, "vol_sfx": 90, "vol_music": 41, "vol_voice": 100, "left_fire": 1, "switch_button": false}))
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings(v5)
	s = Game.settings
	_check(s.mode == "lonewolf" and s.graphics_auto == false and s.left_fire == 1 and s.switch_button == false, "a version 5 file keeps its settings")
	_check(s.sens_freelook == 65 and s.sens_2x == 65 and s.sens_general == 65, "a version 5 file's sensitivities start again on the defaults")
	_check(s.show_fps == false and s.sens_fire == 100 and not s.has("crosshair_color") and not s.has("crosshair_size")
		and not s.has("vol_master"), "a version 5 file loses the FPS counter, crosshair, fire-button drag and master volume")
	_check(s.vol_sfx == 45 and s.vol_music == 21 and s.vol_voice == 50, "a master volume at 50 goes into effects, music and voice (%s, %s, %s)"
		% [s.vol_sfx, s.vol_music, s.vol_voice])
	_check(s.dynamic_joystick == true and s.freelook_button == false, "every player gets the reference's joystick and free look default")
	_check(s.vibration == false and s.vibrate_footsteps == false and s.vibrate_damage == false and s.vibrate_shooting == false,
		"vibration turned off stays off in every row")
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings({"settings_version": 5, "vol_master": Game.OLD_MASTER_DEFAULT, "vol_sfx": 70, "vibration": true})
	s = Game.settings
	_check(s.vol_sfx == 70 and s.vol_music == 45 and s.vibration == true and s.vibrate_footsteps == true and s.vibrate_damage == false,
		"a master volume left at its default changes nothing; vibration on gets the reference's rows")
	# Older files migrate as before: v1's 0-100 sensitivities are dropped.
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings({"settings_version": 1, "sens_general": 40, "sens_reddot": 40, "dynamic_joystick": false, "vol_music": 10})
	s = Game.settings
	_check(s.sens_general == 65 and s.sens_freelook == 65 and s.sens_2x == 65 and s.dynamic_joystick == true and s.vol_music == 10,
		"a version 1 file migrates as before")
	# A version 6 file keeps its choices.
	var v6: Dictionary = JSON.parse_string(JSON.stringify({"settings_version": 6, "dynamic_joystick": false, "freelook_button": true,
		"vibrate_damage": true, "vibrate_footsteps": false, "vibration": false, "vol_sfx": 33}))
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings(v6)
	s = Game.settings
	_check(s.dynamic_joystick == false and s.freelook_button == true and s.vibrate_damage == true and s.vibrate_footsteps == false
		and s.vibration == false and s.vol_sfx == 33, "a version 6 file keeps the joystick, free look, vibration and volumes chosen")
	# DELETE MY DATA's reset: a new install's settings, AUTO graphics measuring again (automated:
	# AUTO guesses nothing).
	var at := Game.autotest
	var pending := Game.auto_graphics_pending
	Game.autotest = "unit"
	Game.settings.merge({"graphics_auto": false, "graphics": 3, "vibrate_damage": true, "mode": "lonewolf"}, true)
	Game.reset_settings()
	s = Game.settings
	_check(s.graphics_auto == true and s.vibrate_damage == false and s.mode == "training" and s.show_fps == false
		and s.sens_fire == 100 and s.settings_version == Game.SETTINGS_VERSION, "reset_settings: as on a new install")
	Game.autotest = at
	Game.auto_graphics_pending = pending
	Game.settings = saved
	Game.apply_settings()


## The frame rates offered per screen: 30 and 60 always, 90 and 120 only where the screen refreshes
## that fast (an unknown rate offers 30 and 60).
func _test_fps_options() -> void:
	_check(Game.FPS_OPTIONS == [30, 60, 90, 120], "the frame-rate setting holds 30, 60, 90 or 120")
	_check(Game.fps_options_for(60.0) == [30, 60] and Game.fps_options_for(59.94) == [30, 60] and Game.fps_options_for(50.0) == [30, 60],
		"a 60 Hz (or slower) screen offers 30 and 60")
	_check(Game.fps_options_for(90.0) == [30, 60, 90] and Game.fps_options_for(89.0) == [30, 60, 90], "a 90 Hz screen adds 90")
	_check(Game.fps_options_for(120.0) == [30, 60, 90, 120] and Game.fps_options_for(119.88) == [30, 60, 90, 120]
		and Game.fps_options_for(144.0) == [30, 60, 90, 120], "a 120 Hz (or faster) screen offers all four")
	_check(Game.fps_options_for(NAN) == [30, 60] and Game.fps_options_for(-1.0) == [30, 60] and Game.fps_options_for(0.0) == [30, 60],
		"an unknown refresh rate offers 30 and 60")
	_check(Game.fps_choices().has(30) and Game.fps_choices().has(60), "this screen's choices include 30 and 60")
	var saved := Game.settings.duplicate(true)
	Game.settings.fps = 120
	Game._sanitize_settings()
	_check(Game.settings.fps == 120, "120 FPS is a valid setting")
	Game.settings.fps = 75
	Game._sanitize_settings()
	_check(Game.settings.fps == 60, "a frame rate outside the options falls back to 60")
	Game.settings = saved


## Each sight turns with its own sensitivity, and the SCOPE 2X guns really aim at a 2x zoom.
func _test_sensitivity_per_sight() -> void:
	var d := Weapons.DEFS
	_check(Player.sens_key(d.ar, false) == "sens_general" and Player.sens_key(d.sniper, false) == "sens_general"
		and Player.sens_key(d.groza, false) == "sens_general", "from the hip every gun turns with General")
	_check(Player.sens_key(d.ar, true) == "sens_reddot" and Player.sens_key(d.pistol, true) == "sens_reddot", "red-dot guns aim with Red Dot")
	_check(Player.sens_key(d.lever, true) == "sens_reddot", "iron sights aim with Red Dot")
	_check(Player.sens_key(d.sniper, true) == "sens_sniper" and Player.sens_key(d.kar98k, true) == "sens_sniper", "sniper scopes aim with Sniper Scope")
	_check(Player.sens_key(d.groza, true) == "sens_2x" and Player.sens_key(d.sks, true) == "sens_2x", "the SCOPE 2X guns aim with 2x Scope")
	var twos := []
	for id: String in Weapons.PICKABLE:
		var def: Dictionary = d[id]
		var sight := Player.sight_of(def)
		if "SCOPE 2X" in (def.attach as Array):
			twos.append(id)
			var zoom := tan(deg_to_rad(Player.FOV_HIP) * 0.5) / tan(deg_to_rad(float(def.ads_fov)) * 0.5)
			_near(zoom, 2.0, "%s aims at twice the hip view's zoom" % id, 0.01)
			_check(sight == "2x", "%s aims through its 2x scope" % id)
		else:
			_check(sight == String(def.scope), "%s aims through its own sight (%s)" % [id, sight])
		_check(Game.DEFAULT_SETTINGS.has(Player.sens_key(def, true)), "%s's sight has a sensitivity setting" % id)
	_check(twos == ["groza", "sks"], "GROZA and SKS carry the 2x scope (%s)" % [twos])
	_check(SettingsPanel.guns_with_sight("2x") == PackedStringArray(["GROZA", "SKS"]), "the 2x row names the guns it is for")


## Aim precision, the left fire button and visual effects: defaults, sanitising and what they switch.
func _test_controls_settings() -> void:
	var d: Dictionary = Game.DEFAULT_SETTINGS
	_check(d.aim_precision == 0 and d.left_fire == 1 and d.visual_effects == true, "aim assist and the effects start as before, the left fire button while aiming (v8)")
	_check(Player.assist_allowed(0, false) and Player.assist_allowed(0, true), "ASSISTED: the assist works from the hip and while aiming")
	_check(Player.assist_allowed(1, false) and not Player.assist_allowed(1, true), "MANUAL IN SCOPE: assisted from the hip only")
	_check(not Player.assist_allowed(2, false) and not Player.assist_allowed(2, true), "FULL MANUAL: no assist")
	var saved := Game.settings.duplicate(true)
	Game.settings.merge({"aim_precision": 7, "left_fire": -2, "visual_effects": "no"}, true)
	Game._sanitize_settings()
	_check(Game.settings.aim_precision == 2 and Game.settings.left_fire == 0 and Game.settings.visual_effects == true,
		"aim precision and the left fire button are clamped, effects fall back to on")
	var hud := HUD.new()
	Game.settings.left_fire = 1
	var hidden_at_hip := not hud._button_visible("fire_l") and hud._button_visible("fire_r")
	Game.settings.left_fire = 0
	_check(hidden_at_hip and hud._button_visible("fire_l"), "the left fire button shows always, or only while aiming")
	Game.settings.left_fire = HUD.LEFT_FIRE_OFF
	var left_off := not hud._button_visible("fire_l")
	Game.settings.merge({"left_fire": 0, "reload_button": false, "switch_button": false}, true)
	var quick_off := not hud._button_visible("reload") and not hud._button_visible("swap") and hud._button_visible("fire_l")
	hud.editor_mode = true
	var placed := hud._button_visible("reload") and hud._button_visible("swap")
	hud.editor_mode = false
	Game.settings.merge({"reload_button": true, "switch_button": true}, true)
	_check(left_off and quick_off and placed and hud._button_visible("reload") and hud._button_visible("swap"),
		"LEFT FIRE can be off; RELOAD and SWITCH follow their settings; the editor still places them")
	hud.free()
	_check(d.reload_button == true and d.switch_button == true and d.reload_on_crosshair == true and d.hold_fire_scope == true
		and not Game.FIXED_SETTINGS.has("reload_on_crosshair") and not Game.FIXED_SETTINGS.has("hold_fire_scope"),
		"RELOAD, SWITCH, the reload ring and hold fire to scope start on, and they are settings now")
	var v5: Dictionary = JSON.parse_string(JSON.stringify({"settings_version": 5, "left_fire": 1, "reload_on_crosshair": true}))
	Game.settings = d.duplicate(true)
	Game._apply_saved_settings(v5)
	_check(Game.settings.left_fire == 1 and Game.settings.reload_button == true and Game.settings.switch_button == true,
		"a version 5 file keeps WHEN AIMING and gets the new buttons on")
	Game.settings.merge({"reload_button": "no", "left_fire": 5, "run_mode": -1, "freelook_button": 3}, true)
	Game._sanitize_settings()
	_check(Game.settings.reload_button == true and Game.settings.left_fire == 2 and Game.settings.run_mode == 0
		and Game.settings.freelook_button == false, "on/off, left fire and run mode values are checked")
	_check(d.run_mode == 2 and d.freelook_button == false and SettingsPanel.RUN_MODE_NAMES.size() == int(Game.SETTING_RANGES.run_mode[1]) + 1
		and SettingsPanel.RUN_MODE_NOTES.size() == SettingsPanel.RUN_MODE_NAMES.size(),
		"run mode TAP / DRAG / MIXED (MIXED as before), the free look button off (the reference's default)")
	_check(SettingsPanel.JOYSTICK_NAMES == ["DYNAMIC", "FIXED"] and SettingsPanel.JOYSTICK_NOTES.size() == 2 and d.dynamic_joystick == true,
		"the joystick DYNAMIC (the default, as the reference's) or FIXED")
	var hud2 := HUD.new()
	Game.settings.merge({"run_mode": 1, "freelook_button": false}, true)
	var drag_only := not hud2._button_visible("sprint") and not hud2._button_visible("freelook")
	Game.settings.merge({"run_mode": 0, "freelook_button": true}, true)
	_check(drag_only and hud2._button_visible("sprint") and hud2._button_visible("freelook"), "DRAG hides the sprint button; the free look button follows its setting")
	hud2.free()
	Game.settings = d.duplicate(true)
	_check(SettingsPanel.LEFT_FIRE_VALUES.size() == SettingsPanel.LEFT_FIRE_NAMES.size() and SettingsPanel.LEFT_FIRE_VALUES[0] == HUD.LEFT_FIRE_OFF
		and SettingsPanel.LEFT_FIRE_NAMES[SettingsPanel.LEFT_FIRE_VALUES.find(0)] == "ALWAYS", "LEFT FIRE offers OFF / ALWAYS / WHEN AIMING")
	Game.settings = saved
	var lights := Effects.lights_enabled
	var share := Effects.particle_share
	Effects.configure(2, true)
	_check(Effects.lights_enabled and is_equal_approx(Effects.particle_share, 1.0), "HIGH with effects: lights and every particle")
	Effects.configure(1, true)
	_check(not Effects.lights_enabled and is_equal_approx(Effects.particle_share, 1.0), "MEDIUM: no lights")
	Effects.configure(0, true)
	_check(not Effects.lights_enabled and is_equal_approx(Effects.particle_share, 0.5), "LOW: half the particles")
	Effects.configure(3, false)
	_check(not Effects.lights_enabled and is_equal_approx(Effects.particle_share, 0.5), "effects off: no lights, half the particles")
	Effects.configure(0, false)
	_check(is_equal_approx(Effects.particle_share, 0.25), "LOW with the effects off: a quarter")
	Effects.lights_enabled = lights
	Effects.particle_share = share


## Every question in a match is one component, the full-width band (HudQuestion): the settings in a
## match ask with it (QUIT MATCH, RESET), CANCEL and back only close it (back answers it first, the
## settings stay), the yes runs once, and the caller's column takes an extra line (the host warning).
func _test_in_match_question() -> void:
	var panel := SettingsPanel.new()
	add_child(panel)
	panel.in_match = true
	var hits := [0]
	var yes := func() -> void: hits[0] += 1
	var col := panel.ask("QUIT MATCH", "Leave the match?", "QUIT", yes, true)
	var q := panel._ask_layer as HudQuestion
	var ok := q.find_child("ConfirmOk", true, false) as Button if q else null
	_check(q != null and q.name == "Confirm" and col == q.column and ok != null and ok.text == "QUIT"
		and q.find_child("ConfirmCancel", true, false) != null and is_equal_approx(q._band.anchor_top, HudQuestion.BAND_TOP)
		and is_equal_approx(q._band.anchor_left, 0.0) and is_equal_approx(q._band.anchor_right, 1.0),
		"in a match a question is the full-width band with CANCEL and the yes")
	(q.find_child("ConfirmCancel", true, false) as Button).pressed.emit()
	_check(panel._ask_layer == null and hits[0] == 0 and q.name == "ConfirmClosed" and not q.visible, "CANCEL closes it, nothing done")
	panel.ask("QUIT MATCH", "Leave the match?", "QUIT", yes, true)
	panel.notification(NOTIFICATION_WM_GO_BACK_REQUEST)
	_check(panel._ask_layer == null and hits[0] == 0 and panel.is_inside_tree() and not panel.is_queued_for_deletion(),
		"back closes the question first, the settings stay")
	panel._ask_reset()
	_check(panel._ask_layer is HudQuestion, "RESET in a match asks with the band too")
	panel._close_ask()
	col = panel.ask("QUIT MATCH", "Leave the match?", "QUIT", yes, true)
	col.add_child(UI.label("warning"))
	(panel._ask_layer.find_child("ConfirmOk", true, false) as Button).pressed.emit()
	(q.find_child("ConfirmOk", true, false) as Button).pressed.emit()          # (an answered one: nothing)
	_check(panel._ask_layer == null and hits[0] == 1, "the yes runs once")
	panel.free()


## The settings screen: every setting a player can change is in exactly one tab (whose RESET puts it
## back), the presets set all five sensitivities, and the screen's controls do what they say: the
## reference's groups (DISPLAY; CONTROLS with VIBRATION; ACCOUNT with the cache, DELETE MY DATA and
## the two documents), HOW TO PLAY under the tabs, the pages over the panel that back closes first.
func _test_settings_panel() -> void:
	var shown := {}
	var twice := []
	for keys: Array in SettingsPanel.TAB_KEYS:
		for k: String in keys:
			if shown.has(k):
				twice.append(k)
			shown[k] = true
	var missing := []
	for k: String in Game.DEFAULT_SETTINGS:
		if not shown.has(k) and not (k in SettingsPanel.NOT_SHOWN):
			missing.append(k)
	_check(missing.is_empty() and twice.is_empty(), "every setting is in one tab or deliberately not shown (missing %s, twice %s)" % [missing, twice])
	_check(shown.keys().all(func(k: String) -> bool: return Game.DEFAULT_SETTINGS.has(k))
		and SettingsPanel.NOT_SHOWN.all(func(k: String) -> bool: return Game.DEFAULT_SETTINGS.has(k) and not shown.has(k)),
		"the tabs and the not-shown list name real settings")
	_check(SettingsPanel.TABS == ["DISPLAY", "SENSITIVITY", "CONTROLS", "SOUND", "ONLINE", "ACCOUNT", "HUD", "VIBRATION", "INFORMATION"]
		and SettingsPanel.MENU.map(func(m: Array) -> String: return String(m[0])) == ["IN-MATCH", "DISPLAY", "SOUND", "ONLINE", "ACCOUNT"]
		and SettingsPanel.MENU[0][1] == [6, 2, 8, 1, 7], "the tabs: IN-MATCH (HUD, CONTROLS, INFORMATION, SENSITIVITY, VIBRATION), DISPLAY, SOUND, ONLINE, ACCOUNT")
	_check(SettingsPanel.LOBBY_ONLY == ["ONLINE", "ACCOUNT"], "in a match the column leaves out ONLINE and ACCOUNT")
	var pages := []
	for m: Array in SettingsPanel.MENU:
		pages.append_array(m[1])
	pages.sort()
	_check(pages == range(SettingsPanel.TABS.size()), "every page is in the tab column once")
	_check(SettingsPanel.TAB_KEYS[0] == ["graphics_auto", "graphics", "fps", "visual_effects", "minimap_turns"],
		"DISPLAY: graphics (AUTO), frame rate, visual effects, the minimap's turning")
	_check(["dynamic_joystick", "aim_precision", "left_fire", "freelook_button"].all(
		func(k: String) -> bool: return k in SettingsPanel.TAB_KEYS[2]), "CONTROLS: joystick, aim precision, left fire, free look")
	_check(SettingsPanel.TAB_KEYS[3] == ["vol_sfx", "vol_music", "vol_voice", "push_to_talk"] and "vibration" in SettingsPanel.TAB_KEYS[4]
		and (SettingsPanel.TAB_KEYS[5] as Array).is_empty() and (SettingsPanel.TAB_KEYS[6] as Array).is_empty(),
		"SOUND: effects, music, voice, push to talk; ONLINE: the lobby's vibration; ACCOUNT and HUD: no setting")
	_check(SettingsPanel.VIBRATION_ROWS.map(func(r: Array) -> String: return String(r[1])) == ["vibrate_footsteps", "vibrate_damage", "vibrate_shooting"]
		and SettingsPanel.TAB_KEYS[7] == ["vibrate_footsteps", "vibrate_damage", "vibrate_shooting"], "VIBRATION: enemy footsteps, taking damage, shooting")
	var sens: Array = SettingsPanel.TAB_KEYS[1]
	_check(sens == SettingsPanel.SENS_ROWS.map(func(r: Array) -> String: return String(r[1])) and sens.size() == 5 and not ("sens_fire" in sens),
		"SENSITIVITY shows its five rows in order (no fire-button drag)")
	_check(SettingsPanel.PRESET_NAMES == ["DEFAULT", "HIGH"] and SettingsPanel.SENS_PRESETS.size() == 2, "two presets: DEFAULT and HIGH")
	var dp: Dictionary = SettingsPanel.SENS_PRESETS.DEFAULT
	var fp: Dictionary = SettingsPanel.SENS_PRESETS.HIGH
	_check(dp.size() == 5 and sens.all(func(k: String) -> bool: return dp.has(k) and int(dp[k]) == int(Game.DEFAULT_SETTINGS[k])),
		"the DEFAULT preset is the defaults of all five")
	# The rows show the stored numbers, the reference's scale: 0-200, the defaults 65 / 85 / 65 / 75 / 65.
	var scale_ok := true
	for k: String in sens:
		var lim: Array = Game.SETTING_RANGES[k]
		scale_ok = scale_ok and int(lim[0]) == 0 and int(lim[1]) == 200
	_check(scale_ok and sens.map(func(k: String) -> int: return int(Game.DEFAULT_SETTINGS[k])) == [65, 85, 65, 75, 65],
		"sensitivity is 0-200 with the defaults at 65 / 85 / 65 / 75 / 65")
	# What a number turns (Player.LOOK): 200 twice as fast as 0, the default General a third faster.
	_check(is_equal_approx(Player.sens_gain(0), 1.0) and is_equal_approx(Player.sens_gain(200), 2.0) and is_equal_approx(Player.sens_gain(65), 1.325)
		and is_equal_approx(Player.sens_gain(900), 2.0) and is_equal_approx(Player.sens_gain(-5), 1.0), "a sensitivity of 0 still turns; 200 turns twice as fast")
	var in_range := fp.size() == 5
	for k: String in sens:
		var lim: Array = Game.SETTING_RANGES[k]
		in_range = in_range and fp.has(k) and int(fp[k]) >= int(lim[0]) and int(fp[k]) <= int(lim[1])
	_check(in_range and int(fp.sens_general) > int(dp.sens_general), "the HIGH preset sets all five, faster, within range")
	_check(SettingsPanel.PRECISION_NAMES.size() == int(Game.SETTING_RANGES.aim_precision[1]) + 1
		and SettingsPanel.PRECISION_NOTES.size() == SettingsPanel.PRECISION_NAMES.size()
		and SettingsPanel.LEFT_FIRE_NAMES.size() == int(Game.SETTING_RANGES.left_fire[1]) + 1, "every aim precision and left fire value has a choice")
	# The screen itself (automated: AUTO guesses nothing, nothing is saved).
	var saved := Game.settings.duplicate(true)
	var saved_pending := Game.auto_graphics_pending
	var saved_at := Game.autotest
	Game.autotest = "unit"
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game.settings.merge(Game.FIXED_SETTINGS, true)
	var panel := SettingsPanel.new()
	add_child(panel)
	panel._show_tab(1)
	for k: String in sens:
		Game.settings[k] = 37
	panel._ask_reset()
	_check(panel._ask_layer != null and Game.settings.sens_general == 37, "RESET asks first and changes nothing yet")
	(panel._ask_layer.find_child("ConfirmCancel", true, false) as Button).pressed.emit()
	_check(panel._ask_layer == null and Game.settings.sens_general == 37, "CANCEL keeps the settings")
	panel._ask_reset()
	(panel._ask_layer.find_child("ConfirmOk", true, false) as Button).pressed.emit()
	_check(panel._ask_layer == null and sens.all(func(k: String) -> bool: return Game.settings[k] == Game.DEFAULT_SETTINGS[k]),
		"a confirmed RESET on SENSITIVITY restores all five")
	panel._apply_preset(1)
	_check(panel._preset_index() == 1 and Game.settings.sens_2x == fp.sens_2x and Game.settings.sens_freelook == fp.sens_freelook,
		"the HIGH preset applies all five")
	var slider: HSlider = (panel._sens_rows.sens_freelook as Control).get_meta("slider")
	_check(int(slider.value) == int(fp.sens_freelook) and is_equal_approx(slider.max_value, 200.0) and is_equal_approx(slider.min_value, 0.0),
		"the preset moves the sliders (0-200)")
	slider.value = 50
	_check(Game.settings.sens_freelook == 50 and panel._preset_index() == -1,
		"a slider moved off the preset applies at once")
	_check(panel._save_timer != null and not panel._save_timer.is_stopped()
		and is_equal_approx(panel._save_timer.wait_time, SettingsPanel.SAVE_DELAY_S),
		"a change starts the short save timer (it is written even if the app is killed with the panel open)")
	var fl_row := panel.find_child("Row_sens_freelook", true, false) as Control
	_check(not bool(Game.settings.freelook_button) and fl_row != null and fl_row.modulate.a < 0.9,
		"Free Look is dimmed while the free look button is off (it turns nothing then)")
	_check(SettingsPanel.GRAPHICS_NOTES.size() == Game.GRAPHICS_NAMES.size()
		and String(SettingsPanel.GRAPHICS_NOTES[1]).begins_with("Medium: shadows"),
		"each graphics level has its own true note (shadows and glow from MEDIUM)")
	_check(panel._sel == "sens_freelook" and panel.find_child("Preview", true, false).visible, "moving a slider selects its row (the preview follows)")
	# Stepped back to the preset's numbers, the sliders are that preset again.
	for k: String in sens:
		var sl: HSlider = (panel._sens_rows[k] as Control).get_meta("slider")
		sl.value = int(fp[k]) - 1
		sl.value = int(fp[k])
	_check(panel._preset_index() == 1 and sens.all(func(k: String) -> bool: return int(Game.settings[k]) == int(fp[k])),
		"sliders stepped back to HIGH's numbers light HIGH and store its values")
	panel._show_tab(2)
	# A finger that drags across a row (the list scrolls) leaves the selection; a tap selects it.
	var joy_row := panel.find_child("Row_joystick", true, false) as Control
	var tap := func(from: Vector2, to: Vector2) -> void:
		for down: bool in [true, false]:
			var mb := InputEventMouseButton.new()
			mb.button_index = MOUSE_BUTTON_LEFT
			mb.pressed = down
			mb.global_position = from if down else to
			mb.position = mb.global_position
			joy_row.gui_input.emit(mb)
			var tc := InputEventScreenTouch.new()
			tc.pressed = down
			tc.position = mb.position
			joy_row.gui_input.emit(tc)
	tap.call(Vector2(40, 30), Vector2(40, 30 + UI.SCROLL_DEADZONE * 3))
	_check(panel._sel == "aim", "a drag across a row scrolls: the selected row and its picture stay")
	tap.call(Vector2(40, 30), Vector2(43, 32))
	_check(panel._sel == "joystick", "a tap on a row selects it")
	panel._select("aim")
	_check(panel._sel == "aim" and panel.find_child("Preview", true, false).visible and panel.find_child("SubTabs", true, false).visible,
		"CONTROLS: the preview picture and the IN-MATCH sub-tabs, the first row selected")
	(panel.find_child("AimPrecision", true, false).get_child(2) as Button).pressed.emit()
	_check(Game.settings.aim_precision == 2 and panel._desc.text.contains(SettingsPanel.PRECISION_NOTES[2])
		and panel.preview_info().spot == "fire_r", "aim precision applies and explains itself under the picture")
	(panel.find_child("Toggle_reload_button", true, false).get_child(0) as Button).pressed.emit()
	_check(panel._sel == "reload_button" and Game.settings.reload_button == false and panel.preview_info().spot == "reload"
		and panel.preview_info().value == "OFF", "a row's control selects the row: the picture rings its button, the text follows the value")
	Game.settings.reload_button = true
	var joy := panel.find_child("Toggle_dynamic_joystick", true, false)
	_check(joy != null and (joy.get_child(0) as Button).text == "DYNAMIC" and (joy.get_child(0) as Button).button_pressed,
		"MOVEMENT: the joystick reads DYNAMIC first, picked by default")
	(joy.get_child(1) as Button).pressed.emit()
	_check(Game.settings.dynamic_joystick == false and panel._desc.text.contains(SettingsPanel.JOYSTICK_NOTES[1]), "FIXED keeps the stick in its place")
	for r: Array in SettingsPanel.VIBRATION_ROWS:
		_check(panel.find_child("Toggle_" + String(r[1]), true, false) == null, "the vibration row %s is not on CONTROLS" % r[0])
	_check(panel.find_child("CrosshairColor", true, false) == null and panel.find_child("CrosshairSize", true, false) == null
		and panel.find_child("CrosshairPreview", true, false) == null and panel.find_child("AimPrecision", true, false) != null
		and panel.find_child("LeftFire", true, false) != null, "CONTROLS: aim precision and the left fire button, no crosshair colour or size")
	Game.settings.merge({"dynamic_joystick": false, "left_fire": 0, "vibrate_damage": true, "freelook_button": true}, true)
	panel._reset_tab()
	_check(Game.settings.dynamic_joystick == true and Game.settings.aim_precision == 0 and Game.settings.left_fire == 1
		and Game.settings.vibrate_damage == true and Game.settings.freelook_button == false,
		"RESET on CONTROLS restores the joystick, aim precision, left fire and free look (not VIBRATION's rows)")
	panel._show_tab(7)
	_check(SettingsPanel.VIBRATION_ROWS.all(func(r: Array) -> bool: return panel.find_child("Toggle_" + String(r[1]), true, false) != null)
		and panel.find_child("SubTabs", true, false).visible and not panel.find_child("Preview", true, false).visible,
		"VIBRATION: its three rows, under the IN-MATCH sub-tabs, no picture")
	panel._reset_tab()
	_check(Game.settings.vibrate_damage == false, "RESET on VIBRATION turns the rows back to their defaults")
	panel._show_tab(6)
	_check(panel.find_child("EditHud", true, false) != null and panel.find_child("HudTile", true, false) != null
		and not (panel.find_child("Reset", true, false) as Control).visible, "HUD: our HUD's picture with CUSTOM on it, no RESET")
	panel._show_tab(0)
	var gseg := panel.find_child("GraphicsChoice", true, false)
	_check(gseg != null and gseg.get_child_count() == 5, "graphics: AUTO and the four levels")
	var gtiles := panel.find_child("GraphicsTiles", true, false)
	_check(gtiles != null and gtiles.get_child_count() == 4 and not panel.find_child("SubTabs", true, false).visible,
		"graphics: a picture tile for each level; DISPLAY has no sub-tabs")
	for i in Game.GRAPHICS_NAMES.size():
		_check(ResourceLoader.exists(SettingsPanel.PIC_DIR + "gfx_%d.png" % i), "the picture of %s is in the game" % Game.GRAPHICS_NAMES[i])
	for pic in ["hud.png", "hud_eye.png", "arena.png", "map_turn.png", "map_north.png"]:
		_check(ResourceLoader.exists(SettingsPanel.PIC_DIR + pic), "the settings picture %s is in the game" % pic)
	_check(panel.find_child("Toggle_show_fps", true, false) == null and panel.find_child("Toggle_vibration", true, false) == null
		and panel.find_child("ClearCache", true, false) == null, "DISPLAY: no FPS counter, vibration or cache rows")
	panel._on_graphics(3)
	_check(Game.settings.graphics == 2 and Game.settings.graphics_auto == false and panel._graphics_note.text.begins_with("High:"),
		"picking HIGH turns AUTO off; the note tells what HIGH does (%s)" % panel._graphics_note.text)
	panel._on_graphics(4)
	_check(panel._ask_layer != null and Game.settings.graphics == 2 and (gseg.get_child(3) as Button).button_pressed
		and not (gseg.get_child(4) as Button).button_pressed, "EXTREME asks first (it can heat the phone); the row keeps HIGH meanwhile")
	(panel._ask_layer.find_child("ConfirmOk", true, false) as Button).pressed.emit()
	_check(Game.settings.graphics == 3 and (gseg.get_child(4) as Button).button_pressed and (gtiles.get_child(3) as Button).button_pressed,
		"confirmed: EXTREME (its picture framed)")
	panel._on_graphics(0)
	_check(Game.settings.graphics_auto == true and panel._graphics_note.text == "AUTO picked EXTREME for this phone",
		"AUTO names the level it picked (%s)" % panel._graphics_note.text)
	(gtiles.get_child(1) as Button).pressed.emit()
	_check(Game.settings.graphics == 1 and Game.settings.graphics_auto == false and (gseg.get_child(2) as Button).button_pressed,
		"a picture tile picks its level (MEDIUM), AUTO off")
	var fseg := panel.find_child("FpsChoice", true, false)
	_check(fseg != null and fseg.get_child_count() == Game.fps_choices().size(), "the frame-rate row offers this screen's rates")
	var changes := [0]
	var count := func() -> void: changes[0] += 1
	Game.settings_changed.connect(count)
	panel._apply("visual_effects", false)
	_check(Game.settings.visual_effects == false and changes[0] == 1, "visual effects apply at once (the arena re-applies its effects)")
	panel._apply("vibrate_shooting", true)
	_check(changes[0] == 1 and Game.vibration_on("shooting"), "a setting the game reads live does not re-apply the scene")
	Game.settings_changed.disconnect(count)
	Game.settings.merge({"fps": 30, "graphics_auto": false, "graphics": 3}, true)
	panel._reset_tab()
	_check(Game.settings.fps == 60 and Game.settings.graphics_auto == true and Game.settings.visual_effects == true,
		"RESET on DISPLAY: 60 FPS, effects on, AUTO graphics")
	# ACCOUNT: the player ID, CLEAR CACHE, the links along the bottom; no RESET there.
	panel._show_tab(5)
	var reset := panel.find_child("Reset", true, false) as Control
	_check(reset != null and not reset.visible and panel.find_child("PlayerIdValue", true, false) != null
		and panel.find_child("CopyId", true, false) != null, "ACCOUNT: the player ID with COPY, no RESET")
	var links := panel.find_child("AccountLinks", true, false) as Control
	_check(links != null and links.find_child("DeleteData", false, false) != null and links.find_child("TermsLink", false, false) != null
		and links.find_child("PrivacyLink", false, false) != null and not panel._hint.visible,
		"ACCOUNT's bottom: DELETE MY DATA, the Terms of Use and the Privacy Notice in the hint's place")
	for b in links.find_children("*", "Button", false, false):
		_check((b as Control).get_combined_minimum_size().y >= UI.TOUCH_MIN, "the link %s is a full touch target" % b.name)
	var clear_btn := panel.find_child("ClearCache", true, false) as Button
	if clear_btn:
		DirAccess.make_dir_recursive_absolute("user://shader_cache")
		var cf := FileAccess.open("user://shader_cache/panel_check.cache", FileAccess.WRITE)
		cf.store_string("cache")
		cf.close()
		clear_btn.pressed.emit()
	var asked := panel._ask_layer != null and FileAccess.file_exists("user://shader_cache/panel_check.cache")
	if asked:
		(panel._ask_layer.find_child("ConfirmOk", true, false) as Button).pressed.emit()
	_check(clear_btn != null and asked and not FileAccess.file_exists("user://shader_cache/panel_check.cache")
		and panel._cache_note.text.begins_with("Freed"), "ACCOUNT: CLEAR CACHE asks first, then says what it freed")
	(links.find_child("PrivacyLink", false, false) as Button).pressed.emit()
	var sheet := panel.find_child("Sheet", false, false)
	_check(sheet != null and sheet.find_child("DocScroll", true, false) != null and sheet.find_child("SheetOk", true, false) != null,
		"the Privacy Notice opens as a page over the settings")
	panel.notification(NOTIFICATION_WM_GO_BACK_REQUEST)
	_check(panel._sheet == null and panel.is_inside_tree() and not panel.is_queued_for_deletion(), "back closes the page, not the settings")
	(links.find_child("TermsLink", false, false) as Button).pressed.emit()
	(panel._sheet.find_child("SheetOk", true, false) as Button).pressed.emit()
	_check(panel._sheet == null, "the Terms of Use open too; OK closes them")
	(links.find_child("DeleteData", false, false) as Button).pressed.emit()
	_check(panel._ask_layer != null and panel._ask_layer.find_child("ConfirmOk", true, false) != null, "DELETE MY DATA asks first")
	(panel._ask_layer.find_child("ConfirmOk", true, false) as Button).pressed.emit()
	var second := panel._ask_layer
	_check(second != null and _label_under(second, "ARE YOU SURE?"), "and asks a second time")
	(second.find_child("ConfirmCancel", true, false) as Button).pressed.emit()
	_check(panel._ask_layer == null and panel.find_child("Erasing", false, false) == null and not panel.busy,
		"CANCEL the second time deletes nothing")
	# HOW TO PLAY under the tabs: a page with both modes on top; back closes it, not the settings.
	(panel.find_child("HowToPlay", false, false) as Button).pressed.emit()
	var modes := panel._sheet.find_child("HowToModes", true, false) if panel._sheet else null
	_check(modes != null and modes.get_child_count() == Game.MODE_NAMES.size(), "HOW TO PLAY opens from the settings with the modes on top")
	panel.notification(NOTIFICATION_WM_GO_BACK_REQUEST)
	_check(panel._sheet == null and not panel.is_queued_for_deletion(), "back closes HOW TO PLAY first")
	panel._ask_reset()
	panel.notification(NOTIFICATION_WM_GO_BACK_REQUEST)
	_check(panel._ask_layer == null and panel.is_inside_tree() and not panel.is_queued_for_deletion(), "back closes the question, not the settings")
	panel.busy = true
	panel.notification(NOTIFICATION_WM_GO_BACK_REQUEST)
	panel._close()
	_check(not panel.is_queued_for_deletion(), "while a task runs (busy) back and the X leave the settings open")
	panel.busy = false
	panel.free()
	# In a match DELETE MY DATA is a note (the lobby's), the documents still open.
	var in_match := SettingsPanel.new()
	in_match.in_match = true
	add_child(in_match)
	in_match._show_tab(5)
	_check(in_match.find_child("DeleteData", true, false) == null and in_match.find_child("DeleteNote", true, false) != null
		and in_match.find_child("PrivacyLink", true, false) != null, "in a match DELETE MY DATA waits for the lobby")
	in_match.free()
	Game.settings = saved
	Game.auto_graphics_pending = saved_pending
	Game.autotest = saved_at
	Game.apply_settings()


## Whether a Label under `root` reads `text` (a section title is upper case).
func _label_under(root: Node, text: String) -> bool:
	for l in root.find_children("*", "Label", true, false):
		if (l as Label).text == text:
			return true
	return false


## DELETE MY DATA (Settings, ACCOUNT): Cloud.forget_me asks the relay to delete, with empty
## retained messages, everything this id left there or has waiting there (the player card, friend
## requests and answers either way, the last chat messages either way), then leaves it (DISCONNECT
## last) and forgets the key; offline it tells the relay nothing but forgets all the same.
## SettingsAccount.forget_everything resets the game's memory as on a new install (the guest login
## comes back); erase_files deletes the saves, keys and caches, never another file.
func _test_delete_my_data() -> void:
	var saved_profile := Game.profile.duplicate(true)
	var saved_settings := Game.settings.duplicate(true)
	var saved_cloud := Game.cloud
	var saved_lan := Game.lan
	var at := Game.autotest
	var pending := Game.auto_graphics_pending
	Game.autotest = "unit"          # nothing is written to user:// (and AUTO guesses nothing)
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var me := "me-key".sha256_text().left(32)
	var f := "friend-f".sha256_text().left(32)
	var o := "asked-o".sha256_text().left(32)
	var i := "asker-i".sha256_text().left(32)
	var w := "withdrawn-w".sha256_text().left(32)
	Game.profile.friends[f] = {"name": "FRED"}
	Game.profile.friend_out[o] = {"name": "OLGA", "t": 1}
	Game.profile.friend_in[i] = {"name": "IGOR", "t": 1}
	Game.profile.withdrawn = [w]
	var cl := RecordingCloud.new()
	cl.my_id = me
	cl._connected = true
	cl._want_lobby = true
	cl.status = "online"
	cl.relay_rtt = 40
	cl.peers[f] = {"name": "FRED", "bundle": "default", "pk": "", "seen": 0}
	cl.directory[o] = {"name": "OLGA", "bundle": "default", "pk": "", "ts": 1}
	cl._dir_wants["window"] = true
	cl.room_code = "123456"
	var told := cl.forget_me()
	var topics := {}
	var empty_retained := not cl.published.is_empty()
	for m: Array in cl.published:
		topics[String(m[0])] = true
		empty_retained = empty_retained and int(m[1]) == 0 and bool(m[2])
	var r := Cloud.ROOT
	var want := [r + "/p/" + me, r + "/fr/" + o + "/" + me, r + "/fa/" + me + "/" + o, r + "/fr/" + w + "/" + me,
		r + "/fa/" + me + "/" + w, r + "/fr/" + me + "/" + i, r + "/fa/" + f + "/" + me, r + "/fm/" + f + "/" + me,
		r + "/fm/" + me + "/" + f, r + "/rm/" + me]
	_check(told and empty_retained and topics.size() == want.size() and want.all(func(t: String) -> bool: return topics.has(t)),
		"forget_me deletes the card, the public room card, the requests and answers either way and the chat messages either way (%s)" % str(topics.keys()))
	_check(not cl.packets.is_empty() and cl.packets.back() == PackedByteArray([0xE0, 0x00]), "then it leaves the relay (DISCONNECT last)")
	_check(cl.my_id == "" and cl._key == null and cl._pk_pem == "" and not cl._want_lobby and not cl._connected and cl.peers.is_empty()
		and cl.directory.is_empty() and cl._dir_wants.is_empty() and cl.room_code == "" and cl.status == "offline" and cl.relay_rtt == -1,
		"and forgets the key, the id, the lists and the custom room")
	# A public room's card left on the relay by an app killed while it hosted goes on the next
	# connection when this phone hosts no room; a room open here keeps its card (NetRooms).
	var back := RecordingCloud.new()
	back.my_id = me
	back._rx = PackedByteArray([0x20, 0x02, 0x00, 0x00])           # CONNACK
	back._parse()
	_check(back.published.has([r + "/rm/" + me, 0, true]), "a connection with no room open clears this phone's room card")
	back.published.clear()
	back._connected = false
	back.room_code = "123456"
	back._rx = PackedByteArray([0x20, 0x02, 0x00, 0x00])
	back._parse()
	_check(back._connected and not back.published.has([r + "/rm/" + me, 0, true]), "a connection with a room open keeps its card")
	back.free()
	var off := RecordingCloud.new()
	off.my_id = me
	_check(not off.forget_me() and off.published.is_empty() and off.my_id == "", "offline the relay is told nothing; the id goes all the same")
	off.free()
	cl.free()
	# The game's memory, as on a new install.
	var gone := RecordingCloud.new()
	gone.my_id = me
	gone._connected = true
	Game.cloud = gone
	Game.lan = null
	NetChat.reset_for_test()
	NetChat.add(f, 100, true, "SEE YOU")
	Game.hud_layout = {"_v": 3, "fire_r": {"x": 0.5}}
	Game.practice = true
	Game.room_rules = {"rounds": 3}
	Game.match_notice = ["T", "X"]
	Game.settings.merge({"vibrate_damage": true, "dynamic_joystick": false, "mode": "lonewolf"}, true)
	var told_all := SettingsAccount.forget_everything()
	_check(told_all and gone.my_id == "" and not gone.published.is_empty(), "forget_everything tells the relay through the online service")
	_check(Game.profile.hash() == Game.DEFAULT_PROFILE.hash() and not bool(Game.profile.guest_ok) and Game.hud_layout.is_empty()
		and not Game.practice and Game.room_rules.is_empty() and Game.match_notice.is_empty() and not Game.online,
		"forget_everything: a new profile (the guest login comes back), no HUD layout, nothing of the session")
	_check(Game.settings.vibrate_damage == false and Game.settings.dynamic_joystick == true and Game.settings.mode == "training",
		"forget_everything: a new install's settings")
	_check(NetChat.messages(f).is_empty() and NetChat.unread_total() == 0, "forget_everything: no chats")
	gone.free()
	Game.cloud = saved_cloud
	Game.lan = saved_lan
	NetChat.reset_for_test()
	# The files: every save, backup, leftover and key at the top, and the caches; nothing else.
	var root := "user://erase_check"
	var files := ["profile.json", "profile.json.bak", "settings.json", "settings.json.tmp", "hud_layout.json", "chat.json",
		"net_identity.key", "net_identity_host.key", "notes.txt", "restore_state.json", "restore_forget.owed",
		"shader_cache/a1/s.cache", "logs/godot.log",
		"logs/godot2026-11-01T10.00.00.log", "keep/inner.json"]
	for rel: String in files:
		var path := root.path_join(rel)
		DirAccess.make_dir_recursive_absolute(path.get_base_dir())
		var fa := FileAccess.open(path, FileAccess.WRITE)
		fa.store_string("{\"a\": 1}")
		fa.close()
	var n := SettingsAccount.erase_files(root)
	var left := []
	for rel: String in files:
		if FileAccess.file_exists(root.path_join(rel)):
			left.append(rel)
	_check(n == 11 and left == ["notes.txt", "restore_forget.owed", "logs/godot.log", "keep/inner.json"],
		"erase_files deletes the saves, backups, leftovers, keys and caches, nothing else; a forget the game's server still owes stays (%d, left %s)" % [n, str(left)])
	for rel: String in left:
		DirAccess.remove_absolute(root.path_join(rel))
	for dir: String in ["shader_cache/a1", "shader_cache", "logs", "keep", ""]:
		DirAccess.remove_absolute(root.path_join(dir))
	Game.profile = saved_profile
	Game.settings = saved_settings
	Game.autotest = at
	Game.auto_graphics_pending = pending
	Game.apply_settings()


## DELETE MY DATA and the money (SettingsAccount.ask_delete, money_note): with coins or diamonds on
## the game's server the first question says that they stay there and that only the recovery code
## brings them back; while that code is kept on this phone SAVE RECOVERY CODE comes before DELETE
## (its I SAVED IT asks again, the code stays kept), and with diamonds while WITHDRAW is open it says
## that they can be withdrawn first. Empty wallets, no player ID, no account on the server
## (Server.full) or coins moved to another phone (Server.closed): no word on the money.
func _test_delete_money() -> void:
	var have := SettingsAccount.MONEY_HAVE
	_check(SettingsAccount.money_note(true, 0, 0, true, true) == "", "DELETE MY DATA: empty wallets, no word on the money")
	_check(SettingsAccount.money_note(true, 120, 35, true, true) == (have % "120 coins and 35 diamonds") + " " + SettingsAccount.MONEY_SAVE
		+ " " + SettingsAccount.MONEY_WITHDRAW, "coins and diamonds: where they stay, the code first, the diamonds can be withdrawn first")
	_check(SettingsAccount.money_note(true, 1, 0, false, true) == (have % "1 coin") + " " + SettingsAccount.MONEY_NO_CODE,
		"1 coin with no code kept here: have it written down (no diamonds: no WITHDRAW)")
	_check(SettingsAccount.money_note(true, 0, 1, true, false) == (have % "1 diamond") + " " + SettingsAccount.MONEY_SAVE,
		"1 diamond while WITHDRAW is closed: no WITHDRAW")
	_check(SettingsAccount.money_note(false, 0, 0, false, true) == SettingsAccount.MONEY_TEXT + " " + SettingsAccount.MONEY_NO_CODE
		and SettingsAccount.money_note(false, 5, 9, true, true) == SettingsAccount.MONEY_TEXT + " " + SettingsAccount.MONEY_SAVE,
		"wallets not known: coins and diamonds in general, no numbers")
	# The question itself (automated: nothing is saved; the code in a file of its own).
	var saved_cfg := Server.cfg
	var saved_wallets := [Server.coins, Server.win_coins, Server.paid_coins, Server._win_known]
	var saved_flags := [Server.full, Server.closed, Server.account_blocked]
	var saved_path := Server.recovery_path
	var saved_cloud := Game.cloud
	var saved_settings := Game.settings.duplicate(true)
	var saved_at := Game.autotest
	var saved_pending := Game.auto_graphics_pending
	Game.autotest = "unit"
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game.settings.merge(Game.FIXED_SETTINGS, true)
	Server.cfg = ServerApi.default_cfg()
	Server.recovery_path = "user://delete_money_check.json"
	Server.full = false
	Server.closed = false
	Server.account_blocked = false
	Server.paid_coins = 0
	Server._set_coins(150, 40)
	Server._win_known = true
	var me := "money-me".sha256_text().left(32)
	var cl := RecordingCloud.new()
	cl.my_id = me
	Game.cloud = cl
	var code := "ABCD-EFGH-JKLM"
	ServerApi.keep_recovery(code, me, Server.recovery_path)
	var panel := SettingsPanel.new()
	add_child(panel)
	panel._show_tab(5)
	var open_delete := func() -> Control:
		(panel.find_child("DeleteData", true, false) as Button).pressed.emit()
		return panel._ask_layer
	var buttons := func(layer: Control) -> Array:
		var out := []
		var yes := layer.find_child("ConfirmOk", true, false) if layer else null
		if yes:
			for b in yes.get_parent().get_children():
				out.append(String(b.name))
		return out
	var q: Control = open_delete.call()
	var note := q.find_child("DeleteMoney", true, false) as Label if q else null
	var ok := q.find_child("ConfirmOk", true, false) if q else null
	var row := ok.get_parent() if ok else null
	_check(Server.closed_why("withdraw") == "" and note != null and note.text.begins_with(have % "110 coins and 40 diamonds")
		and note.text.contains(SettingsAccount.MONEY_SAVE) and note.text.ends_with(SettingsAccount.MONEY_WITHDRAW),
		"DELETE MY DATA with coins and diamonds on the server: they stay there, the code brings them back, save it first, WITHDRAW first")
	_check(note != null and row != null and note.get_parent() == row.get_parent() and note.get_index() == row.get_index() - 1,
		"the word on the money sits right above the buttons")
	_check(buttons.call(q) == ["ConfirmCancel", "SaveRecovery", "ConfirmOk"], "SAVE RECOVERY CODE comes before DELETE (%s)" % str(buttons.call(q)))
	var save := q.find_child("SaveRecovery", true, false) as Button if q else null
	if save:
		save.pressed.emit()
	var shown := panel._ask_layer
	var shown_code := shown.find_child("DeleteRecoveryCode", true, false) as Label if shown else null
	var saved_it := shown.find_child("ConfirmOk", true, false) as Button if shown else null
	_check(save != null and shown != null and shown != q and _label_under(shown, "RECOVERY CODE") and shown_code != null
		and shown_code.text == code and saved_it != null and saved_it.text == "I SAVED IT",
		"SAVE RECOVERY CODE shows the code kept on this phone, to write down")
	if saved_it:
		saved_it.pressed.emit()
	var again := panel._ask_layer
	_check(again != null and again != shown and _label_under(again, "DELETE MY DATA") and again.find_child("SaveRecovery", true, false) != null
		and ServerApi.kept_recovery(me, Server.recovery_path) == code, "its I SAVED IT asks DELETE MY DATA again; the code stays kept")
	if again:
		(again.find_child("ConfirmOk", true, false) as Button).pressed.emit()
	var sure := panel._ask_layer
	_check(sure != null and _label_under(sure, "ARE YOU SURE?") and sure.find_child("DeleteMoney", true, false) == null,
		"DELETE still asks a second time")
	if sure:
		(sure.find_child("ConfirmCancel", true, false) as Button).pressed.emit()
	_check(panel._ask_layer == null and panel.find_child("Erasing", false, false) == null and not panel.busy
		and ServerApi.kept_recovery(me, Server.recovery_path) == code, "CANCEL deletes nothing and keeps the code")
	# No code kept here (written down already), WITHDRAW switched off.
	ServerApi.drop_recovery(Server.recovery_path)
	Server.cfg.features.withdraw = false
	q = open_delete.call()
	note = q.find_child("DeleteMoney", true, false) as Label if q else null
	_check(note != null and note.text.ends_with(SettingsAccount.MONEY_NO_CODE) and buttons.call(q) == ["ConfirmCancel", "ConfirmOk"],
		"no code kept here: no SAVE RECOVERY CODE, have it written down; WITHDRAW off: no word on it")
	Server.cfg.features.withdraw = true
	Server.closed = true
	Server.account_blocked = true
	q = open_delete.call()
	note = q.find_child("DeleteMoney", true, false) as Label if q else null
	_check(note != null and note.text.begins_with(have % "110 coins and 40 diamonds") and not note.text.contains(SettingsAccount.MONEY_WITHDRAW),
		"a blocked account's coins still stay on the server (no WITHDRAW)")
	Server.account_blocked = false
	q = open_delete.call()
	_check(q != null and q.find_child("DeleteMoney", true, false) == null, "coins moved to another phone (closed): no word on the money")
	Server.closed = false
	Server._set_coins(0, 0)
	q = open_delete.call()
	_check(q != null and q.find_child("DeleteMoney", true, false) == null and buttons.call(q) == ["ConfirmCancel", "ConfirmOk"],
		"empty wallets: the question as before")
	Server._set_coins(-1)
	q = open_delete.call()
	note = q.find_child("DeleteMoney", true, false) as Label if q else null
	_check(note != null and note.text == SettingsAccount.MONEY_TEXT + " " + SettingsAccount.MONEY_NO_CODE, "wallets not known: the word in general")
	Server.full = true
	q = open_delete.call()
	_check(q != null and q.find_child("DeleteMoney", true, false) == null, "no account on the server for this phone: no word on the money")
	Server.full = false
	cl.my_id = ""
	q = open_delete.call()
	_check(q != null and q.find_child("DeleteMoney", true, false) == null, "no player ID: no word on the money")
	panel.free()
	ServerApi.drop_recovery(Server.recovery_path)
	Game.cloud = saved_cloud
	cl.free()
	Server.cfg = saved_cfg
	Server.recovery_path = saved_path
	Server.full = saved_flags[0]
	Server.closed = saved_flags[1]
	Server.account_blocked = saved_flags[2]
	Server.paid_coins = saved_wallets[2]
	Server._set_coins(saved_wallets[0], saved_wallets[1])
	Server._win_known = saved_wallets[3]
	Game.settings = saved_settings
	Game.autotest = saved_at
	Game.auto_graphics_pending = saved_pending
	Game.apply_settings()


## AUTO graphics: the first guess from the device, the measured step and the flow (a lowered level
## is measured once more, then kept).
func _test_auto_graphics() -> void:
	var gib := 1024 * 1024 * 1024
	var phone := Vector2i(2400, 1080)
	var small := Vector2i(1600, 720)
	_check(PerfGovernor.device_level("llvmpipe (LLVM 20.1.2, 256 bits)", 16, 32 * gib, Vector2i(1920, 1080), false) == 0
		and PerfGovernor.device_level("Google SwiftShader", 8, 8 * gib, phone, true) == 0, "a software renderer gets LOW")
	_check(PerfGovernor.device_level("NVIDIA GeForce RTX 3060", 12, 32 * gib, Vector2i(2560, 1440), false) == 2
		and PerfGovernor.device_level("Intel(R) HD Graphics", 2, 4 * gib, Vector2i(1366, 768), false) == 1, "a desktop gets HIGH (MEDIUM on 2 cores)")
	_check(PerfGovernor.device_level("Adreno (TM) 740", 8, 8 * gib, Vector2i(3088, 1440), true) == 2, "a flagship phone gets HIGH, even on a big screen")
	_check(PerfGovernor.device_level("Adreno (TM) 619", 8, 6 * gib, phone, true) == 1
		and PerfGovernor.device_level("Mali-G57 MC2", 8, 4 * gib, small, true) == 1, "a mid-range phone gets MEDIUM")
	_check(PerfGovernor.device_level("Adreno (TM) 610", 8, 4 * gib, small, true) == 0
		and PerfGovernor.device_level("Mali-G52 MC2", 8, 4 * gib, small, true) == 0
		and PerfGovernor.device_level("PowerVR Rogue GE8320", 8, 3 * gib, small, true) == 0, "an entry-level GPU gets LOW")
	_check(PerfGovernor.device_level("Mali-G57 MC2", 4, 4 * gib, phone, true) == 0
		and PerfGovernor.device_level("Mali-G57 MC2", 8, 2 * gib, phone, true) == 0
		and PerfGovernor.device_level("Mali-G57 MC2", 8, 6 * gib, Vector2i(3200, 1440), true) == 0,
		"4 cores, under 3 GiB of memory or a huge screen take a level off")
	_check(PerfGovernor.device_level("Mali-G710 MC10", 8, 8 * gib, phone, true) == 2 and PerfGovernor.device_level("Mali-G710 MC10", 4, 8 * gib, phone, true) == 1,
		"a flagship GPU with 4 cores gets MEDIUM")
	_check(PerfGovernor.device_level("Maleoon 910", 0, 0, phone, true) == 1, "an unknown phone starts at MEDIUM")
	var tiers := {"Adreno (TM) 506": -1, "Adreno (TM) 540": 0, "Adreno (TM) 612": -1, "Adreno (TM) 618": 0, "Adreno (TM) 650": 1,
		"Adreno (TM) 702": -1, "Adreno (TM) 710": 0, "Adreno (TM) 750": 1, "Adreno (TM) 830": 1, "Mali-T830 MP2": -1, "Mali-G31 MP2": -1,
		"Mali-G68 MC4": 0, "Mali-G76 MP12": 1, "Mali-G615 MC6": 0, "Mali-G720 MC7": 1, "Immortalis-G925": 1, "Samsung Xclipse 940": 1,
		"PowerVR B-Series BXM-8-256": -1, "": 0}
	var wrong := []
	for gpu: String in tiers:
		if PerfGovernor.gpu_tier(gpu) != int(tiers[gpu]):
			wrong.append(gpu)
	_check(wrong.is_empty(), "GPU classes from the driver's name (wrong: %s)" % [wrong])
	# The measured step at 60 FPS (16.7 ms a frame).
	var t := 1000.0 / 60.0
	_check(PerfGovernor.refine_level(1, _frames(60, t), 5.0, t) == 2, "frames on target with the CPU and GPU idle most of the time: a level up")
	_check(PerfGovernor.refine_level(2, _frames(60, t), 5.0, t) == 2, "AUTO never goes past HIGH")
	_check(PerfGovernor.refine_level(1, _frames(60, t), 5.0, t, false) == 1, "a second measurement never goes up")
	_check(PerfGovernor.refine_level(1, _frames(60, t), 0.0, t) == 1 and PerfGovernor.refine_level(1, _frames(60, t), 12.0, t) == 1,
		"no level up without clear room (or when the driver does not tell)")
	_check(PerfGovernor.refine_level(2, _frames(60, t * 1.25), 15.0, t) == 1, "frames a quarter too long: a level down")
	_check(PerfGovernor.refine_level(2, _frames(60, t * 1.8), 25.0, t) == 0, "far too slow: two levels down")
	_check(PerfGovernor.refine_level(1, _frames(52, t) + _frames(8, t * 2.5), 5.0, t) == 0, "one frame in ten over twice the target: a level down")
	_check(PerfGovernor.refine_level(0, _frames(60, t * 3.0), 40.0, t) == 0, "LOW is the floor")
	_check(PerfGovernor.refine_level(2, _frames(3, t * 3.0), 40.0, t) == 2, "too few frames tell nothing")
	_check(PerfGovernor.refine_level(1, _frames(60, 1000.0 / 30.0), 9.0, 1000.0 / 30.0) == 2, "at 30 FPS the budget is 33 ms a frame")
	# The flow (automated: nothing is saved and no device guess is made).
	var saved := Game.settings.duplicate(true)
	var saved_pending := Game.auto_graphics_pending
	var saved_at := Game.autotest
	Game.autotest = "unit"
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game.start_auto_graphics()
	_check(not Game.auto_graphics_pending and Game.settings.graphics == 1 and Game.settings.graphics_auto, "automated runs keep their level (no measuring)")
	Game.settings.graphics = 2
	Game.auto_graphics_pending = true        # as on a phone whose first guess was HIGH
	_check(Game.auto_graphics_first_pass(), "the first measurement may go up")
	Game.finish_auto_graphics(1)
	_check(Game.settings.graphics == 1 and Game.auto_graphics_pending and not Game.settings.graphics_auto_done and not Game.auto_graphics_first_pass(),
		"a lowered level is measured once more")
	Game.finish_auto_graphics(0)
	_check(Game.settings.graphics == 0 and not Game.auto_graphics_pending and Game.settings.graphics_auto_done, "the second answer is kept")
	Game.finish_auto_graphics(2)
	_check(Game.settings.graphics == 0, "nothing changes once AUTO is done")
	Game.start_auto_graphics()
	Game.auto_graphics_pending = true
	Game.settings.graphics = 1
	Game.finish_auto_graphics(2)
	_check(Game.settings.graphics == 2 and not Game.auto_graphics_pending and Game.settings.graphics_auto_done, "a raised level is kept at once")
	Game.start_auto_graphics()
	Game.auto_graphics_pending = true
	Game.stop_auto_graphics()
	Game.settings.graphics = 3
	Game.finish_auto_graphics(0)
	_check(Game.settings.graphics == 3 and not Game.settings.graphics_auto, "a level picked by hand stops AUTO's measuring")
	var file: Dictionary = JSON.parse_string(JSON.stringify({"settings_version": 5, "graphics": 2, "graphics_auto": true, "graphics_auto_done": true}))
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings(file)
	_check(Game.settings.graphics == 2 and Game.settings.graphics_auto_done == true, "AUTO's measured level is kept in the settings file")
	Game.settings = saved
	Game.auto_graphics_pending = saved_pending
	Game.autotest = saved_at
	Game.apply_settings()


## n frame times of ms each.
func _frames(n: int, ms: float) -> PackedFloat32Array:
	var a := PackedFloat32Array()
	for i in n:
		a.append(ms)
	return a


## Dynamic resolution, driven with modelled frame times (no viewport): it settles where the frames
## fit, never below the floor or above the level's own scale, holds in the first second of a round,
## on a single long frame and in the band between its thresholds, undoes a step down that did not
## help, and backs off after a step up that had to be undone.
func _test_perf_governor() -> void:
	var t60 := 1.0 / 60.0
	_near(PerfGovernor.target_fps(60, 60.0), 60.0, "60 FPS on a 60 Hz screen")
	_near(PerfGovernor.target_fps(90, 60.0), 60.0, "a 90 FPS cap on a 60 Hz screen runs at 60")
	_near(PerfGovernor.target_fps(120, 120.0), 120.0, "120 FPS on a 120 Hz screen")
	_near(PerfGovernor.target_fps(30, 120.0), 30.0, "a lower frame cap is the target")
	_near(PerfGovernor.target_fps(60, NAN), 60.0, "an unknown refresh rate counts as 60 Hz")
	_near(PerfGovernor.target_fps(0, 144.0), 144.0, "no frame cap: the screen's rate")
	var g := PerfGovernor.new()
	g.target_s = t60
	# GPU-bound (25 ms at full size, growing with the pixels): it settles at 0.85 (18 ms, in the band).
	g.reset(1.0)
	var r := _govern(g, func(s: float) -> float: return maxf(0.010, 0.025 * s * s), 40.0)
	_near(float(r.scale), 0.85, "GPU-bound frames: the 3D scale steps down to where they fit")
	_near(float(r.lowest), 0.85, "... and no lower")
	g.reset(1.0)
	r = _govern(g, func(s: float) -> float: return 0.06 * s * s, 60.0)
	_near(float(r.lowest), PerfGovernor.FLOOR, "a very slow GPU: down to the floor, never below")
	# CPU-bound: a step down does not help, so it is undone and lowering pauses.
	g.reset(1.0)
	r = _govern(g, func(_s: float) -> float: return 0.022, 60.0)
	_check(float(r.lowest) >= 0.949 and float(r.below) < 0.2,
		"CPU-bound frames: a step down that does not help is undone (lowest %.2f, lowered %.0f %% of the time)" % [r.lowest, float(r.below) * 100.0])
	# Room to spare: back up one slow step at a time to the level's own scale, never above it.
	g.reset(0.85)
	g.scale = 0.6
	r = _govern(g, func(_s: float) -> float: return t60, 60.0)
	_near(float(r.scale), 0.85, "frames on target: back up to the level's own scale")
	_check(float(r.highest) <= 0.851 and int(r.raises) == 5, "0.05 at a time, never above it (%d steps)" % r.raises)
	# Hysteresis: frames between FAST and SLOW x the target change nothing.
	g.reset(1.0)
	g.scale = 0.8
	r = _govern(g, func(_s: float) -> float: return t60 * 1.1, 60.0)
	_check(is_equal_approx(float(r.scale), 0.8) and float(r.lowest) >= 0.799 and int(r.raises) == 0, "frames 10 % over the target: no change")
	# A step up that has to be undone: the next try waits twice as long (no pumping).
	g.reset(1.0)
	g.scale = 0.9
	r = _govern(g, func(s: float) -> float: return t60 if s <= 0.901 else 0.02, 150.0)
	_check(int(r.raises) <= 4 and float(r.highest) <= 0.951 and float(r.lowest) >= 0.899, "a step up that is too much backs off (%d tries in 150 s)" % r.raises)
	g.reset(1.0)
	r = _govern(g, func(_s: float) -> float: return 0.025, 10.0, 0.5)
	_check(is_equal_approx(float(r.scale), 1.0), "nothing changes in the first second of a round")
	g.reset(1.0)
	_check(is_equal_approx(g.advance(2.0, 99.0), 1.0) and is_equal_approx(g.advance(0.6, 99.0), 1.0) and g._avg == 0.0,
		"a load or a pause (one long frame) is left out")
	g.free()


## Runs a governor on frames from model(scale) -> seconds for `seconds`, `round_t` s into the round
## (99: mid-round): the final, lowest and highest scale, the share of the time below the ceiling and
## the steps up.
func _govern(g: PerfGovernor, model: Callable, seconds: float, round_t := 99.0) -> Dictionary:
	var t := 0.0
	var below := 0.0
	var out := {"lowest": g.scale, "highest": g.scale, "raises": 0}
	while t < seconds:
		var dt: float = model.call(g.scale)
		var was := g.scale
		g.advance(dt, round_t)
		if g.scale > was + 0.001:
			out.raises = int(out.raises) + 1
		out.lowest = minf(float(out.lowest), g.scale)
		out.highest = maxf(float(out.highest), g.scale)
		if g.scale < g.ceiling - 0.001:
			below += dt
		t += dt
	out.scale = g.scale
	out.below = below / t
	return out


func _test_modes() -> void:
	var saved := Game.settings.duplicate(true)
	_check(Game.MODE_NAMES.size() == 2 and Game.MODE_NAMES.training == "TRAINING GROUND" and Game.MODE_NAMES.lonewolf == "LONE WOLF",
		"two modes: TRAINING GROUND and LONE WOLF")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	_check(Game.DEFAULT_MODE == "training" and Game.DEFAULT_SETTINGS.mode == "training" and Game.mode == "training",
		"TRAINING GROUND is the default (START plays a bot match)")
	Game.mode = "lonewolf"
	_check(Game.mode == "lonewolf" and Game.settings.mode == "lonewolf" and Game.mode_name() == "LONE WOLF", "the mode is kept as a setting")
	Game.mode = "royale"
	_check(Game.mode == "training" and Game.mode_name() == "TRAINING GROUND", "an unknown mode sets TRAINING GROUND")
	_check(Game.mode_name("lonewolf") == "LONE WOLF" and Game.mode_name("nope") == "TRAINING GROUND", "a given mode's name")
	for m: String in Game.MODE_NAMES:
		Game.mode = m
		_check(Game.mode == m and Game.mode_name() == Game.MODE_NAMES[m] and Game.mode_name(m) == Game.MODE_NAMES[m]
			and Game.mode_name().length() > 0, "mode_name() covers %s" % m)
		_check((Game.DEFAULT_PROFILE.modes as Dictionary).has(m), "the profile keeps numbers for %s" % m)
	Game.settings = saved
	_test_rounds_to_win()
	_test_mode_counters()
	_test_match_card()
	_test_start_screens()


## "FIRST TO n": 5, a custom room's own number online (1-7), LW_ROUNDS_TO_WIN in test runs.
func _test_rounds_to_win() -> void:
	var saved: Dictionary = Game.room_rules
	var env := OS.get_environment("LW_ROUNDS_TO_WIN")
	var base := maxi(int(env), 1) if env != "" else Game.ROUNDS_TO_WIN
	Game.room_rules = {}
	_check(Game.ROUNDS_TO_WIN == 5 and Game.rounds_to_win() == base and Game.rounds_to_win(true) == base,
		"a plain match is first to %d" % base)
	Game.room_rules = {"rounds": 3}
	_check(Game.rounds_to_win(true) == 3 and Game.rounds_to_win(false) == base, "a custom room's rounds count online only")
	Game.room_rules = {"rounds": 99}
	_check(Game.rounds_to_win(true) == 7, "a room plays first to 7 at most")
	Game.room_rules = {"rounds": -2}
	_check(Game.rounds_to_win(true) == 1, "a room plays first to 1 at least")
	Game.room_rules = saved


## count_match / record_match count the totals and the match's own mode (profile.modes).
func _test_mode_counters() -> void:
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	var saved_result: Dictionary = Game.last_result
	var at := Game.autotest
	Game.autotest = "unit"          # nothing is written to user://
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	Game.count_match("training")
	Game.record_match({"won": true, "kills": 3, "xp": 200, "mode_id": "training", "mode": "TRAINING GROUND"})
	Game.count_match("lonewolf")
	Game.record_match({"won": false, "kills": 1, "xp": 60, "mode_id": "lonewolf", "mode": "LONE WOLF"})
	Game.count_match("lonewolf")
	Game.record_match({"won": true, "kills": 2, "xp": 300, "mode_id": "lonewolf"})
	var p := Game.profile
	_check(int(p.matches) == 3 and int(p.wins) == 2 and int(p.kills) == 6 and int(p.xp) == 560, "the totals count every mode")
	_check(p.modes.training == {"matches": 1, "wins": 1, "kills": 3}, "TRAINING GROUND counts its own match, win and kills")
	_check(p.modes.lonewolf == {"matches": 2, "wins": 1, "kills": 3}, "LONE WOLF counts its own matches, win and kills")
	Game.count_match("royale")
	Game.record_match({"won": true, "kills": 1, "xp": 10, "mode_id": "royale"})
	_check(p.modes.training == {"matches": 2, "wins": 2, "kills": 4} and int(p.matches) == 4, "an unknown mode counts as TRAINING GROUND")
	Game._sanitize_profile()
	_check(Game.profile.modes.lonewolf == {"matches": 2, "wins": 1, "kills": 3}, "the per-mode numbers survive the save check")
	Game.profile = saved_profile
	Game.last_result = saved_result
	Game.autotest = at


## The match loading card: TRAINING GROUND (bot or dummy) or LONE WOLF online, FIRST TO n, and an
## online match never reads as a bot match.
func _test_match_card() -> void:
	var bot := Loading.match_info(false, "", false, 1, 5)
	_check(bot.mode == "TRAINING GROUND" and bot.chips == ["FIRST TO 5", "1 VS BOT", "BOT: NORMAL"], "bot match card: %s" % str(bot.chips))
	var hard := Loading.match_info(false, "", false, 2, 1)
	_check(hard.chips == ["FIRST TO 1", "1 VS BOT", "BOT: HARD"], "the card shows the real round count and level")
	var dummy := Loading.match_info(false, "", true, 1, 5)
	_check(dummy.mode == "TRAINING GROUND" and "TARGET DUMMY" in dummy.chips and not "1 VS BOT" in dummy.chips, "target dummy card")
	var online := Loading.match_info(true, "VIPER", false, 1, 3)
	_check(online.mode == "LONE WOLF" and online.chips == ["FIRST TO 3", "1 VS 1 ONLINE", "VS VIPER"], "online card: %s" % str(online.chips))
	var online_dummy := Loading.match_info(true, "VIPER", true, 2, 5)
	var words := " ".join(PackedStringArray(online_dummy.chips))
	_check(online_dummy.mode == "LONE WOLF" and not "BOT" in words and not "DUMMY" in words, "an online match never shows a bot or the dummy")


## The start screens (the reference's conventions): the studio mark is a plain fade in, a hold under a
## second and a cut to black; the loading percent never runs back and never reads 100; the boot line
## reads LOADING..., the percent, the last status; the way from launch to the next screen is no
## longer than 1.11.0's (its 2.4 s sting, then its boot screen's 0.4 s fade out).
func _test_start_screens() -> void:
	_check(IntroSting.mark_alpha(0.0) == 0.0 and is_equal_approx(IntroSting.mark_alpha(IntroSting.FADE_IN * 0.5), 0.5)
		and IntroSting.mark_alpha(IntroSting.FADE_IN) == 1.0 and IntroSting.mark_alpha(IntroSting.HOLD_END - 0.01) == 1.0
		and IntroSting.mark_alpha(IntroSting.HOLD_END) == 0.0 and IntroSting.FADE_IN <= 0.35
		and IntroSting.HOLD_END - IntroSting.FADE_IN < 1.0 and IntroSting.LENGTH > IntroSting.HOLD_END,
		"the studio mark: a plain fade in, a hold under a second, a cut to black, a black gap")
	_check(Loading.pct_text(0.0) == "0%" and Loading.pct_text(0.5) == "50%" and Loading.pct_text(0.999) == "99%"
		and Loading.pct_text(1.0) == "99%" and Loading.pct_text(1.4) == "99%" and Loading.pct_text(-0.3) == "0%",
		"a loading percent reads 0..99, never 100")
	_check(Loading.step_progress(0.6, 0.2, 0.016, 10.0) == 0.6 and Loading.step_progress(0.2, 0.6, 0.016, 10.0) > 0.2,
		"the shown progress follows its goal up and never back")
	_check(Loading.boot_text(0.0, 0.0, false) == "LOADING..." and Loading.boot_text(Loading.LOADING_S * 0.5, 0.4, false) == "LOADING..."
		and Loading.boot_text(0.8, 0.42, false) == "42%" and Loading.boot_text(2.0, 0.99, true) == Loading.LAST_STATUS,
		"the boot line: LOADING..., the percent, the last status")
	# A boot whose loads report a little less now and then (never back on screen); the files in at 2.0 s.
	var dt := 1.0 / 60.0
	var shown := 0.0
	var vis := 0.0
	var texts: Array[String] = []
	var last := -1
	var back := false
	var t := 0.0
	var done_at := -1.0
	while t < 8.0 and done_at < 0.0:
		t += dt
		if t >= IntroSting.LENGTH:
			vis += dt
		var target := minf(1.0, t / 2.0) - (0.05 if int(t * 10.0) % 3 == 0 and t < 2.0 else 0.0)
		shown = Loading.boot_step(shown, target, vis, dt)
		var line := Loading.boot_text(vis, shown, false)
		if line.ends_with("%"):
			back = back or line.to_int() < last
			last = line.to_int()
		if texts.is_empty() or (texts[-1] != line and not (texts[-1].ends_with("%") and line.ends_with("%"))):
			texts.append(line)
		if Loading.boot_complete(shown, target, vis):
			done_at = t
	_check(texts.size() == 2 and texts[0] == "LOADING..." and texts[1].ends_with("%") and not back and last <= 99 and done_at > 0.0,
		"a boot reads LOADING... then a percent that never runs back (%s, last %d%%)" % [texts, last])
	# Launch to the next screen with the files already in (a warm start): no longer than 1.11.0's.
	var now_s := _boot_seconds(func(_t: float) -> float: return 1.0)
	var old_s := _old_boot_seconds(func(_t: float) -> float: return 1.0)
	_check(now_s <= old_s and now_s > IntroSting.LENGTH + Loading.VISIBLE_MIN,
		"a warm start leaves the boot screen after %.2fs (1.11.0: %.2fs)" % [now_s, old_s])
	# ...and with files that take 2.6 s (this desktop's cold boot).
	now_s = _boot_seconds(func(x: float) -> float: return minf(1.0, x / 2.6))
	old_s = _old_boot_seconds(func(x: float) -> float: return minf(1.0, x / 2.6))
	_check(now_s <= old_s, "a slower load leaves the boot screen after %.2fs (1.11.0: %.2fs)" % [now_s, old_s])


## Seconds from launch until the boot screen cuts away, for loads that are `target.call(t)` done.
func _boot_seconds(target: Callable) -> float:
	var dt := 1.0 / 60.0
	var shown := 0.0
	var vis := 0.0
	var t := 0.0
	while t < 20.0:
		t += dt
		if t >= IntroSting.LENGTH:
			vis += dt
		var goal: float = target.call(t)
		shown = Loading.boot_step(shown, goal, vis, dt)
		if Loading.boot_complete(shown, goal, vis):
			return t + Loading.STATUS_S
	return 99.0


## The same for 1.11.0's boot (its constants: a 2.4 s sting, a 2.4 s floor at rate 6 to 0.985, a 0.4 s
## fade out), the baseline the start must not grow past.
func _old_boot_seconds(target: Callable) -> float:
	var dt := 1.0 / 60.0
	var shown := 0.0
	var t := 0.0
	while t < 20.0:
		t += dt
		var goal: float = target.call(t)
		shown = maxf(shown, lerpf(shown, minf(goal, clampf(t / 2.4, 0.0, 1.0)), minf(1.0, dt * 6.0)))
		if goal >= 1.0 and t >= 2.4 and shown > 0.985:
			return maxf(t, 2.4) + 0.4
	return 99.0


## The profile keys of version 2 (guest login, profile page, numbers per mode, friend requests,
## recent players, blocks): defaults, sanitising, limits and the signature over all of them.
func _test_profile_keys() -> void:
	var saved_profile := Game.profile.duplicate(true)
	var d: Dictionary = Game.DEFAULT_PROFILE
	var missing := ["profile_version", "guest_ok", "created", "avatar", "banner", "signature", "deaths", "headshots", "damage",
		"shots", "hits", "rounds_won", "rounds_lost", "time_played", "modes", "recent", "blocked", "friend_in",
		"friend_out", "withdrawn"].filter(func(k: String) -> bool: return not d.has(k))
	_check(missing.is_empty(), "the profile has the new keys (missing %s)" % [missing])
	_check(d.profile_version == Game.PROFILE_VERSION and d.guest_ok == false and d.created == 0 and d.avatar == "emblem"
		and d.banner == "default" and d.signature == "" and d.recent.is_empty() and d.blocked.is_empty()
		and d.friend_in.is_empty() and d.friend_out.is_empty() and d.withdrawn.is_empty(), "the new profile keys start empty")
	_check(Game.PROFILE_COUNTERS.all(func(k: String) -> bool: return d[k] == 0)
		and Game.RECORD_MODES.keys().all(func(m: String) -> bool: return d.modes[m] == {"matches": 0, "wins": 0, "kills": 0}),
		"every counter starts at 0, per mode too")
	var avatars := Game.avatar_ids()
	_check("emblem" in avatars and CharacterModel.BUNDLE_INFO.all(func(b: Dictionary) -> bool: return String(b.id) in avatars)
		and Game.AVATAR_ART.all(func(a: String) -> bool: return a in avatars) and avatars[0] == "emblem",
		"avatars: the emblem first, the drawn pictures and every outfit's portrait")
	var seen := {}
	for a: String in avatars:
		seen[a] = true
	var drawn_ok := Game.AVATAR_ART.size() >= 8
	for a: String in Game.AVATAR_ART:
		drawn_ok = drawn_ok and CharacterModel.bundle_info(a).id != a and LobbyProfile.AVATAR_NAMES.has(a) \
			and LobbyProfile.avatar_name(a) == LobbyProfile.AVATAR_NAMES[a]
	_check(seen.size() == avatars.size() and drawn_ok,
		"every picture id is used once, a drawn picture is no outfit's id and has its name")
	var banner_ids := {}
	var banners_named := true
	for b: String in Game.BANNERS:
		banner_ids[b] = true
		banners_named = banners_named and LobbyProfile.BANNER_NAMES.has(b) and LobbyProfile.banner_name(b) == LobbyProfile.BANNER_NAMES[b]
	_check(banner_ids.size() == Game.BANNERS.size() and Game.BANNERS.size() >= 12 and Game.BANNERS[0] == "default" and banners_named,
		"every name card id is used once, the default first, each with its name")
	var ids := []
	for i in 70:
		ids.append(("player%d" % i).sha256_text().left(32))
	_check(Game.is_player_id(ids[0]) and not Game.is_player_id(String(ids[0]).left(31)) and not Game.is_player_id("z".repeat(32))
		and not Game.is_player_id(42), "player ids are 32 hex characters")
	_check(Game.clean_text("  Hi, [b]you[/b]!  ", 30) == "HI BYOUB" and Game.clean_text("abcdefgh", 5) == "ABCDE",
		"typed text keeps the name characters, up to a length")
	# Out-of-range and malformed values (an edited save, a bug) are repaired.
	var recent := []
	recent.append({"id": "not-an-id", "name": "X", "t": 1})
	for i in 25:
		recent.append({"id": ids[i], "name": "  foe %d!" % i, "t": 1700000000 + i})
	recent.insert(2, {"id": ids[0], "name": "AGAIN", "t": 5})     # the same player again: only the newer entry stays
	recent.append("junk")
	var reqs := {"bad": {"name": "X", "t": 1}, ids[65]: "not a dict"}
	for i in 60:
		reqs[ids[i]] = {"name": "asker %d" % i, "t": -5 if i == 0 else 1700000000}
	var pals := {}
	for i in 55:
		pals[ids[i]] = {"name": "pal %d" % i}
	Game.profile = d.duplicate(true)
	Game.profile.merge({"guest_ok": "yes", "created": -9, "avatar": "dragon", "banner": "gold",
		"signature": "  [b]Hello[/b] world: the very best player of all time!! ", "deaths": -1, "damage": 3.7,
		"shots": 10, "hits": 25, "headshots": 40, "time_played": -60, "rounds_won": 4.0, "rounds_lost": 2,
		"modes": {"training": {"matches": 3, "wins": 9, "kills": -2}, "battle": {"matches": 5}},
		"recent": recent, "blocked": ids.slice(0, 60) + [ids[0], "zz", 42], "friend_in": reqs, "friend_out": reqs.duplicate(true),
		"friends": pals, "withdrawn": [ids[3], 7, "zz", ids[3]] + ids.slice(4, 60)}, true)
	Game._sanitize_profile()
	var p := Game.profile
	_check(p.guest_ok == false and p.created == 0 and p.avatar == "emblem" and p.banner == "default",
		"profile: a wrong flag, time, avatar or banner falls back")
	_check(p.signature == "BHELLOB WORLD THE VERY BEST PL", "profile: the signature keeps name characters, 30 at most (%s)" % p.signature)
	_check(p.deaths == 0 and p.damage == 3 and typeof(p.damage) == TYPE_INT and p.time_played == 0 and p.rounds_won == 4
		and typeof(p.rounds_won) == TYPE_INT and p.rounds_lost == 2, "profile: counters are whole numbers, never negative")
	_check(p.hits == 10 and p.headshots == 10, "profile: hits never exceed shots, headshots never exceed hits")
	_check(p.modes.keys() == Game.RECORD_MODES.keys() and p.modes.training == {"matches": 3, "wins": 3, "kills": 0}
		and p.modes.lonewolf == {"matches": 0, "wins": 0, "kills": 0}, "profile: one set of numbers per mode, wins never above matches")
	_check(p.recent.size() == Game.MAX_RECENT and p.recent[0] == {"id": ids[0], "name": "FOE 0", "t": 1700000000}
		and p.recent[1].id == ids[1] and p.recent[19].id == ids[19], "profile: 20 recent players at most, newest first, each once")
	_check(p.blocked.size() == Game.MAX_BLOCKED and p.blocked.map(func(e: Dictionary) -> String: return e.id) == ids.slice(0, 50)
		and p.blocked[0] == {"id": ids[0], "name": "", "t": 0}, "profile: 50 blocks at most, valid ids each once; a bare id is a block without a name")
	_check(p.withdrawn == ids.slice(3, 53), "profile: 50 requests to delete at most, valid ids each once (%d)" % p.withdrawn.size())
	for k in ["friend_in", "friend_out"]:
		var r: Dictionary = p[k]
		_check(r.size() == Game.MAX_REQUESTS and r.has(ids[0]) and not r.has("bad") and not r.has(ids[65]) and not r.has(ids[50])
			and r[ids[0]] == {"name": "ASKER 0", "t": 0} and r[ids[1]].t == 1700000000, "profile: %s keeps 50 valid requests" % k)
	_check(p.friends.size() == Game.MAX_FRIENDS and p.friends[ids[0]] == {"name": "PAL 0"}, "profile: 50 friends at most")
	Game.profile.blocked = [{"id": ids[1], "name": "  rude guy! ", "t": 1700000000}, {"id": ids[1], "name": "AGAIN"}, {"id": "zz"},
		{"name": "X"}, ids[2], 42, {"id": ids[3], "name": 5, "t": -4}]
	Game._sanitize_profile()
	_check(Game.profile.blocked == [{"id": ids[1], "name": "RUDE GUY", "t": 1700000000}, {"id": ids[2], "name": "", "t": 0},
		{"id": ids[3], "name": "", "t": 0}], "profile: a block keeps a cleaned name and its time (%s)" % str(Game.profile.blocked))
	Game.profile.avatar = "royal"
	Game._sanitize_profile()
	_check(Game.profile.avatar == "royal", "an outfit's portrait is a valid avatar")
	var kept := true
	for a: String in Game.AVATAR_ART:
		Game.profile.avatar = a
		Game._sanitize_profile()
		kept = kept and Game.profile.avatar == a
	for b: String in Game.BANNERS:
		Game.profile.banner = b
		Game._sanitize_profile()
		kept = kept and Game.profile.banner == b
	_check(kept, "every drawn picture and every banner is kept when a saved profile loads")
	# The signature covers the new keys too.
	Game.profile = d.duplicate(true)
	Game.profile.merge({"guest_ok": true, "recent": [{"id": ids[1], "name": "RIVAL", "t": 1700000000}], "blocked": [ids[2]]}, true)
	Game.profile.modes.training.wins = 1
	Game.profile.modes.training.matches = 2
	var parsed: Dictionary = JSON.parse_string(JSON.stringify(Guard.sign_dict(Game.profile), "\t"))
	_check(Guard.verify_dict(parsed).ok, "a profile with the new keys verifies after a JSON round trip")
	var edits := {
		"per-mode wins": func(x: Dictionary) -> void: x.modes.training.wins = 2,
		"recent players": func(x: Dictionary) -> void: x.recent[0].name = "FAKE",
		"blocks": func(x: Dictionary) -> void: (x.blocked as Array).clear(),
		"requests to delete": func(x: Dictionary) -> void: (x.withdrawn as Array).append(ids[4]),
		"friend requests": func(x: Dictionary) -> void: x.friend_in[ids[3]] = {"name": "X", "t": 1},
		"guest login": func(x: Dictionary) -> void: x.guest_ok = false,
	}
	for what: String in edits:
		var copy: Dictionary = parsed.duplicate(true)
		(edits[what] as Callable).call(copy)
		_check(not Guard.verify_dict(copy).ok, "the signature covers the %s" % what)
	# The first save stamps the creation time, later ones keep it (autotest set: nothing is written).
	var at := Game.autotest
	Game.autotest = "unit"
	Game.save_profile()
	var created := int(Game.profile.created)
	Game.save_profile()
	Game.autotest = at
	_check(created > 1600000000 and int(Game.profile.created) == created, "the first save stamps \"created\", later ones keep it")
	Game.profile = saved_profile


## Saved profiles through the real load path (signature, migration, merge, sanitising): from
## version 1, from version 2 (before HISTORY), version 3, and an edited one.
func _test_profile_migration() -> void:
	var saved_profile := Game.profile.duplicate(true)
	var friend_id := "friend".sha256_text().left(32)
	var old := {"name": "Old Timer", "bundle": "neon", "matches": 12, "wins": 5, "kills": 30, "xp": 2400, "name_set": true,
		"friends": {friend_id: {"name": "BUDDY"}}}
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var ok := Game._apply_saved_profile(_as_saved(old))
	var p := Game.profile
	_check(ok and p.guest_ok == true and p.name_set == true, "an old profile whose player chose a name skips the guest login")
	_check(p.name == "OLD TIMER" and p.bundle == "neon" and p.matches == 12 and p.wins == 5 and p.kills == 30 and p.xp == 2400
		and p.friends == {friend_id: {"name": "BUDDY"}}, "an old profile keeps its progress, outfit and friends")
	_check(p.modes.training == {"matches": 12, "wins": 5, "kills": 30} and p.modes.lonewolf == {"matches": 0, "wins": 0, "kills": 0},
		"an old profile's totals become TRAINING GROUND's numbers")
	_check(p.profile_version == Game.PROFILE_VERSION and p.avatar == "emblem" and p.signature == "" and p.recent.is_empty()
		and p.friend_in.is_empty() and p.created == 0 and p.deaths == 0, "an old profile gets the new keys' defaults")
	_check(typeof(p.matches) == TYPE_INT and typeof(p.modes.training.wins) == TYPE_INT, "numbers read from JSON are whole numbers again")
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	Game._apply_saved_profile(_as_saved({"name": "ROOKIE", "matches": 1, "name_set": false}))
	_check(Game.profile.guest_ok == false and Game.profile.modes.training.matches == 1, "an old profile without a chosen name still gets the guest login")
	# A version 2 profile (from before HISTORY) keeps every key and starts with an empty HISTORY.
	var v2: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	v2.merge({"name": "NEW ONE", "name_set": true, "guest_ok": false, "created": 1780000000, "avatar": "royal", "signature": "GG",
		"matches": 9, "wins": 4, "kills": 11, "xp": 900, "deaths": 7, "headshots": 3, "damage": 1800, "shots": 120, "hits": 40,
		"rounds_won": 20, "rounds_lost": 15, "time_played": 3600,
		"modes": {"training": {"matches": 6, "wins": 3, "kills": 8}, "lonewolf": {"matches": 3, "wins": 1, "kills": 2}},
		"recent": [{"id": "r".sha256_text().left(32), "name": "RIVAL", "t": 1780000100}], "blocked": ["b".sha256_text().left(32)],
		"friend_in": {"i".sha256_text().left(32): {"name": "ASKER", "t": 1780000200}},
		"friend_out": {"o".sha256_text().left(32): {"name": "ASKED", "t": 1780000300}}, "friends": {friend_id: {"name": "BUDDY"}}}, true)
	v2.profile_version = 2
	v2.erase("history")
	var v3: Dictionary = v2.duplicate(true)
	v3.profile_version = 3
	v3.history = []
	# (a profile from before DUO / SQUAD loads their numbers as zeros: Game.RECORD_MODES)
	v3.modes.merge({"duo": {"matches": 0, "wins": 0, "kills": 0}, "squad": {"matches": 0, "wins": 0, "kills": 0}})
	v3.blocked = [{"id": "b".sha256_text().left(32), "name": "", "t": 0}]       # a bare id is a block without a name
	_check(Game.PROFILE_VERSION == 3 and Game.DEFAULT_PROFILE.history == [], "version 3: a new profile has an empty HISTORY")
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	ok = Game._apply_saved_profile(_as_saved(v2))
	_check(ok and Game.profile == v3, "a version 2 profile keeps every key and gets an empty HISTORY")
	var odd: Dictionary = v2.duplicate(true)
	odd.history = [{"result": "won", "mode": "training", "enemy": "BOT REX", "id": "", "score": 5, "enemy_score": 0, "kills": 5,
		"damage": 900, "headshots": 2, "t": 1780000400}]
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	ok = Game._apply_saved_profile(_as_saved(odd))
	_check(ok and (Game.profile.history as Array).is_empty(), "the migration to version 3 starts HISTORY empty, whatever the old save holds")
	# A version 3 profile loads back exactly, its HISTORY included.
	v3.history = odd.history.duplicate(true)
	v3.history.append({"result": "draw", "mode": "lonewolf", "enemy": "RIVAL", "id": "r".sha256_text().left(32), "score": 4,
		"enemy_score": 4, "kills": 4, "damage": 912, "headshots": 1, "t": 1780000300})
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	ok = Game._apply_saved_profile(_as_saved(v3))
	_check(ok and Game.profile == v3, "a version 3 profile loads back exactly (HISTORY kept, no second migration)")
	# An edited save is still rejected: only the name is kept, and the edit is flagged.
	var flags_before := Guard.flags.size()
	var edited := _as_saved(v2)
	edited.xp = 999999
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	ok = Game._apply_saved_profile(edited)
	_check(not ok and Game.profile.name == "NEW ONE" and Game.profile.xp == 0 and Game.profile.guest_ok == false
		and Game.profile.modes.lonewolf.matches == 0 and Guard.flags.has("save"), "an edited profile is rejected, only its name is kept")
	Guard.flags.resize(flags_before)
	Game.profile = saved_profile


## PROFILE's CAREER numbers (LobbyProfile.career_stats): counts, rates and averages, and "-" (no
## division by zero) while there is nothing to divide by; junk values count as 0.
func _test_career() -> void:
	var z := _career(Game.DEFAULT_PROFILE)
	_check(z.size() == 14 and z.matches == "0" and z.wins == "0" and z.kills == "0" and z.deaths == "0" and z.headshots == "0"
		and z.damage == "0" and z.rounds_won == "0" and z.rounds_lost == "0" and z.time_played == "0M", "CAREER of a new player: every count is 0")
	_check(z.win_rate == "-" and z.kd == "-" and z.headshot_rate == "-" and z.accuracy == "-" and z.avg_damage == "-",
		"CAREER of a new player: no rate or average without data (%s)" % str(z))
	var p: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	p.merge({"matches": 48, "wins": 29, "kills": 151, "deaths": 97, "headshots": 63, "hits": 702, "shots": 1880, "damage": 61234,
		"time_played": 30250, "rounds_won": 178, "rounds_lost": 131}, true)
	var n := _career(p)
	_check(n.matches == "48" and n.win_rate == "60.4%" and n.kd == "1.56" and n.headshot_rate == "9.0%" and n.accuracy == "37.3%",
		"CAREER rates: wins per match, kills per death, headshots per hit, hits per shot (%s)" % str(n))
	_check(n.damage == "61,234" and n.avg_damage == "1,276" and n.time_played == "8H 24M" and n.rounds_won == "178" and n.rounds_lost == "131",
		"CAREER totals and the average damage per match (%s, %s, %s)" % [n.damage, n.avg_damage, n.time_played])
	p.merge({"matches": 3, "wins": 0, "kills": 5, "deaths": 0, "shots": 0, "hits": 0, "headshots": 0, "damage": 0}, true)
	n = _career(p)
	_check(n.kd == "5.00" and n.accuracy == "-" and n.headshot_rate == "-" and n.win_rate == "0.0%" and n.avg_damage == "0",
		"CAREER with zeros on one side: K/D before the first death, no shots, no wins (%s)" % str(n))
	n = _career({"matches": "lots", "wins": -4, "kills": null, "hits": 9, "shots": 3, "time_played": [1]})
	_check(n.matches == "0" and n.wins == "0" and n.win_rate == "-" and n.kills == "0" and n.accuracy == "100.0%" and n.time_played == "0M",
		"CAREER reads junk as 0 and keeps a rate within 100 %% (%s)" % str(n))
	p.modes = {"training": {"matches": 6, "wins": 3, "kills": 8}}
	_check(LobbyProfile.mode_stats(p, "training") == {"matches": 6, "wins": 3, "kills": 8}
		and LobbyProfile.mode_stats(p, "lonewolf") == {"matches": 0, "wins": 0, "kills": 0}
		and LobbyProfile.mode_stats({"modes": 7}, "training") == {"matches": 0, "wins": 0, "kills": 0}, "CAREER's row per mode, 0 when missing")
	_check(LobbyProfile.play_time(59) == "0M" and LobbyProfile.play_time(3600) == "1H 00M" and LobbyProfile.play_time(-5) == "0M"
		and LobbyProfile.thousands(1234567) == "1,234,567" and LobbyProfile.thousands(999) == "999" and LobbyProfile.thousands(1000) == "1,000",
		"time played and thousands separators")
	var now := 1790000000
	_check(LobbyProfile.time_ago(0, now) == "" and LobbyProfile.time_ago(now - 30, now) == "JUST NOW"
		and LobbyProfile.time_ago(now - 300, now) == "5 MIN AGO" and LobbyProfile.time_ago(now - 7200, now) == "2 H AGO"
		and LobbyProfile.time_ago(now - 86400, now) == "1 DAY AGO" and LobbyProfile.time_ago(now - 3 * 86400, now) == "3 DAYS AGO"
		and LobbyProfile.time_ago(now + 500, now) == "JUST NOW", "how long ago a match was")
	_check(LobbyProfile.since_text(1780000000, now).begins_with("PLAYING SINCE ") and LobbyProfile.since_text(1780000000, now).ends_with(" 2026")
		and LobbyProfile.since_text(0, now) == LobbyProfile.since_text(now, now), "PLAYING SINCE: the first save's date (today before it)")


## career_stats as {key: shown value}.
func _career(p: Dictionary) -> Dictionary:
	var out := {}
	for s: Array in LobbyProfile.career_stats(p):
		out[s[0]] = s[2]
	return out


## HISTORY: Game.record_match adds the match (newest first, Game.MAX_HISTORY at most) and the
## CAREER numbers; saved entries are checked like every saved key; the signature covers them.
func _test_history() -> void:
	var saved_profile := Game.profile.duplicate(true)
	var saved_result: Dictionary = Game.last_result
	var at := Game.autotest
	Game.autotest = "unit"          # nothing is written to user://
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var rival := "rival".sha256_text().left(32)
	Game.record_match({"won": true, "kills": 5, "damage": 1176, "headshots": 3, "xp": 330, "mode_id": "training", "enemy": "BOT VIPER",
		"score_player": 5, "score_bot": 2, "time": 412.5, "shots": 60, "hits": 28, "deaths": 2, "enemy_id": ""})
	Game.record_match({"won": false, "draw": true, "kills": 4, "damage": 912, "headshots": 1, "xp": 150, "mode_id": "lonewolf",
		"enemy": "night fox!", "score_player": 4, "score_bot": 4, "time": 380.0, "shots": 50, "hits": 20, "deaths": 4, "enemy_id": rival})
	var h: Array = Game.profile.history
	_check(h.size() == 2 and h[0].result == "draw" and h[0].mode == "lonewolf" and h[0].enemy == "NIGHT FOX" and h[0].id == rival
		and h[0].score == 4 and h[0].enemy_score == 4 and h[0].kills == 4 and h[0].damage == 912 and h[0].headshots == 1
		and h[1].result == "won" and h[1].mode == "training" and h[1].enemy == "BOT VIPER" and h[1].id == "" and h[1].score == 5
		and h[1].enemy_score == 2, "HISTORY keeps each match, newest first (%s)" % str(h))
	_check((h[0] as Dictionary).size() == 10 and int(h[0].t) > 1600000000, "a HISTORY entry: the ten keys, the time it ended")
	var p := Game.profile
	_check(p.deaths == 6 and p.headshots == 4 and p.damage == 2088 and p.shots == 110 and p.hits == 48 and p.rounds_won == 9
		and p.rounds_lost == 6 and p.time_played == 792 and p.wins == 1 and p.kills == 9, "record_match counts the CAREER numbers")
	_check(p.recent.size() == 1 and p.recent[0].id == rival and p.recent[0].name == "NIGHT FOX", "an online opponent becomes a recent player")
	# QUIT MATCH (Arena.record_left): HISTORY says LEFT, never a win; what was played counts.
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	Game.record_match({"won": true, "left": true, "kills": 1, "damage": 240, "xp": 0, "mode_id": "training", "enemy": "BOT ONYX",
		"score_player": 1, "score_bot": 0, "time": 95.0, "shots": 12, "hits": 6, "deaths": 0, "enemy_id": ""})
	h = Game.profile.history
	_check(h.size() == 1 and h[0].result == "left" and h[0].score == 1 and h[0].kills == 1 and Game.profile.wins == 0
		and Game.profile.modes.training.wins == 0 and Game.profile.kills == 1 and Game.profile.rounds_won == 1 and Game.profile.time_played == 95,
		"a match left with QUIT MATCH: HISTORY says LEFT, no win, what was played counts")
	Game.profile.history = [{"result": "left", "mode": "lonewolf", "enemy": "RIVAL"}]
	Game._sanitize_profile()
	_check(Game.profile.history.size() == 1 and Game.profile.history[0].result == "left", "a saved LEFT entry is kept")
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	Game.record_match({"won": false, "kills": 0, "mode_id": "training", "enemy": "BOT KAI", "shots": 5, "hits": 9, "headshots": 30})
	p = Game.profile
	_check(p.shots == 5 and p.hits == 5 and p.headshots == 5, "hits never above shots, headshots never above hits")
	for i in 25:
		Game.record_match({"won": i % 2 == 0, "kills": i % 3, "mode_id": "training", "enemy": "BOT %d" % i, "score_player": 1})
	h = Game.profile.history
	_check(h.size() == Game.MAX_HISTORY and h[0].enemy == "BOT 24" and h[19].enemy == "BOT 5" and h[0].result == "won"
		and h[1].result == "lost", "HISTORY keeps the last %d matches, newest first" % Game.MAX_HISTORY)
	# Saved entries are checked one by one: wrong ones are dropped, values clamped, names cleaned.
	var good := {"result": "lost", "mode": "lonewolf", "enemy": "RIVAL", "id": rival, "score": 2, "enemy_score": 5, "kills": 2,
		"damage": 537, "headshots": 1, "t": 1780000000}
	var saved := ["not a match", {"result": "champion"}, {"mode": "training"}, 42, good,
		{"result": "won", "mode": "royale", "enemy": "  [b]x[/b]  ", "id": "zz", "score": -3, "enemy_score": 500, "kills": 2.7,
			"damage": "a lot", "headshots": 1e9, "t": -5, "extra": "dropped"},
		{"result": "draw", "enemy": 42}]
	for i in 30:
		saved.append(good.duplicate())
	Game.profile.history = saved
	Game._sanitize_profile()
	h = Game.profile.history
	_check(h.size() == Game.MAX_HISTORY and h[0] == good, "saved HISTORY: unknown results dropped, %d entries at most" % Game.MAX_HISTORY)
	_check(h[1] == {"result": "won", "mode": "training", "enemy": "BXB", "id": "", "score": 0, "enemy_score": 99, "kills": 2, "damage": 0,
		"headshots": 9999, "t": 0}, "saved HISTORY: a bad mode, name, id or number is repaired (%s)" % str(h[1]))
	_check(h[2] == {"result": "draw", "mode": "training", "enemy": "PLAYER", "id": "", "score": 0, "enemy_score": 0, "kills": 0, "damage": 0,
		"headshots": 0, "t": 0}, "saved HISTORY: missing values are filled in")
	Game.profile.history = "nothing"
	Game._sanitize_profile()
	_check(Game.profile.history == [], "saved HISTORY that is not a list is emptied")
	# The signature covers HISTORY.
	Game.profile.history = [good.duplicate()]
	var parsed := _as_saved(Game.profile)
	_check(Guard.verify_dict(parsed).ok, "a profile with HISTORY verifies after a JSON round trip")
	var edited: Dictionary = parsed.duplicate(true)
	edited.history[0].kills = 40
	_check(not Guard.verify_dict(edited).ok, "the signature covers HISTORY")
	Game.profile = saved_profile
	Game.last_result = saved_result
	Game.autotest = at


## A profile as profile.json holds it: signed, then through JSON (numbers come back as floats).
func _as_saved(p: Dictionary) -> Dictionary:
	var d: Dictionary = JSON.parse_string(JSON.stringify(Guard.sign_dict(p), "\t"))
	return d


func _test_honour() -> void:
	var win := {"won": true, "hp_left": 20, "taken": 180, "headshots": 0}
	_check(ResultsScreen.honour(win) == "CLUTCH", "a win under 30 HP is a clutch")
	_check(ResultsScreen.honour({"won": false, "hp_left": 20, "taken": 180}) == "FIGHTER", "a draw with low HP is no clutch")
	_check(ResultsScreen.honour({"won": false, "hp_left": 0, "taken": 200}) == "FIGHTER", "a defeat is no clutch")
	_check(ResultsScreen.honour({"won": true, "hp_left": 20, "taken": 180, "headshots": 2}) == "SHARPSHOOTER", "2+ headshots win over clutch")
	_check(ResultsScreen.honour({"won": true, "hp_left": 170, "taken": 30}) == "UNTOUCHABLE", "under 50 damage taken and alive")
	_check(ResultsScreen.honour({"won": false, "hp_left": 0, "taken": 30}) == "FIGHTER", "a dead player is never untouchable")
	_check(ResultsScreen.honour({"invalid": true, "won": true, "hp_left": 20, "headshots": 3}) == "", "a voided match has no honour")


## The results in two pages: the side names (two different ones, the same for the same match), the
## K/D/A text, and the page flow (CONTINUE to page 2, back to page 1, back again = today's rule).
func _test_results_pages() -> void:
	var same := true
	var differ := true
	var seen := {}
	for i in 400:
		var a := ResultsScreen.side_names(i * 7919 - 1000)
		same = same and a == ResultsScreen.side_names(i * 7919 - 1000)
		differ = differ and a.size() == 2 and a[0] != a[1] and ResultsScreen.SIDE_NAMES.has(a[0]) and ResultsScreen.SIDE_NAMES.has(a[1])
		seen[a[0]] = true
	_check(same, "the side names are the same for the same match")
	_check(differ, "the two sides never get the same name, both from our own list")
	_check(seen.size() >= 15, "the side names vary from match to match (%d first names seen)" % seen.size())
	_check(ResultsScreen.SIDE_NAMES.size() >= 20, "about twenty side names")
	var pair := ResultsScreen.side_names(42)
	var host_coop := TeamArena.link_match(2, true, {"id": "h", "name": "H"}, {"id": "g", "name": "G"}, true, 7)
	var guest_coop := TeamArena.link_match(2, true, {"id": "h", "name": "H"}, {"id": "g", "name": "G"}, false, 7)
	_check(ResultsScreen.sides_for(pair, host_coop, false)[0] == ResultsScreen.sides_for(pair, guest_coop, true)[0],
		"a co-op guest and the host see one name for their own side")
	var host_vs := TeamArena.link_match(2, false, {"id": "h", "name": "H"}, {"id": "g", "name": "G"}, true, 7)
	var guest_vs := TeamArena.link_match(2, false, {"id": "h", "name": "H"}, {"id": "g", "name": "G"}, false, 7)
	_check(ResultsScreen.sides_for(pair, host_vs, false) == pair and ResultsScreen.sides_for(pair, guest_vs, true) == PackedStringArray([pair[1], pair[0]]),
		"on opposite teams each phone names its own side by its team")
	var group := [{"slot": 0, "id": "a", "team": 0}, {"slot": 1, "id": "b", "team": 0}, {"slot": 2, "id": "c", "team": 1}, {"slot": 3, "id": "d", "team": 1}]
	_check(ResultsScreen.sides_for(pair, TeamArena.link_roster(2, group, "a", "a", 1), false)[0] == ResultsScreen.sides_for(pair, TeamArena.link_roster(2, group, "b", "a", 1), true)[0]
		and ResultsScreen.sides_for(pair, TeamArena.link_roster(2, group, "c", "a", 1), true)[0] == pair[1],
		"in a group match every teammate of the host names their side as the host does")
	_check(ResultsScreen.sides_for(pair, {}, false) == pair and ResultsScreen.sides_for(pair, {}, true) == PackedStringArray([pair[1], pair[0]]),
		"the 1 vs 1: the host's side takes the first name")
	# Two-phone hunt: after a SOLO room match page 2 named the sides IRON WOLVES / RED FANGS while the
	# room's page said BLUE / ORANGE. A room's match names them as the room did, by the player's place.
	_check(ResultsScreen.room_sides(1, {}, false) == PackedStringArray(["ORANGE", "BLUE"]) and ResultsScreen.room_sides(0, {}, true) == PackedStringArray(["BLUE", "ORANGE"])
		and ResultsScreen.room_sides(-1, {}, true) == PackedStringArray(["ORANGE", "BLUE"])
		and ResultsScreen.room_sides(-1, TeamArena.link_roster(2, group, "c", "a", 1), true)[0] == "ORANGE",
		"a custom room's match names the sides BLUE / ORANGE as the room's page did (the host on ORANGE reads ORANGE)")
	var two_words := true
	for n: String in ResultsScreen.SIDE_NAMES:
		two_words = two_words and n.split(" ").size() == 2 and n == n.to_upper()
	_check(two_words, "every side name is two words in capitals")
	_check(ResultsScreen.kda(3, 1, 0) == "3/1/0", "K/D/A reads kills/deaths/assists")
	_check(ResultsScreen.value_name("K/D/A") == "Value_KDA" and ResultsScreen.value_name("HP LEFT") == "Value_HP_LEFT",
		"value labels have plain node names")
	_check(ResultsScreen.tagline("victory", 5) == ResultsScreen.tagline("victory", 5) and ResultsScreen.tagline("defeat", -3) != "",
		"the line under the title is picked per match")
	var keep_online := Game.online
	Game.online = false
	var rs := ResultsScreen.new()
	add_child(rs)
	rs.setup({"won": true, "draw": false, "invalid": false, "kills": 3, "damage": 640, "headshots": 1, "accuracy": 40.0, "time": 120.0,
		"xp": 0, "enemy": "BOT KAI", "mode": "TRAINING GROUND", "mode_id": "training", "map": "CARGO CAGE", "weapon": "M4A1",
		"score_player": 3, "score_bot": 1, "hp_left": 80, "difficulty": "NORMAL", "taken": 120, "deaths": 1})
	var p1 := rs.find_child("Page1", true, false) as Control
	var p2 := rs.find_child("Page2", true, false) as Control
	var go := rs.find_child("Continue", true, false) as Button
	var lobby := rs.find_child("Lobby", true, false) as Button
	_check(rs.page == 1 and p1.visible and not p2.visible and go.visible and not lobby.visible, "the results open on page 1 with CONTINUE")
	_check(rs.find_child("HeroModel", true, false) is CharacterModel, "page 1 shows the player's character")
	_check((rs.find_child("HeroKills", true, false) as Label).text == "3" and (rs.find_child("HeroDamage", true, false) as Label).text == "640",
		"page 1's plate: eliminations and damage")
	_check(rs.find_child("PlayAgain", true, false).get_parent() == rs, "PLAY AGAIN stays on both pages")
	go.pressed.emit()
	_check(rs.page == 2 and p2.visible and not p1.visible and lobby.visible and not go.visible, "CONTINUE opens page 2 with LOBBY")
	var row := rs.find_child("YourRow", true, false)
	_check(row != null and (row.find_child("Value_KDA", true, false) as Label).text == "3/1/0", "page 2: your K/D/A first")
	rs.notification(NOTIFICATION_WM_GO_BACK_REQUEST)
	_check(rs.page == 1 and p1.visible and not p2.visible, "Android back on page 2 goes back to page 1")
	rs.free()
	Game.online = keep_online
	# Phone test of 1.11.0: after a custom room's match the results offered REMATCH (greyed) and a LOBBY that
	# went back to the room; now BACK TO ROOM and no REMATCH (the room's host starts again from the room)
	var cl := Game.cloud_service()
	var keep_again := cl.room_again
	for host_side: bool in [true, false]:
		cl.room_again = {"host": true, "code": "123456"} if host_side else {"host": false, "code": "123456", "key": PackedByteArray(), "hid": "", "pk": ""}
		var rr := ResultsScreen.new()
		add_child(rr)
		rr.setup({"won": host_side, "draw": false, "invalid": false, "kills": 1, "damage": 200, "headshots": 1, "accuracy": 40.0, "time": 60.0,
			"xp": 0, "enemy": "RIVAL", "enemy_id": "ab".repeat(16), "mode": "LONE WOLF", "mode_id": "lonewolf", "map": "CARGO CAGE", "weapon": "M4A1",
			"score_player": 1, "score_bot": 0, "hp_left": 80, "difficulty": "", "taken": 50, "deaths": 0})
		var back := rr.find_child("BackToRoom", true, false) as Button
		_check(back != null and back.text == "BACK TO ROOM" and rr.find_child("Lobby", true, false) == null and rr.find_child("Rematch", true, false) == null
			and rr.find_child("PlayAgain", true, false) == null and rr.find_child("PlayAgainTogether", true, false) == null,
			"after a custom room's match the %s's results offer BACK TO ROOM and no REMATCH or PLAY AGAIN" % ("host" if host_side else "player"))
		rr.free()
	cl.room_again = keep_again


## The SPECTATING card: the kit the player carried when eliminated, ADD FRIEND's states for the
## player watched (a stub arena names their id), and the ELIMINATED tag over a body.
func _test_spectating_card() -> void:
	var p := Player.new()
	add_child(p)
	p.process_mode = Node.PROCESS_MODE_DISABLED
	p.set_loadout("smg")
	p.shields = 1
	p.grenades = 0
	p.medkits = 2
	_check(p.kit_at_death.is_empty(), "nothing on the card while alive")
	p.die(null)
	_check(p.kit_at_death == {"walls": 1, "frags": 0, "medkits": 2}, "the card keeps what the player carried when eliminated")
	var tags := 0
	for c in get_tree().root.find_children("EliminatedTag*", "Label3D", true, false):
		if (c as Label3D).text == "ELIMINATED" and not c.is_queued_for_deletion():
			tags += 1
			c.free()
	_check(tags == 1, "an ELIMINATED tag floats over the body")
	p.free()
	var id := "ef".repeat(16)
	var stub := GDScript.new()
	stub.source_code = "extends Node\nvar id := \"\"\nfunc watched_player_id(_f: Variant) -> String:\n\treturn id\n"
	stub.reload()
	var arena := Node.new()
	arena.set_script(stub)
	var hud := HUD.new()
	hud.arena = arena
	var who := Bot.new()
	var keep_friends: Dictionary = (Game.profile.friends as Dictionary).duplicate()
	var keep_out: Dictionary = (Game.profile.friend_out as Dictionary).duplicate()
	Game.profile.friends.erase(id)
	Game.profile.friend_out.erase(id)
	_check(hud.spectate_friend_state(who) == "", "no ADD FRIEND for a bot or a match without internet")
	arena.set("id", id)
	_check(hud.spectate_friend_state(who) == "add", "ADD FRIEND for the player watched online")
	Game.profile.friend_out[id] = {"name": "ACE"}
	_check(hud.spectate_friend_state(who) == "sent", "greyed REQUEST SENT once the request went out")
	Game.profile.friends[id] = {"name": "ACE"}
	_check(hud.spectate_friend_state(who) == "friends", "greyed FRIENDS when they already are")
	Game.profile.friends = keep_friends
	Game.profile.friend_out = keep_out
	who.free()
	hud.free()
	arena.free()


## Player cards and waiting friend requests are signed with the phone's own key: a good signature
## checks out, a changed name, time or key does not.
func _test_signed_cards() -> void:
	var key := Crypto.new().generate_rsa(2048)
	var other := Crypto.new().generate_rsa(2048)
	var pk := key.save_to_string(true)
	var id := pk.sha256_text().left(32)
	var text := Cloud.card_text(id, "SWIFTWOLF42", "default", 1793800000)
	var sig := Marshalls.raw_to_base64(Crypto.new().sign(HashingContext.HASH_SHA256, text.sha256_buffer(), key))
	_check(Cloud.verify_signed(pk, text, sig), "a player card's signature checks out")
	_check(not Cloud.verify_signed(pk, Cloud.card_text(id, "FAKENAME", "default", 1793800000), sig), "a card with a changed name is rejected")
	_check(not Cloud.verify_signed(pk, Cloud.card_text(id, "SWIFTWOLF42", "default", 1793800001), sig), "a card with a changed time is rejected")
	_check(not Cloud.verify_signed(other.save_to_string(true), text, sig), "a card signed with another key is rejected")
	_check(not Cloud.verify_signed("not a key", text, sig) and not Cloud.verify_signed(pk, text, "AAAA"), "junk keys and signatures are rejected")
	var req := Cloud.waiting_text("frq", id, "0123456789abcdef0123456789abcdef", 1793800000)
	var rsig := Marshalls.raw_to_base64(Crypto.new().sign(HashingContext.HASH_SHA256, req.sha256_buffer(), key))
	_check(Cloud.verify_signed(pk, req, rsig) and not Cloud.verify_signed(pk, Cloud.waiting_text("fra", id, "0123456789abcdef0123456789abcdef", 1793800000), rsig),
		"a friend request's signature does not pass as an answer")


## Player card v2 (Cloud.card_json): the public part of the profile (Cloud.my_card: name, outfit,
## picture, banner, level, signature) signed as a whole ("sig2"), still listed by builds from
## before (its "sig" signs the v1 text). On arrival (Cloud._check_card) a changed field fails,
## a card from an older build (no "v") is still listed, and every field is checked.
func _test_card_v2() -> void:
	var key := Crypto.new().generate_rsa(2048)
	var pk := key.save_to_string(true)
	var id := pk.sha256_text().left(32)
	var now := int(Time.get_unix_time_from_system())
	var c := {"name": "SWIFTWOLF42", "bundle": "neon", "avatar": "royal", "banner": "hive", "level": 12, "signature": "ONE MORE ROUND"}
	var card: Dictionary = JSON.parse_string(Cloud.card_json(c, id, pk, now, key))
	var keys := card.keys()
	keys.sort()
	_check(keys == ["avatar", "banner", "bundle", "id", "level", "name", "pk", "sig", "sig2", "signature", "t", "ts", "v"],
		"a v2 card carries the shown fields, the id, key, time and signatures, nothing else (%s)" % str(keys))
	var mine := Cloud.my_card().keys()
	mine.sort()
	_check(mine == ["avatar", "banner", "bundle", "career", "level", "name", "signature"], "my_card() is the whole public part of the profile")
	_check(int(card.v) == 2 and Cloud.verify_signed(pk, Cloud.card2_text(id, "SWIFTWOLF42", "neon", "royal", "hive", 12, "ONE MORE ROUND", now),
		String(card.sig2)), "sig2 signs every field of a v2 card")
	_check(Cloud.verify_signed(pk, Cloud.card_text(id, "SWIFTWOLF42", "neon", now), String(card.sig)),
		"a v2 card's sig still signs the v1 text, so older builds keep listing the player")
	var cl := Cloud.new()
	cl._check_card(JSON.stringify(card).to_utf8_buffer())
	var e: Dictionary = cl.directory.get(id, {})
	_check(e.get("v") == 2 and e.get("name") == "SWIFTWOLF42" and e.get("bundle") == "neon" and e.get("avatar") == "royal"
		and e.get("banner") == "hive" and e.get("level") == 12 and e.get("signature") == "ONE MORE ROUND" and e.get("ts") == now,
		"a v2 card is listed with every field (%s)" % str(e))
	# A changed field (any player can publish on the relay) fails the signature.
	for k: String in ["name", "bundle", "avatar", "banner", "level", "signature", "ts"]:
		var t := card.duplicate()
		t[k] = {"name": "FAKENAME", "bundle": "royal", "avatar": "shadow", "banner": "scope", "level": 99, "signature": "SEND ME GOLD",
			"ts": now - 5}[k]
		_check(not _card_listed(cl, t, id), "a v2 card with a changed %s is rejected" % k)
	var swapped := card.duplicate()
	swapped.sig2 = card.sig
	var no_sig2 := card.duplicate()
	no_sig2.erase("sig2")
	var other_key := card.duplicate()
	other_key.pk = Crypto.new().generate_rsa(2048).save_to_string(true)
	_check(not _card_listed(cl, swapped, id) and not _card_listed(cl, no_sig2, id) and not _card_listed(cl, other_key, id),
		"a v2 card needs its own sig2 from the key its id comes from")
	# A card from a build before v2 (no "v"): listed, the v2 fields at their defaults.
	var v1 := {"t": "card", "id": id, "name": "OLDTIMER", "bundle": "desert", "pk": pk, "ts": now,
		"sig": Cloud._sign_with(key, Cloud.card_text(id, "OLDTIMER", "desert", now))}
	_check(_card_listed(cl, v1, id) and cl.directory[id] == {"name": "OLDTIMER", "bundle": "desert", "pk": pk, "ts": now, "v": 1,
		"avatar": "emblem", "banner": "default", "level": 0, "signature": "", "career": {}},
		"a v1 card is still listed, with the default picture and banner")
	var v1_bad := v1.duplicate()
	v1_bad.name = "FAKENAME"
	_check(not _card_listed(cl, v1_bad, id), "a v1 card with a changed name is still rejected")
	# Stripped to v1, a v2 card shows only what its owner signed for v1, with the defaults.
	var stripped := card.duplicate()
	for k: String in ["v", "avatar", "banner", "level", "signature", "sig2"]:
		stripped.erase(k)
	_check(_card_listed(cl, stripped, id) and cl.directory[id].avatar == "emblem" and cl.directory[id].signature == ""
		and cl.directory[id].name == "SWIFTWOLF42", "a v2 card stripped to v1 shows only its owner's v1 fields")
	var explicit_v1 := card.duplicate()
	explicit_v1.v = 1
	_check(not _card_listed(cl, explicit_v1, id), "a card that says v 1 is not one (v1 cards carry no v)")
	# Field checks: properly signed values this build cannot show are mapped, malformed ones reject
	# the whole card.
	var shown := {"avatar": ["dragon", "emblem"], "banner": ["nope", "default"], "level": [5000, Cloud.CARD_LEVEL_MAX], "signature": ["gg, wp!", "GG WP"]}
	for k: String in shown:
		var bad := c.duplicate()
		bad[k] = shown[k][0]
		var bc: Dictionary = JSON.parse_string(Cloud.card_json(bad, id, pk, now, key))
		_check(_card_listed(cl, bc, id) and cl.directory[id][k] == shown[k][1],
			"a signed card's %s %s shows as %s" % [k, str(shown[k][0]), str(shown[k][1])])
	var drawn := c.duplicate()
	drawn.avatar = "night_mask"
	drawn.banner = "champion"
	_check(_card_listed(cl, JSON.parse_string(Cloud.card_json(drawn, id, pk, now, key)), id) and cl.directory[id].avatar == "night_mask"
		and cl.directory[id].banner == "champion", "a signed card's drawn picture and new banner are kept")
	var zero := c.duplicate()
	zero.level = 0
	_check(_card_listed(cl, JSON.parse_string(Cloud.card_json(zero, id, pk, now, key)), id) and cl.directory[id].level == 1,
		"a level under 1 shows as 1")
	# [field, value, signed]: a signed value can only be stopped by the field check; the others
	# cannot even be signed as they are and go into the JSON after signing.
	var rejected := {"a negative level": ["level", -1, true], "a level that is not whole": ["level", 2.5, false],
		"a level as text": ["level", "12", false], "an avatar that is not text": ["avatar", 42, false],
		"a banner that is not text": ["banner", ["hive"], false], "no signature": ["signature", null, false],
		"a signature over the field limit": ["signature", "X".repeat(Cloud.CARD_FIELD_MAX + 1), true],
		"a | in the signature": ["signature", "GG|WP", true], "a | in the banner": ["banner", "hive|x", true],
		"a | in the name": ["name", "SWIFT|WOLF", true]}
	for what: String in rejected:
		var r: Array = rejected[what]
		var bad := c.duplicate()
		if r[2]:
			bad[r[0]] = r[1]
		var bc: Dictionary = JSON.parse_string(Cloud.card_json(bad, id, pk, now, key))
		if not r[2]:
			if r[1] == null:
				bc.erase(r[0])
			else:
				bc[r[0]] = r[1]
		_check(not _card_listed(cl, bc, id), "a card with %s is rejected" % what)
	var big := card.duplicate()
	big.padding = "X".repeat(Cloud.MAX_MESSAGE)
	_check(not _card_listed(cl, big, id), "a card over %d bytes is rejected" % Cloud.MAX_MESSAGE)
	# What the card shows in one string (card_key): a change of any field publishes it again.
	var saved_profile := Game.profile.duplicate(true)
	var k0 := Cloud.card_key(Cloud.my_card())
	var changed := 0
	for change: Array in [["name", "NEWNAME"], ["bundle", "royal"], ["avatar", "shadow"], ["banner", "scope"], ["signature", "HELLO"],
			["xp", 5000]]:
		Game.profile = saved_profile.duplicate(true)
		Game.profile[change[0]] = change[1]
		if Cloud.card_key(Cloud.my_card()) != k0:
			changed += 1
	_check(changed == 6, "a new name, outfit, picture, banner, signature or level changes the card (%d of 6)" % changed)
	Game.profile = saved_profile
	cl.free()


## Hands a card to a fresh directory (Cloud._check_card) and tells whether it was listed.
func _card_listed(cl: Cloud, card: Dictionary, id: String) -> bool:
	cl.directory.clear()
	cl._check_card(JSON.stringify(card).to_utf8_buffer())
	return cl.directory.has(id)


## Blocking: Game.block drops the friend and the requests either way (MAX_BLOCKED at most: one
## more lifts the oldest block), Game.unblock lifts it. The online service (Cloud) ignores a
## blocked player's challenge, acceptance, friend request, room request and room messages, and
## Cloud.drop_player ends what was going on with them: the challenge sent to them (they could
## still accept it), theirs, their seat in the hosted room and the friend request sent to them,
## whose deletion on the relay waits for the next connection when offline.
func _test_blocking() -> void:
	var saved_profile := Game.profile.duplicate(true)
	var at := Game.autotest
	Game.autotest = "unit"          # nothing is written to user://
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var p := Game.profile
	var x := "blocked-x".sha256_text().left(32)     # the id the "public key" "blocked-x" makes
	var y := "player-y".sha256_text().left(32)
	var z := "player-z".sha256_text().left(32)
	p.friends[x] = {"name": "XENA"}
	p.friend_in[x] = {"name": "XENA", "t": 1}
	p.friend_out[x] = {"name": "XENA", "t": 1}
	p.friends[y] = {"name": "YURI"}
	Game.block(x)
	_check(Game.is_blocked(x) and not Game.is_blocked(y) and not Game.is_friend(x) and not p.friend_in.has(x)
		and not p.friend_out.has(x) and Game.is_friend(y), "a block drops the friend and the requests either way, nobody else's")
	Game.block(x)
	Game.block("not-an-id")
	_check(p.blocked.size() == 1, "a player is blocked once, a junk id never")
	Game.unblock(x)
	_check(not Game.is_blocked(x) and p.blocked.is_empty(), "UNBLOCK lifts the block")
	Game.block(x, " xena! ")
	_check(p.blocked.size() == 1 and p.blocked[0].id == x and p.blocked[0].name == "XENA" and int(p.blocked[0].t) > 1600000000
		and LobbyProfile.known_name(x) == "XENA" and LobbyProfile.who_label(x) == "XENA  #" + Cloud.friend_code(x),
		"a block keeps the name and the time: BLOCKED names the player after a restart")
	Game.unblock(x)
	var many := []
	for i in Game.MAX_BLOCKED:
		many.append(("pest%d" % i).sha256_text().left(32))
		Game.block(many[i], "PEST %d" % i if i == 0 else "")
	var full_question := LobbyProfile.block_question("NEWCOMER")
	_check(Game.block_lifts().get("id") == many[0] and full_question.contains("lifts your oldest block, PEST 0  #" + Cloud.friend_code(many[0])),
		"with BLOCKED full the BLOCK question names the block it lifts (%s)" % full_question)
	many.append(("pest%d" % Game.MAX_BLOCKED).sha256_text().left(32))
	Game.block(many[Game.MAX_BLOCKED])
	_check(p.blocked.size() == Game.MAX_BLOCKED and not Game.is_blocked(many[0]) and Game.is_blocked(many[1])
		and Game.is_blocked(many[Game.MAX_BLOCKED]), "at most %d blocks: one more lifts the oldest" % Game.MAX_BLOCKED)
	p.blocked.clear()
	_check(Game.block_lifts().is_empty() and not LobbyProfile.block_question("NEWCOMER").contains("oldest"),
		"with room in BLOCKED the question lifts nothing")
	# What the online service ignores from a blocked player (a control player y gets through).
	var cl := Cloud.new()
	cl.my_id = "me".sha256_text().left(32)
	var heard := {"invited": 0, "cancelled": 0, "room": 0, "friends": 0, "started": 0}
	cl.invited.connect(func(_who: String) -> void: heard.invited += 1)
	cl.invite_cancelled.connect(func() -> void: heard.cancelled += 1)
	cl.room_changed.connect(func() -> void: heard.room += 1)
	cl.friends_changed.connect(func() -> void: heard.friends += 1)
	cl.session_started.connect(func(_host: bool) -> void: heard.started += 1)
	Game.block(x)
	cl._on_inbox({"t": "inv", "from": x, "sec": "AAAA", "name": "XENA"})
	cl._on_inbox({"t": "frq", "from": x, "pk": "blocked-x", "name": "XENA"})
	cl.room_code = "123456"
	cl.room_pin = "1234"
	var room_key := cl._room_key("123456", "1234")
	# (both asks say this build's gun numbers, "wv": a build without them is never let in, tests/weapons_unit.gd)
	cl._on_room_ask({"t": "ask", "from": x, "pk": "blocked-x", "name": "XENA", "mac": cl._room_tag(room_key, "ask", x), "wv": Weapons.NUMBERS_V})
	_check(not cl.has_invite() and heard.invited == 0 and not p.friend_in.has(x) and cl.room_guest.is_empty(),
		"a blocked player's challenge, friend request and room request are ignored")
	cl._on_room_ask({"t": "ask", "from": y, "pk": "player-y", "name": "YURI", "mac": cl._room_tag(room_key, "ask", y), "wv": Weapons.NUMBERS_V})
	_check(String(cl.room_guest.get("id", "")) == y, "an unblocked player with the password gets the room seat (control)")
	# A challenge sent before the block: their acceptance and their room's "join" start nothing.
	var keys := Crypto.new()
	var invite := {"id": x, "name": "XENA", "bundle": "default", "room": keys.generate_random_bytes(16).hex_encode(),
		"aes": keys.generate_random_bytes(32), "mac": keys.generate_random_bytes(32), "t": Time.get_ticks_msec()}
	var them := Cloud.new()
	them.my_id = x
	them._aes = invite.aes
	them._mac = invite.mac
	cl._outgoing = invite.duplicate()
	cl._enter_room(invite)
	cl._last_heard = 0
	cl._on_inbox({"t": "acc", "from": x, "mac": cl._tag(invite, "acc", x)})
	var acc_heard := cl._last_heard
	cl._on_room(them._room_packet({"k": "join", "wv": Weapons.NUMBERS_V}))
	_check(acc_heard == 0 and not cl.in_session and heard.started == 0, "a blocked player's acceptance and room join start no match")
	Game.unblock(x)
	cl._on_inbox({"t": "acc", "from": x, "mac": cl._tag(invite, "acc", x)})
	acc_heard = cl._last_heard
	cl._on_room(them._room_packet({"k": "join", "wv": Weapons.NUMBERS_V}))
	_check(acc_heard > 0 and cl.in_session and heard.started == 1, "the same acceptance and join from an unblocked player start it (control)")
	cl.end_session("left")
	# drop_player (BLOCK on a card) ends the challenge to them, theirs, their room seat and the
	# friend request sent to them; offline the request's deletion waits for the next connection.
	cl._outgoing = invite.duplicate()
	cl._enter_room(invite)
	cl._incoming = invite.duplicate()
	cl.room_guest = {"id": x, "name": "XENA"}
	p.friend_out[x] = {"name": "XENA", "t": 1}
	heard.cancelled = 0
	heard.room = 0
	heard.friends = 0
	cl.drop_player(x)
	_check(cl.waiting_for() == "" and cl._room == "" and cl.opponent.is_empty() and not cl.has_invite() and heard.cancelled == 1
		and cl.room_guest.is_empty() and heard.room == 1, "drop_player calls off the challenge either way and frees their room seat")
	_check(not cl.friend_asked(x) and p.withdrawn == [x] and heard.friends == 0,
		"drop_player takes the friend request back without a friend-request alert; offline its deletion waits")
	cl._outgoing = {"id": y, "name": "YURI", "bundle": "default", "room": "00", "aes": invite.aes, "mac": invite.mac, "t": 0}
	cl.drop_player(x)
	_check(cl.waiting_for() == "YURI", "drop_player leaves a challenge to another player alone")
	cl._outgoing = {}
	cl._rx = PackedByteArray([0x20, 0x02, 0x00, 0x00])           # CONNACK: the relay answers again
	cl._parse()
	_check(cl.status == "online" and p.withdrawn.is_empty(), "the deletion of a request taken back offline goes out on the next connection")
	cl.withdraw_request(x, false)
	_check(p.withdrawn.is_empty(), "online a request is taken back at once (nothing left waiting)")
	p.withdrawn = [z]
	cl.directory[z] = {"name": "ZED", "bundle": "default", "pk": "", "ts": 1}
	_check(cl.request_friend(z) and cl.friend_asked(z) and p.withdrawn.is_empty(),
		"a new request to a player cancels the deletion still waiting for them")
	# (the relay's login, its CONNACK 5 and the back-off: tests/relay_unit.gd)
	cl._ws = null
	cl.free()
	them.free()
	Game.profile = saved_profile
	Game.autotest = at


## The FRIENDS tab's search matches an ID by its start: the 8-character code or the whole ID
## that COPY puts on the clipboard (the search box takes all 32 characters, upper-case; the rest
## of it in tests/net_security_unit.gd).
func _test_id_search() -> void:
	var id := "someone".sha256_text().left(32)
	_check(LobbyFriends._id_matches(id, Cloud.friend_code(id)) and LobbyFriends._id_matches(id, id.to_upper().left(14))
		and not LobbyFriends._id_matches(id, Cloud.friend_code("someone else".sha256_text().left(32))),
		"an ID search matches the code or the start of the whole ID, nothing else")


## The ONLINE tab's status line goes by the players it lists (LobbyFriends._refresh_friends): with
## every player online blocked, the list is empty and it still looks for players.
func _test_online_status() -> void:
	var saved_profile := Game.profile.duplicate(true)
	var saved_cloud := Game.cloud
	var at := Game.autotest
	Game.autotest = "unit"
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var x := "blocked-x".sha256_text().left(32)
	var cl := Cloud.new()
	cl.status = "online"
	cl.peers[x] = {"name": "XENA", "bundle": "default", "pk": "", "seen": 0}
	Game.cloud = cl
	Game.block(x)
	var lf := LobbyFriends.new(null)
	lf._net_scroll = ScrollContainer.new()
	lf._net_list = VBoxContainer.new()
	lf._net_scroll.add_child(lf._net_list)
	lf._net_status = Label.new()
	lf._refresh_friends()
	var blocked_only := [lf._net_status.text, lf._net_list.get_child_count()]
	Game.unblock(x)
	lf._refresh_friends()
	_check(blocked_only == ["LOOKING FOR PLAYERS ONLINE...", 1] and lf._net_status.text == "PLAYERS ONLINE"
		and lf._net_list.get_child_count() == 2, "the ONLINE status counts only the players it lists, not blocked ones (%s)" % str(blocked_only))
	_check(not lf._net_status.visible and lf._net_list.get_child(0).name == "OnlineHead"
		and (lf._net_list.get_child(0) as Label).text == "PLAYERS ONLINE", "the PLAYERS ONLINE heading is the list's first row: it scrolls with its section")
	lf._net_scroll.free()
	lf._net_status.free()
	lf.lan = null                     # (its LobbyLan holds it; a lobby lets go in LobbyLan.on_lobby_exit)
	cl.free()
	Game.cloud = saved_cloud
	Game.profile = saved_profile
	Game.autotest = at


## What the other phone's messages may make on this one (Arena._on_net_event): walls and frags
## only within the round's items (a custom room's unlimited ones up to ROOM_SPAWN_CAP), at real
## spots in the hall, while the round is fought and no faster than a hand; shots no faster than
## the gun fires.
func _test_net_limits() -> void:
	var a: Node3D = load("res://scripts/arena.gd").new()
	var saved_rules := Game.room_rules
	Game.room_rules = {}
	var spot := Vector3(2.0, 0.0, 3.0)
	a.phase = 0
	a.prep_left = 6.0
	_check(not a._remote_spawn_allowed("wall", spot), "no wall from the other phone early in the prep")
	a.phase = 1
	var outside := 0
	for p: Vector3 in [Vector3(1.0e6, 0.0, 0.0), Vector3(NAN, 0.0, 0.0), Vector3(0.0, 40.0, 0.0), Vector3(INF, 0.0, 0.0)]:
		outside += 1 if a._remote_spawn_allowed("wall", p) else 0
	_check(outside == 0, "no wall outside the hall or at a point that is not a number")
	_check(not a._in_hall(a._net_vec(["1", 2.0, 3.0], 0)) and a._in_hall(a._net_vec([1, 0.0, 3.0], 0)),
		"event data that is not a number is no point")
	var walls := 0
	var frags := 0
	for i in 20:
		walls += 1 if a._remote_spawn_allowed("wall", spot) else 0
		frags += 1 if a._remote_spawn_allowed("grenade", spot) else 0
	_check(walls == Fighter.START_SHIELDS and frags == Fighter.START_GRENADES,
		"a round takes only the walls and frags a player has (%d walls, %d frags)" % [walls, frags])
	a._net_spawns.clear()
	a._net_buckets.clear()
	a.online = true
	Game.room_rules = {"walls": true, "frags": true}
	a.rules = RoomRules.new(Game.room_rules)     # (the arena reads its RoomRules once, in _ready)
	var burst := 0
	for i in 50:
		burst += 1 if a._remote_spawn_allowed("wall", spot) else 0
	_check(burst == 3 and a.spawn_cap("wall") == a.ROOM_SPAWN_CAP, "unlimited walls come no faster than a hand (%d at once)" % burst)
	var total := burst
	for i in 200:
		a._net_buckets["wall"] = [3.0, Time.get_ticks_msec()]       # as if seconds had passed
		total += 1 if a._remote_spawn_allowed("wall", spot) else 0
	_check(total == a.ROOM_SPAWN_CAP, "unlimited walls stop at %d a round (got %d)" % [a.ROOM_SPAWN_CAP, total])
	a.phase = 2
	a._net_spawns.clear()
	a._net_buckets.clear()
	_check(not a._remote_spawn_allowed("grenade", spot), "no frag from the other phone once the match is over")
	var shots := 0
	for i in 100:
		shots += 1 if a._remote_shot_allowed() else 0
	_check(shots > 0 and shots <= 8, "shot reports come no faster than the gun fires (%d at once)" % shots)
	Game.room_rules = saved_rules
	a.free()


## How an online session ends and whose doing it is (Cloud): a phone away about as long as the
## other one waits (by the tick clock, or asleep by the wall clock) ends its match as "connection
## lost" before it reads its buffer; a challenge accepted here gives up when the room handshake
## never comes, at once when it is called off as it is accepted; a loading match sends
## keep-alives; a joined custom room that stops answering is noticed.
func _test_session_ends() -> void:
	var saved_profile := Game.profile.duplicate(true)
	var at := Game.autotest
	Game.autotest = "unit"
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var x := "opponent-x".sha256_text().left(32)
	var cl := Cloud.new()
	cl.my_id = "me".sha256_text().left(32)
	var heard := {"ended": [], "failed": 0, "room": 0}
	cl.session_ended.connect(func(reason: String) -> void: heard.ended.append(reason))
	cl.invite_failed.connect(func(_who: String) -> void: heard.failed += 1)
	cl.room_changed.connect(func() -> void: heard.room += 1)
	var keys := Crypto.new()
	var invite := {"id": x, "name": "XENA", "bundle": "default", "room": keys.generate_random_bytes(16).hex_encode(),
		"aes": keys.generate_random_bytes(32), "mac": keys.generate_random_bytes(32), "t": Time.get_ticks_msec()}
	var them := Cloud.new()
	them.my_id = x
	them._aes = invite.aes
	them._mac = invite.mac
	cl._incoming = invite.duplicate()
	cl.answer(true)
	cl._tick_room(0.1)
	_check(cl._room != "" and heard.failed == 0, "an accepted challenge waits for its room handshake")
	cl._tick_room(0.1, cl._accept_ms + Cloud.JOIN_TIMEOUT_MS + 100)
	_check(cl._room == "" and heard.failed == 1, "an accepted challenge whose room handshake never comes gives up")
	cl._incoming = invite.duplicate()
	cl.answer(true)
	cl._on_inbox({"t": "can", "from": x, "mac": cl._tag(invite, "can", x)})
	_check(cl._room == "" and heard.failed == 2, "a challenge called off just as it was accepted ends at once")
	cl._incoming = invite.duplicate()
	cl.answer(true)
	cl._on_room(them._room_packet({"k": "join", "wv": Weapons.NUMBERS_V}))
	_check(cl.in_session and cl._accept_ms == 0, "the room handshake starts the session")
	cl._keep_t = 0.0
	cl._tick_room(0.1)
	_check(is_equal_approx(cl._keep_t, 1.0), "a session whose arena still loads sends keep-alives")
	cl._process(0.016)
	_check(cl.in_session, "a normal frame keeps the session")
	cl._check_away(cl._frame_ms + Cloud.AWAY_MS + 2000)
	_check(cl.in_session and heard.ended.is_empty(), "a frame gap while the match loads (shaders compile) is not being away")
	var arena_up := func(_k: String, _d: Array) -> void: pass
	cl.event_received.connect(arena_up)
	cl._check_away(cl._frame_ms + 16)
	cl._check_away(cl._frame_ms + Cloud.AWAY_MS + 2000)
	_check(cl.in_session and heard.ended.is_empty(), "nor is one in the first seconds after the arena appears")
	cl._check_away(cl._frame_ms + Cloud.LOAD_STALL_MS)
	_check(cl.in_session, "a frame gap shorter than the other phone waits keeps the session")
	cl._check_away(cl._frame_ms + Cloud.AWAY_MS + 500)
	_check(cl.in_session and heard.ended.is_empty() and cl.rejoining(),
		"a phone away a while keeps its match (AWAY, back it waits for the other phone's word)")
	cl._check_away(cl._frame_ms + Cloud.SELF_GRACE_MS + 500)
	cl.event_received.disconnect(arena_up)
	_check(not cl.in_session and heard.ended == ["connection lost"] and cl.last_end_reason == "connection lost",
		"a phone away about as long as the other one waits (the grace) ends its match as connection lost (%s)" % str(heard.ended))
	cl._incoming = invite.duplicate()
	cl.answer(true)
	cl._on_room(them._room_packet({"k": "join", "wv": Weapons.NUMBERS_V}))
	cl._process(0.016)
	cl.notification(Node.NOTIFICATION_APPLICATION_PAUSED)
	cl._paused_unix -= 30.0                              # asleep for 30 s: the tick clock stood still
	cl.notification(Node.NOTIFICATION_APPLICATION_RESUMED)
	cl._process(0.016)
	_check(cl.in_session and heard.ended.size() == 1 and cl.rejoining(),
		"a phone that slept 30 s keeps its match and rejoins it (%s)" % str(heard.ended))
	cl.notification(Node.NOTIFICATION_APPLICATION_PAUSED)
	cl._paused_unix -= 100.0                             # then 100 s more: past the grace
	cl.notification(Node.NOTIFICATION_APPLICATION_RESUMED)
	cl._process(0.016)
	_check(not cl.in_session and heard.ended.size() == 2 and heard.ended[1] == "connection lost",
		"a phone that slept through the match ends it as connection lost (%s)" % str(heard.ended))
	cl._inbox_budget = 8.0
	cl.join_room("424242", "4821")
	cl._on_inbox({"t": "rin", "from": x, "code": "424242"})
	# (an answer without a signature, as a 1.10.x host's, counts once the wait for a signed one is over;
	# a 1.10.x host's own YES says no gun numbers, "wv": ANOTHER VERSION since 1.14.0, changed on purpose)
	_check(cl.join_state == "asking", "an unsigned room answer waits for a signed one (ANSWER_WAIT_MS)")
	cl._room_answer_late(Time.get_ticks_msec() + Cloud.ANSWER_WAIT_MS)
	_check(cl.join_state == "version", "a 1.10.x host's YES (no gun numbers) is ANOTHER VERSION after the wait")
	cl.join_room("424242", "4821")
	cl._on_inbox({"t": "rin", "from": x, "code": "424242", "wv": Weapons.NUMBERS_V})
	cl._room_answer_late(Time.get_ticks_msec() + Cloud.ANSWER_WAIT_MS)
	_check(cl.join_state == "in", "the custom room's host lets this phone in")
	cl._join.t = 0                                        # long ago, then the host answers again
	cl._on_inbox({"t": "rin", "from": x, "code": "424242", "wv": Weapons.NUMBERS_V})
	cl._room_answer_late(Time.get_ticks_msec() + Cloud.ANSWER_WAIT_MS)
	var answered := int(cl._join.t)
	cl._tick_room(0.1, answered + Cloud.JOIN_TIMEOUT_MS - 1000)
	_check(answered > 0 and cl.join_state == "in", "a room whose host still answers keeps its guest")
	heard.room = 0
	cl._tick_room(0.1, answered + Cloud.JOIN_TIMEOUT_MS + 100)
	_check(cl.join_state == "none" and heard.room == 1, "a joined room whose host stopped answering is noticed")
	cl.free()
	them.free()
	Game.profile = saved_profile
	Game.autotest = at


## The session file (Cloud: rejoining after the app was closed): sealed with this install's key,
## a counter that never repeats, deleted when it fails its check, too late, or the session ends.
func _test_session_file() -> void:
	var saved_profile := Game.profile.duplicate(true)
	var at := Game.autotest
	Game.autotest = "unit"
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var keys := Crypto.new()
	var key := keys.generate_rsa(1024)
	var cl := Cloud.new()
	cl._use_key(key)
	var x := "opponent-y".sha256_text().left(32)
	var room := keys.generate_random_bytes(16).hex_encode()
	var start := func(c: Cloud) -> void:
		c.in_session = true
		c._room = room
		c._aes = keys.generate_random_bytes(32)
		c._mac = keys.generate_random_bytes(32)
		c.opponent = {"id": x, "name": "YARA", "bundle": "default"}
		c.is_host = true
		c._seq = 41
		c._their_seq = 17
		c._in_match_unix = Time.get_unix_time_from_system()
	start.call(cl)
	cl.note_match(true, 1, 2, "LONE WOLF")
	var raw := FileAccess.get_file_as_bytes(Cloud.resume_path())
	_check(raw.size() > 64 and not raw.get_string_from_ascii().contains(room) and not raw.get_string_from_ascii().contains("YARA"),
		"the session file is written, and sealed (no room name or player name readable)")
	_check(cl._seq_kept == 41 + Cloud.SEQ_RESERVE, "the file keeps a counter SEQ_RESERVE ahead of the one in use")
	var d := cl.load_resume()
	_check(String(d.get("room", "")) == room and int(d.get("seq", 0)) == 41 + Cloud.SEQ_RESERVE and int(d.get("their", 0)) == 17
		and bool((d.get("note", {}) as Dictionary).get("counted", false)), "the file opens with its own key and holds the session")
	for i in Cloud.SEQ_RESERVE - 120:
		cl._room_packet({"k": "x"})
	_check(cl._seq_kept > cl._seq + 100, "the file's counter moves ahead before the one in use reaches it")
	# A restart: a new service with the same key enters the session again, away from it.
	var again := Cloud.new()
	again._use_key(key)
	var started := [0]
	again.session_started.connect(func(_h: bool) -> void: started[0] += 1)
	_check(again.try_resume() and again.in_session and again.resumed and again.rejoining() and again._room == room
		and again.is_host and again._seq > cl._seq and again._their_seq >= 17 and String(again.opponent.get("id", "")) == x,
		"opened again in time, the saved session is entered (its counter above every one used, still away)")
	_check(again._resume_emit, "it says the session started once the relay is up")
	again.end_session("connection lost")
	_check(not FileAccess.file_exists(Cloud.resume_path()), "the file goes when the session ends")
	_check((Game.profile.history as Array).size() == 1 and String((Game.profile.history as Array)[0].get("result")) == "left",
		"a rejoined match lost before its arena was up counts as LEFT, once")
	_check(again.rejoin_notice.size() == 2 and String(again.rejoin_notice[1]).contains("LEFT"), "and the lobby says so")
	# The other phone says bye while this one rejoins (it quit): no LEFT here, and the notice says who left.
	start.call(cl)
	cl.note_match(true, 1, 1, "LONE WOLF")
	var quitter := Cloud.new()
	quitter._use_key(key)
	var had := (Game.profile.history as Array).size()
	_check(quitter.try_resume(), "the match is rejoined again")
	quitter.end_session("left", true)
	_check((Game.profile.history as Array).size() == had and not FileAccess.file_exists(Cloud.resume_path())
		and quitter.rejoin_notice.size() == 2 and String(quitter.rejoin_notice[0]) == "OPPONENT LEFT",
		"the other player's bye during the rejoin records no LEFT for this one, and says they left")
	# Tampered, another install's key, another player, too late: none is entered, the file goes.
	start.call(cl)
	cl.note_match(true, 0, 0, "LONE WOLF")
	var bad := FileAccess.get_file_as_bytes(Cloud.resume_path())
	bad[bad.size() / 2] = bad[bad.size() / 2] ^ 1
	var f := FileAccess.open(Cloud.resume_path(), FileAccess.WRITE)
	f.store_buffer(bad)
	f.close()
	var other := Cloud.new()
	other._use_key(key)
	_check(not other.try_resume() and not other.in_session and not FileAccess.file_exists(Cloud.resume_path()),
		"a file that fails its check is deleted and ignored")
	cl._save_resume()
	var stranger := Cloud.new()
	stranger._use_key(keys.generate_rsa(1024))
	_check(stranger.load_resume().is_empty() and not FileAccess.file_exists(Cloud.resume_path()),
		"a file sealed by another install's key does not open (and goes)")
	cl._in_match_unix = Time.get_unix_time_from_system() - float(Cloud.SELF_GRACE_MS) / 1000.0 - 5.0
	cl._save_resume()
	var late := Cloud.new()
	late._use_key(key)
	var before := (Game.profile.history as Array).size()
	_check(not late.try_resume() and not late.in_session and not FileAccess.file_exists(Cloud.resume_path())
		and (Game.profile.history as Array).size() == before + 1 and int(Game.profile.matches) == 0,
		"opened after the grace: no rejoin, the file goes, the match is LEFT once (counted nowhere twice)")
	# The result is in (the results screen, QUIT MATCH): the file goes and stays gone for the
	# session, so a close on the results screen adds no LEFT later and a reopen never rejoins.
	start.call(cl)
	cl.note_match(true, 2, 1, "LONE WOLF", 4, "1:x,3:y")
	var noted: Dictionary = cl.load_resume().get("note", {})
	_check(int(noted.get("round", 0)) == 4 and String(noted.get("picks", "")) == "1:x,3:y",
		"the note keeps the round to play on and the picks (both apps closed: the host's note decides)")
	cl.match_recorded()
	cl.note_match(true, 2, 1, "LONE WOLF")
	var done := Cloud.new()
	done._use_key(key)
	before = (Game.profile.history as Array).size()
	_check(not FileAccess.file_exists(Cloud.resume_path()) and not done.try_resume()
		and (Game.profile.history as Array).size() == before, "a recorded match keeps no session file: nothing to rejoin or record")
	var lan := Lan.new()
	_check(not lan.resume_allowed(), "PLAY WITHOUT INTERNET keeps no session file")
	# An all-human DUO (session_multi): the roster, the host, the size and every member's counter.
	var ids: Array[String] = [cl.my_id, "member-b".sha256_text().left(32), "member-c".sha256_text().left(32), "member-d".sha256_text().left(32)]
	var squad := [{"slot": 0, "id": ids[1], "name": "BEA", "bundle": "default", "team": 0},
		{"slot": 1, "id": ids[0], "name": "ME", "bundle": "default", "team": 0},
		{"slot": 2, "id": ids[2], "name": "CAL", "bundle": "default", "team": 1},
		{"slot": 3, "id": ids[3], "name": "DEV", "bundle": "default", "team": 1}]
	start.call(cl)
	cl.opponent = {}
	cl.is_host = false
	cl.session_multi = true
	cl.session_roster = squad
	cl.session_host_id = ids[1]
	cl.session_team = {"size": 2, "coop": false}
	cl._resume_off = false               # (the recorded match above kept the file off)
	cl._multi = {"ids": {}, "seq": {ids[1]: 90, ids[2]: 7}, "heard": {}, "ka": {}, "joined": {}, "left": {ids[3]: true}, "state_t": {}, "t0": 0}
	cl.note_match(true, 1, 0, "DUO", 2, "", "duo")
	var mf := Cloud.new()
	mf._use_key(key)
	_check(mf.try_resume() and mf.in_session and mf.session_multi and mf.resumed and mf.session_host_id == ids[1] and not mf.is_host
		and mf.session_roster.size() == 4 and int((mf._multi.seq as Dictionary).get(ids[1], 0)) == 90
		and int(mf.session_team.get("size", 0)) == 2 and mf._seq > cl._seq and mf.rejoining(),
		"an all-human match's file holds its roster, host, size and the members' counters, and is entered again")
	_check(mf.left_members() == [ids[3]] and not (mf._multi.heard as Dictionary).has(ids[3]) and (mf._multi.heard as Dictionary).has(ids[2]),
		"a member who had left stays LEFT after the restart (the file's \"left\"), the others are heard again")
	var tm := LobbyFriends.session_team_match(mf)
	_check(int(tm.get("my_slot", -1)) == 1 and bool(tm.get("multi", false)) and String(tm.get("host_id", "")) == ids[1],
		"the rejoined all-human match loads the same team match (this phone's slot, the host)")
	mf.end_session("connection lost")
	_check((Game.profile.history as Array).size() > 0 and String((Game.profile.history as Array)[0].get("mode", "")) == "duo",
		"an all-human match lost before its arena was up is LEFT as that mode")
	_check(not mf.resumed and mf.resume_note.is_empty(), "a session's end clears resumed and its note (a later session never counts it)")
	# The host quits (its "bye", or it falls silent) while this member rejoins: the host's doing, ENDED, no LEFT here.
	start.call(cl)
	cl.opponent = {}
	cl.is_host = false
	cl.session_multi = true
	cl.session_roster = squad
	cl.session_host_id = ids[1]
	cl.session_team = {"size": 2, "coop": false}
	cl._resume_off = false
	cl._multi = {"ids": {}, "seq": {ids[1]: 95}, "heard": {}, "ka": {}, "joined": {}, "left": {}, "state_t": {}, "t0": 0}
	cl.note_match(true, 1, 1, "DUO", 2, "", "duo")
	var hq := Cloud.new()
	hq._use_key(key)
	var rows := (Game.profile.history as Array).size()
	_check(hq.try_resume() and hq.session_multi and hq.resumed, "the member rejoins the all-human match")
	hq._multi_member_left(ids[1])
	_check(not hq.in_session and (Game.profile.history as Array).size() == rows + 1
		and String((Game.profile.history as Array)[0].get("result", "")) == "ended" and hq.rejoin_notice.size() == 2
		and String(hq.rejoin_notice[0]) == "THE HOST LEFT" and String(hq.rejoin_notice[1]).contains("BEA")
		and String(hq.rejoin_notice[1]).contains("ENDED"),
		"the host gone during a member's rejoin ends it as the host's doing: ENDED (no LEFT here), the notice names the host (%s)" % str(hq.rejoin_notice))
	_check(not hq.resumed and hq.resume_note.is_empty(), "and resumed and its note are cleared")
	hq.free()
	_check(Cloud.multi_from_file({"roster": NetGroup.pack_roster(squad), "host": ids[1], "size": 2, "seqs": {"nobody": 3}}, ids[0]).is_empty()
		and Cloud.multi_from_file({"roster": NetGroup.pack_roster(squad), "host": "member-x".sha256_text().left(32), "size": 2, "seqs": {}},
		ids[0]).is_empty() and Cloud.multi_from_file({"roster": NetGroup.pack_roster(squad), "host": ids[1], "size": 2, "seqs": {}},
		"member-x".sha256_text().left(32)).is_empty() and not Cloud.multi_from_file({"roster": NetGroup.pack_roster(squad), "host": ids[1],
		"size": 2, "seqs": {ids[2]: 4}}, ids[0]).is_empty(),
		"a file's roster must hold this phone and the host, and counters only for its members")
	for bad_left: Variant in [[ids[1]], [ids[0]], ["member-x".sha256_text().left(32)], [ids[2], ids[2]], ids[2], [3]]:
		_check(Cloud.multi_from_file({"roster": NetGroup.pack_roster(squad), "host": ids[1], "size": 2, "seqs": {}, "left": bad_left}, ids[0]).is_empty(),
			"a file's \"left\" names only other members, never the host or this phone, once each (%s)" % str(bad_left))
	_check(Array(Cloud.multi_from_file({"roster": NetGroup.pack_roster(squad), "host": ids[1], "size": 2, "seqs": {}, "left": [ids[3]]},
		ids[0]).get("left", [])) == [ids[3]], "a file's \"left\" is kept")
	# A member AWAY that only says it is loading ("ka" while its resumed arena loads) stays AWAY.
	var mm := Cloud.new()
	mm.in_session = true
	mm.session_multi = true
	mm.session_host_id = ids[1]
	mm.is_host = true
	mm.my_id = ids[1]
	var t0 := Time.get_ticks_msec()
	mm._multi = {"ids": {ids[1]: 0, ids[2]: 2}, "seq": {}, "heard": {ids[2]: t0 - 60000}, "live": {ids[2]: t0 - 60000}, "ka": {},
		"joined": {}, "left": {}, "state_t": {}, "t0": 0}
	mm._away_ids[ids[2]] = true
	mm._on_multi({"f": ids[2], "n": 1, "k": "ka"})
	mm._check_members(Time.get_ticks_msec())
	var loading_away := mm.peer_is_away(ids[2])
	mm._on_multi({"f": ids[2], "n": 2, "k": "ev", "e": "back", "d": [2]})
	_check(loading_away and not mm.peer_is_away(ids[2]),
		"an AWAY member's keep-alive while it loads keeps it AWAY (message and frame check); its first word from its arena brings it back")
	mm.free()
	for c: Node in [cl, again, quitter, other, stranger, late, done, lan, mf]:
		c.free()
	Game.profile = saved_profile
	Game.autotest = at


## The 1.2.0 fixes: a dark clear colour (a scene change never flashes light blue), the version the
## game shows from the project, QUIT MATCH's second tap not rushed, and what a death credits.
func _test_release_fixes() -> void:
	var clear: Color = ProjectSettings.get_setting("rendering/environment/defaults/default_clear_color")
	_check(clear.get_luminance() < 0.05, "scene changes never flash a light clear colour (%s)" % str(clear))
	var ver := String(ProjectSettings.get_setting("application/config/version", ""))
	_check(ver == "1.14.1", "the version shown (login) is the project's 1.14.1 (%s)" % ver)
	# The version is on the login screen only (the reference's convention); the boot screen has none.
	_check(FileAccess.get_file_as_string("res://scripts/login.gd").contains("application/config/version"),
		"the login screen shows the project's version")
	_check(not FileAccess.get_file_as_string("res://scripts/loading.gd").contains("application/config/version"),
		"the boot screen shows no version")
	_check(not FileAccess.get_file_as_string("res://scripts/lobby.gd").contains("application/config/version"),
		"the lobby shows no version (as the reference: only before the lobby)")
	_check(PauseMenu.quit_question(false, true).is_empty(), "the target dummy's QUIT MATCH quits at one tap")
	_check(not PauseMenu.asks_before_quit("training", false, true), "the target dummy (nothing counted) does not ask")
	_check(PauseMenu.asks_before_quit("training", false), "TRAINING GROUND against a bot (counted) asks before QUIT MATCH")
	_check(PauseMenu.asks_before_quit("duo", false) and PauseMenu.asks_before_quit("squad", false),
		"a DUO / SQUAD against bots (the search found nobody; counted) asks before QUIT MATCH")
	_check(PauseMenu.asks_before_quit("lonewolf", true), "an online match asks before QUIT MATCH")
	_check(not PauseMenu.quit_question(PauseMenu.asks_before_quit("squad", false), true).is_empty(),
		"a counted SQUAD against bots is not quit (and recorded as a defeat) at one tap")
	var q := PauseMenu.quit_question(true, true)
	_check(q.size() == 2 and String(q[0]).contains("defeat") and String(q[0]).contains("LEFT in HISTORY") and String(q[1]) == "",
		"QUIT MATCH in a counted online match asks first: a defeat, LEFT in HISTORY (%s)" % str(q))
	q = PauseMenu.quit_question(true, false, PauseMenu.HOST_WARNING)
	_check(q.size() == 2 and String(q[0]).contains("nothing is counted") and String(q[1]) == PauseMenu.HOST_WARNING,
		"before the first fight it says nothing counts; the host's warning goes into the same question")
	var arena_script: GDScript = load("res://scripts/arena.gd")
	var v := Bot.new()
	var k := Bot.new()
	for c: Array in [["zone", null, "zone"], ["fall", null, "fall"], ["left", null, "left"], ["frag", k, "frag"], ["", k, "gun"],
			["", null, "zone"], ["frag", v, "self"]]:
		v.last_hit_cause = String(c[0])
		var got := String(arena_script.call("death_cause", v, c[1]))
		_check(got == String(c[2]), "a death by %s is a %s death (%s)" % [str(c[0]), str(c[2]), got])
	v.free()
	k.free()


## Saves survive a write cut short (Game.write_json / read_json, behind profile.json, settings.json
## and hud_layout.json): a file only ever turns into a whole new one, the one before stays as .bak,
## and a broken file reads as that.
func _test_safe_saves() -> void:
	var path := "user://save_check.json"
	for p: String in [path, path + ".bak", path + ".tmp"]:
		DirAccess.remove_absolute(p)
	var first := GameCode.write_json(path, {"n": 1, "name": "ROOKIE"})
	_check(first and int(GameCode.read_json(path).get("n", 0)) == 1 and not FileAccess.file_exists(path + ".tmp"),
		"a save is written whole and no temporary file is left")
	GameCode.write_json(path, {"n": 2})
	_check(int(GameCode.read_json(path).get("n", 0)) == 2 and int(GameCode.read_json(path + ".bak").get("n", 0)) == 1,
		"the save before stays as .bak")
	var f := FileAccess.open(path, FileAccess.WRITE)
	f.store_string("{\"n\": 3, \"name\": \"ROO")             # what a full phone left of a write
	f.close()
	_check(int(GameCode.read_json(path).get("n", 0)) == 1, "a save cut short reads as the one before it")
	_check(not GameCode.write_json("user://no_such_folder/x/save.json", {"n": 4}), "a save that cannot be written says so")
	for p: String in [path, path + ".bak"]:
		DirAccess.remove_absolute(p)
	_check(GameCode.read_json(path).is_empty(), "no save reads as nothing")


## The stick pushed past the ring asks for a sprint every frame: firing keeps it off (and with it
## the firing slowdown), letting go of FIRE brings it back.
## CLEAR CACHE deletes the shader and pipeline caches, old logs and the saves' leftovers (a .tmp,
## a .bak older than a save that reads whole) and says how much it freed; the saves, the identity
## key, the current log, a backup still needed and any other file stay.
func _test_clear_cache() -> void:
	var root := "user://cache_check"
	var files := {
		"shader_cache/a1/b2/shader.cache": 300, "vulkan/pipelines.cache": 200, "logs/godot2026-11-01T10.00.00.log": 50,
		"logs/godot.log": 40, "settings.json": -1, "settings.json.bak": -1, "profile.json.tmp": 70,
		"hud_layout.json": 10, "hud_layout.json.bak": -1, "net_identity.key": 30, "notes.txt": 5,
	}
	for rel: String in files:
		var path := root.path_join(rel)
		DirAccess.make_dir_recursive_absolute(path.get_base_dir())
		var f := FileAccess.open(path, FileAccess.WRITE)
		if rel.ends_with(".json.bak") or rel == "settings.json":
			f.store_string("{\"a\": 1}")
		else:
			f.store_string("x".repeat(int(files[rel])))          # hud_layout.json: not whole JSON
		f.close()
	var found: Dictionary = CacheCleaner.scan(root)
	var want := 300 + 200 + 50 + 70 + 8          # settings.json.bak: its 8 bytes
	var freed := CacheCleaner.clear(root)
	var gone := ["shader_cache/a1/b2/shader.cache", "vulkan/pipelines.cache", "logs/godot2026-11-01T10.00.00.log",
		"profile.json.tmp", "settings.json.bak"]
	var kept := ["logs/godot.log", "settings.json", "hud_layout.json", "hud_layout.json.bak", "net_identity.key", "notes.txt"]
	_check(int(found.bytes) == want and freed == want, "CLEAR CACHE finds and frees the caches (%d / %d of %d bytes)" % [int(found.bytes), freed, want])
	_check(gone.all(func(r: String) -> bool: return not FileAccess.file_exists(root.path_join(r)))
		and kept.all(func(r: String) -> bool: return FileAccess.file_exists(root.path_join(r))),
		"caches, old logs and leftovers go; saves, the key, the current log and a needed backup stay")
	_check(CacheCleaner.clear(root) == 0 and CacheCleaner.size_text(0) == "0 B" and CacheCleaner.size_text(1536) == "2 KB"
		and CacheCleaner.size_text(13 * 1048576) == "13.0 MB", "a second clear frees nothing; sizes read as B, KB, MB")
	for rel: String in kept:
		DirAccess.remove_absolute(root.path_join(rel))


func _test_music_duck() -> void:
	Audio.stop_music()
	Audio.duck_music(0.0)
	Audio.play_music("lobby_music", -4.0)
	Audio.duck_music(-6.0)                       # a search that already runs when the lobby opens
	Audio._music_tw.custom_step(2.0)
	_check(absf(Audio._music.volume_db + 10.0) < 0.01, "a duck during the music's fade-in ends 6 dB under the music (%.2f dB)" % Audio._music.volume_db)
	Audio.duck_music(0.0)
	Audio._music_tw.custom_step(1.0)
	_check(absf(Audio._music.volume_db + 4.0) < 0.01, "the search over, the music is back on its own volume (%.2f dB)" % Audio._music.volume_db)
	Audio.duck_music(-6.0)
	Audio._music_tw.custom_step(0.2)             # SEARCH, then CANCEL at once
	Audio.duck_music(0.0)
	Audio._music_tw.custom_step(1.0)
	_check(absf(Audio._music.volume_db + 4.0) < 0.01, "a search cancelled at once leaves the music where it was (%.2f dB)" % Audio._music.volume_db)
	Audio.stop_music()
	Audio.duck_music(-6.0)
	Audio.play_music("lobby_music", -4.0)        # the music starts while a search runs
	Audio._music_tw.custom_step(2.0)
	_check(absf(Audio._music.volume_db + 10.0) < 0.01, "music that starts during a search starts ducked (%.2f dB)" % Audio._music.volume_db)
	Audio.duck_music(0.0)
	Audio.stop_music()


func _test_row_tap() -> void:
	var row := Control.new()
	row.size = Vector2(300, 60)
	add_child(row)
	var taps := [0]
	UI.on_tap(row, func() -> void: taps[0] += 1)
	var touch := func(at: Vector2, pressed: bool) -> void:
		var e := InputEventScreenTouch.new()
		e.position = at
		e.pressed = pressed
		row.gui_input.emit(e)
	var mouse := func(at: Vector2, pressed: bool) -> void:
		var e := InputEventMouseButton.new()
		e.button_index = MOUSE_BUTTON_LEFT
		e.position = at
		e.global_position = at
		e.pressed = pressed
		row.gui_input.emit(e)
	touch.call(Vector2(40, 30), true)
	_check(taps[0] == 0, "a finger put down on a list row does nothing yet (a drag would scroll the list)")
	touch.call(Vector2(40, 30 + UI.SCROLL_DEADZONE + 30), false)
	_check(taps[0] == 0, "a finger that moved off as a scroll is no tap")
	touch.call(Vector2(40, 30), true)
	mouse.call(Vector2(40, 30), true)            # (the engine's doubled press)
	touch.call(Vector2(43, 31), false)
	mouse.call(Vector2(43, 31), false)
	_check(taps[0] == 1, "a tap on a list row runs its action once, on the release (%d)" % taps[0])
	touch.call(Vector2(40, 30), false)
	_check(taps[0] == 1, "a release with no press before it is no tap")
	row.queue_free()


func _test_ask_slots() -> void:
	var layer := Node.new()
	add_child(layer)
	var notices: Array[Control] = []
	for i in 2:
		var c := Control.new()
		c.offset_top = LobbyNet.TOAST_TOP + float(LobbyNet.free_toast_slot(layer)) * LobbyNet.TOAST_STEP
		layer.add_child(c)
		notices.append(c)
	_check(notices[0].offset_top != notices[1].offset_top and LobbyNet.free_toast_slot(layer) == 2, "two asks stand under each other")
	notices[0].queue_free()                      # the first one is answered
	var third := LobbyNet.TOAST_TOP + float(LobbyNet.free_toast_slot(layer)) * LobbyNet.TOAST_STEP
	_check(third != notices[1].offset_top and third == LobbyNet.TOAST_TOP, "a third ask takes the answered one's row, not the open one's (%d)" % int(third))
	layer.queue_free()


func _test_whiz() -> void:
	var head := Vector3(0, 1.6, 10)
	var from := Vector3(0, 1.6, 0)
	var near: Variant = Fighter.whiz_point(head, from, (Vector3(0.8, 1.6, 10) - from).normalized())
	_check(near != null and (near as Vector3).distance_to(head) < 1.0, "a shot that passes 0.8 m beside the head whizzes there")
	_check(Fighter.whiz_point(head, from, Vector3(0, 0, 1)) == null, "a shot through the head does not whiz (it hits)")
	_check(Fighter.whiz_point(head, from, (Vector3(4, 1.6, 10) - from).normalized()) == null, "a shot 4 m wide is not heard")
	_check(Fighter.whiz_point(Vector3(0.5, 1.6, 1), from, Vector3(0, 0, 1)) == null, "a muzzle 1 m away gives no whiz")
	_check(Fighter.whiz_point(head, from, Vector3(0, 0, -1)) == null, "a shot the other way gives no whiz")


func _test_practice_kept() -> void:
	var saved := Game.settings.duplicate(true)
	Game.practice = true
	_check(Game.settings.get("practice") == true and Game.practice, "the DUMMY choice is a setting (kept over a restart, as the bot's level is)")
	Game.settings["practice"] = "yes"
	Game._sanitize_settings()
	_check(not Game.practice and Game.settings.practice == false, "a broken value of it is the default: a bot")
	Game.practice = false
	_check(Game.DEFAULT_SETTINGS.practice == false, "a new player starts against a bot")
	Game.settings = saved


func _test_no_sprint_firing() -> void:
	var p := Player.new()
	p.firing = true
	p.set_sprint(true)
	var while_firing := p.sprinting
	p.firing = false
	p.set_sprint(true)
	_check(not while_firing and p.sprinting, "no sprint while firing, back once FIRE is let go")
	p.free()


## Fists out, a fighter walks, runs, sprints and crouch-walks 20 % faster than with a rifle, clearly
## faster than with any gun; each gun its own speed in the armoury's order (SMGs fastest, pistols,
## shotguns, rifles, marksman, snipers), but the M4A1, the light rifle (1.05 x since numbers 4), which
## runs with the shotguns. Players and bots by the same rules.
func _test_move_speeds() -> void:
	_check(Weapons.move_mult(Weapons.DEFS.fists) == 1.2 and Weapons.move_mult(Weapons.DEFS.ak) == 1.0
		and Weapons.move_mult(Weapons.DEFS.ar) == 1.05, "fists 1.2 x, rifles 1.0 x, the light one 1.05 x")
	for f: Fighter in [Player.new(), Bot.new()]:
		var who := "player" if f is Player else "bot"
		var speeds := {}             # weapon id -> [walk, run, sprint, crouch]
		for id: String in Weapons.PICKABLE + ["fists", Weapons.SIDEARM]:
			f.set_loadout("ar" if id in ["fists", Weapons.SIDEARM] else id)
			f.current = Weapons.FISTS if id == "fists" else (Weapons.SIDE if id == Weapons.SIDEARM else Weapons.GUN)
			var row: Array[float] = []
			for gait: String in ["walk", "run", "sprint", "crouch"]:
				f.stance = Fighter.Stance.CROUCH if gait == "crouch" else Fighter.Stance.STAND
				f.move_dir = Vector2(0, 0.3 if gait == "walk" else 1.0)
				f.sprinting = gait == "sprint"
				row.append(f.move_speed())
			speeds[id] = row
		var fist_ok := true
		var guns_slower := true
		for i in 4:
			fist_ok = fist_ok and is_equal_approx(speeds.fists[i] / speeds.ak[i], 1.2)
			for id: String in Weapons.PICKABLE:
				guns_slower = guns_slower and speeds[id][i] * 1.03 < speeds.fists[i]
		_check(fist_ok, "%s: fists out it moves 20 %% faster than with the rifle (%s vs %s)" % [who, speeds.fists, speeds.ak])
		_check(guns_slower, "%s: no gun comes within 3 %% of the fists' speed" % who)
		_near(speeds.ak[1], 4.05, "%s: with the rifle it runs at RUN_SPEED" % who)
		# (2026: each gun its own movement speed, in the order of the armoury's movement bar, none
		# faster than the fastest gun before; it was one speed per class. Changed on purpose in
		# 1.14.0: the in-game armoury's bars, where the SMGs run fastest; the order came from an
		# older public list with the pistols first)
		var fastest := 0.0
		for id: String in Weapons.PICKABLE + [Weapons.SIDEARM]:
			fastest = maxf(fastest, speeds[id][1])
		_check(fastest <= Fighter.RUN_SPEED * 1.16 + 0.0001, "%s: no gun runs faster than 1.16 x the rifle (%.3f m/s)" % [who, fastest])
		_check(speeds.smg[1] == speeds.bizon[1] and speeds.bizon[1] > speeds.pistol[1] and speeds.pistol[1] == speeds.m1917[1]
			and speeds.m1917[1] == speeds[Weapons.SIDEARM][1] and speeds.pistol[1] > speeds.lever[1] and speeds.lever[1] > speeds.ar[1]
			and speeds.ar[1] > speeds.sg[1] and speeds.sg[1] > speeds.ak[1] and speeds.ak[1] == speeds.groza[1]
			and speeds.groza[1] > speeds.sks[1] and speeds.sks[1] > speeds.kar98k[1] and speeds.kar98k[1] == speeds.sniper[1],
			"%s: MP40 = BIZON > pistols > M1887 > M4A1 > M1014 > AK47 = GROZA > SKS > KAR98K = FALCON SR" % who)
		f.free()


## Names keep accented Latin letters as plain ones and say when nothing can be shown; a lobby
## message without its "id" (anyone can publish there) is dropped quietly; a friend request is not
## answered while offline (the relay's copy would bring it back); the settings panel leaves Android
## back to a popup that came in over it.
func _test_lobby_ui_rules() -> void:
	_check(Game.clean_name("José Müller") == "JOSE MULLER" and Game.clean_name("Straße") == "STRASSE"
		and Game.clean_name("Иван") == "" and Game.clean_name("Łukasz-7") == "LUKASZ-7",
		"accented letters become plain letters, other scripts are left out (%s)" % Game.clean_name("José Müller"))
	var saved_profile := Game.profile.duplicate(true)
	var at := Game.autotest
	Game.autotest = "unit"
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var cl := Cloud.new()
	cl.my_id = "me".sha256_text().left(32)
	cl._on_publish(Cloud.ROOT + "/lobby", "{\"t\": \"hi\", \"from\": \"abc\"}".to_utf8_buffer())
	cl._on_publish(Cloud.ROOT + "/u/" + cl.my_id, "{\"t\": \"frq\", \"id\": \"abc\"}".to_utf8_buffer())
	cl._on_publish(Cloud.ROOT + "/lobby", "[1, 2]".to_utf8_buffer())
	_check(cl.peers.is_empty() and cl.friend_requests.is_empty(), "lobby and inbox messages without their id are dropped")
	var x := "asker-x".sha256_text().left(32)
	cl.friend_requests[x] = {"name": "XENA", "t": 1}
	cl.answer_friend(x, false)
	_check(cl.friend_requests.has(x), "a friend request is not answered while the relay is not connected")
	cl.free()
	Game.profile = saved_profile
	Game.autotest = at
	var root := Control.new()
	var sp := SettingsPanel.new()
	root.add_child(sp)
	var alone := sp.covered()
	var popup := Control.new()
	root.add_child(popup)
	var under := sp.covered()
	popup.visible = false
	_check(not alone and under and not sp.covered(), "the settings panel leaves back to a popup shown over it")
	root.free()
