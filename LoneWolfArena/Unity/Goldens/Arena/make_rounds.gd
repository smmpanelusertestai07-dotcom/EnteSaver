extends SceneTree
## unity/arena STEP 2b: the golden of arena.gd's round's end, made by the real Godot game at the pin 19eeff1 (the
## worktree's own LoneWolfArena: arena.gd, hud.gd's result state, map_builder.gd, player.gd, bot.gd and round_rules.gd
## run as they are). One file, rounds.json, read by the arena lane's Unity tests (Tests/Game/Arena/ArenaRoundsTests.cs):
##   constants         arena.gd's BREAK_TIME, MAX_ROUNDS, PREP_TIME, PREP_SHORT, game.gd's ROUNDS_TO_WIN, the physics
##                     tick, RoundRules' BREAK_RESULT_AT and results_at(won) for both.
##   match_over_after  arena.gd's static match_over_after(r, mine, theirs, goal) over rounds 1-10, 0-5 rounds won each
##                     side and goals 1, 2 and 5: [r, mine, theirs, goal, 1 when over].
##   death_cause       death_cause(victim, killer) for each last_hit_cause the game sets ("", "frag", "zone", "fall",
##                     "self", "left", "bleed") with the killer the other fighter, the victim itself or none:
##                     [cause, killer, what it gives]; how_down the same for _how_down(player, killer) (the player down,
##                     nobody's _down_cause noted: its fallback).
##   matches           matches played through arena.gd's own functions, each from a fresh arena on the built CARGO CAGE
##                     with the real Player and Bot put down as _spawn_fighters puts them (their own _process and
##                     _physics_process off: only the arena moves them) and a HUD that notes each call (make_rounds_hud.gd);
##                     _physics_process is called by hand, one 1/60 s tick at a time. Each match lists its steps, each
##                     step what was done, then the HUD's calls and the "[LoneWolf]" marks it made (Game._marks is
##                     cleared as each match starts: a run's own), then the arena's state after it.
## A step's "do": ["prep"] (the first _start_prep, as _ready starts the match), ["fight"] (prep_left set to half a tick,
## then one tick: _start_fight), ["ticks", n], ["until_phase", p, most] (ticks until phase p: "taken" says how many),
## ["until_results", most] (ticks until _show_results came: the results are the next part, so make_rounds_arena.gd only
## notes the tick), ["move", "bot", x, y, z] (global_position, velocity zero: as _place_dummy moves it), ["aim", who, yaw]
## (aim_yaw), ["down", who, cause] (alive false and last_hit_cause = cause: what the round's end reads of a fighter
## eliminated; the elimination itself, die() and _on_fighter_died's bookkeeping, comes with the fighters' health),
## ["end_round", winner, headshot, timed_out, killer] (_end_round: "player", "bot" or "" for none) and
## ["timeout", my_hp, their_hp] (_timeout with both HP given).
## The doubles the tests compare to the bit (the clocks: prep_left, time_left, elapsed, match_time, _break_t, _end_t, the
## time outside the zone, the zone's radius) are their IEEE-754 bits, 16 hex digits ("3ff8000000000000" is 1.5), as
## Goldens/Rules writes them. Godot space throughout: right-handed, -Z forward, Y up.
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there), and
## writes nothing there: the matches are counted beforehand (_counted, so Game.count_match never saves the profile) and
## the pick is never saved (make_rounds_arena.gd). The output folder is the only argument: no machine path is written
## into a committed file. The game's scripts are loaded at run time (load()): a -s script is compiled before the
## autoloads exist, and the game's code names them.

const PIN := "19eeff1"
const SEED := 11
const CAUSES := ["", "frag", "zone", "fall", "self", "left", "bleed"]

## The matches: [name, rounds_to_win, practice, steps].
var MATCHES := [
	["two_wins_to_a_draw", 2, false, [
		["prep"], ["fight"], ["move", "bot", 40.0, 0.0, 3.0], ["aim", "player", 1.0], ["ticks", 30],
		["down", "bot", ""], ["end_round", "player", true, false, "player"],
		["ticks", 60], ["until_phase", 0, 2000],
		["fight"], ["ticks", 30], ["timeout", 120.0, 200.0], ["timeout", 200.0, 100.0], ["until_phase", 0, 2000],
		["fight"], ["ticks", 12], ["timeout", 150.25, 150.0], ["ticks", 30], ["until_results", 2000]]],
	["shot_by_the_bot", 1, false, [
		["prep"], ["fight"], ["ticks", 6], ["down", "player", ""], ["end_round", "bot", true, false, "bot"],
		["until_results", 2000]]],
	["the_bots_frag", 1, false, [
		["prep"], ["fight"], ["down", "player", "frag"], ["end_round", "bot", false, false, "bot"]]],
	["the_player_in_the_zone", 1, false, [
		["prep"], ["fight"], ["down", "player", "zone"], ["end_round", "bot", false, false, ""]]],
	["the_player_falls", 1, false, [
		["prep"], ["fight"], ["down", "player", "fall"], ["end_round", "bot", false, false, ""]]],
	["the_players_own_frag", 1, false, [
		["prep"], ["fight"], ["down", "player", "self"], ["end_round", "bot", false, false, ""]]],
	["the_bot_shot", 1, false, [
		["prep"], ["fight"], ["ticks", 6], ["down", "bot", ""], ["end_round", "player", false, false, "player"],
		["ticks", 30], ["until_results", 2000]]],
	["the_bot_in_the_zone", 1, false, [
		["prep"], ["fight"], ["down", "bot", "zone"], ["end_round", "player", false, false, ""]]],
	["the_bot_falls", 1, false, [
		["prep"], ["fight"], ["down", "bot", "fall"], ["end_round", "player", false, false, ""]]],
	["the_bots_own_frag", 1, false, [
		["prep"], ["fight"], ["down", "bot", "self"], ["end_round", "player", false, false, ""]]],
	["higher_hp_wins", 1, false, [
		["prep"], ["fight"], ["ticks", 6], ["timeout", 200.0, 150.0], ["until_results", 2000]]],
	["half_a_point_decides", 1, false, [
		["prep"], ["fight"], ["timeout", 150.0, 150.5], ["until_results", 2000]]],
	["practice_ends_at_once", 5, true, [
		["prep"], ["fight"], ["ticks", 6], ["down", "player", "fall"], ["end_round", "bot", false, false, ""]]],
	["nine_drawn_rounds", 5, false, [
		["prep"], ["fight"], ["timeout", 200.0, 200.0], ["until_phase", 0, 2000],
		["fight"], ["timeout", 180.0, 180.4], ["until_phase", 0, 2000],
		["fight"], ["timeout", 200.0, 200.0], ["until_phase", 0, 2000],
		["fight"], ["timeout", 200.0, 200.0], ["until_phase", 0, 2000],
		["fight"], ["timeout", 200.0, 200.0], ["until_phase", 0, 2000],
		["fight"], ["timeout", 200.0, 200.0], ["until_phase", 0, 2000],
		["fight"], ["timeout", 200.0, 200.0], ["until_phase", 0, 2000],
		["fight"], ["timeout", 200.0, 200.0], ["until_phase", 0, 2000],
		["fight"], ["timeout", 200.0, 200.0], ["until_results", 2000]]],
]

var arena_gd                            # the game's scripts (untyped: their constants are read by name)
var rounds_arena_gd
var rounds_hud_gd
var map_gd
var rules_gd
var player_gd
var bot_gd
var weapons_gd
var game                                # the Game autoload (untyped; found at run time: see the header)
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_rounds: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_rounds FAIL: ", why)


func _here(file_name: String) -> String:
	return (get_script() as Script).resource_path.get_base_dir().path_join(file_name)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_rounds.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	game = root.get_node("Game")
	arena_gd = load("res://scripts/arena.gd")
	rounds_arena_gd = load(_here("make_rounds_arena.gd"))
	rounds_hud_gd = load(_here("make_rounds_hud.gd"))
	map_gd = load("res://scripts/map_builder.gd")
	rules_gd = load("res://scripts/round_rules.gd")
	player_gd = load("res://scripts/player.gd")
	bot_gd = load("res://scripts/bot.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	for s: Variant in [arena_gd, rounds_arena_gd, rounds_hud_gd, map_gd, rules_gd, player_gd, bot_gd, weapons_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a script did not load")
			quit(1)
			return
	if Engine.physics_ticks_per_second != 60:
		_fail("physics_ticks_per_second is %d, the game runs 60" % Engine.physics_ticks_per_second)
	if Engine.time_scale != 1.0:
		_fail("Engine.time_scale is %f" % Engine.time_scale)
	if FileAccess.file_exists("user://profile.json") or FileAccess.file_exists("user://settings.json"):
		_fail("the user folder holds a saved profile or settings: the golden needs a new install's")
		quit(1)
		return
	var holder := Node3D.new()
	holder.name = "Map"
	root.add_child(holder)
	var map: Variant = map_gd.new()
	map.build(holder)
	var dt := 1.0 / Engine.physics_ticks_per_second
	var g := {"pin": PIN, "godot": Engine.get_version_info().string, "space": "godot (right-handed, -Z forward, Y up)",
		"source": "scripts/arena.gd match_over_after, death_cause, _how_down, _timeout, _end_round, _freeze_all, _conclude, _show_match_end, _physics_process's BREAK and END, _next_round, _start_prep"}
	g["constants"] = {"BREAK_TIME": _bits(arena_gd.BREAK_TIME), "MAX_ROUNDS": arena_gd.MAX_ROUNDS,
		"PREP_TIME": _bits(arena_gd.PREP_TIME), "PREP_SHORT": _bits(arena_gd.PREP_SHORT), "ROUNDS_TO_WIN": game.ROUNDS_TO_WIN,
		"delta": _bits(dt), "BREAK_RESULT_AT": _bits(rules_gd.BREAK_RESULT_AT), "results_at_won": _bits(rules_gd.results_at(true)),
		"results_at_lost": _bits(rules_gd.results_at(false))}
	var over := []
	for goal: int in [1, 2, 5]:
		for r in range(1, 11):
			for mine in range(0, 6):
				for theirs in range(0, 6):
					over.append([r, mine, theirs, goal, 1 if arena_gd.match_over_after(r, mine, theirs, goal) else 0])
	g["match_over_after"] = over
	var matches := []
	for m: Array in MATCHES:
		var a: Variant = _new_arena(holder, map, int(m[1]), bool(m[2]))
		if a == null:
			quit(1)
			return
		if matches.is_empty():
			_causes(g, a)
		matches.append(_play(a, String(m[0]), m[3], dt))
		holder.remove_child(a)
		a.free()
	g["matches"] = matches
	holder.queue_free()
	if FileAccess.file_exists("user://profile.json") or FileAccess.file_exists("user://settings.json"):
		_fail("the run saved a profile or settings into the user folder")
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("rounds.json"), FileAccess.WRITE)
	if f == null:
		_fail("cannot write rounds.json: %s" % error_string(FileAccess.get_open_error()))
		quit(1)
		return
	f.store_string(_json(g, "") + "\n")
	f.close()
	print("make_rounds wrote rounds.json")
	quit(0)


## A fresh arena on `map` as arena.gd's _ready and _spawn_fighters set one up offline (the map's numbers, the zone, the
## fighters at their spawns, the HUD), counted beforehand (see the header), its _rng seeded SEED; its own
## _physics_process off (called by hand) and the fighters' too.
func _new_arena(holder: Node3D, map: Variant, goal: int, practice: bool) -> Variant:
	var a: Variant = rounds_arena_gd.new()
	a.name = "RoundsArena"
	a.map = map
	holder.add_child(a)
	a.set_physics_process(false)
	a._rng.seed = SEED
	a.obstacles = map.obstacles
	a.cover_points = map.cover_points
	a.map_rect = map.map_rect
	a.map_name = map.map_name
	a.zone_center = map.zone_center
	a.zone_start_radius = rules_gd.zone_start_for(map.map_rect, map.zone_start_radius, false)
	a.practice = practice
	a.mode = "training"
	a.mode_name = game.mode_name("training")
	a.rounds_to_win = goal
	a._counted = true
	a._build_zone()
	var pick := String(game.settings.get("last_pick", weapons_gd.DEFAULT_PICK))
	var p: Variant = player_gd.new()
	p.name = "Player"
	p.display_name = String(game.profile.name)
	p.arena = a
	a.add_child(p)
	p.global_position = map.spawn_a
	p.setup_fighter(String(game.profile.bundle), pick)
	p.aim_yaw = map.spawn_a_yaw
	p.hold_fire = true
	a.player = p
	a.fighters.append(p)
	var b: Variant = bot_gd.new()
	b.name = "Bot"
	b.display_name = "BOT " + String(arena_gd.BOT_NAMES[a._rng.randi() % arena_gd.BOT_NAMES.size()])
	b.arena = a
	a.add_child(b)
	b.global_position = map.spawn_b
	var bot_bundles := ["desert", "neon", "shadow", "royal", "default"]
	b.setup_fighter(String(bot_bundles[a._rng.randi() % bot_bundles.size()]), pick)
	b.aim_yaw = map.spawn_b_yaw
	b.configure(int(game.settings.difficulty), p)
	b.hold_fire = true
	b.frozen = true
	if practice:
		b.display_name = arena_gd.DUMMY_NAME
		b.endless_hp = true
		p.endless_hp = true
	a.bot = b
	a.fighters.append(b)
	for f: Node in a.fighters:
		a._outside[f] = 0.0
		f.set_physics_process(false)
		f.set_process(false)
	var hud: Variant = rounds_hud_gd.new()
	a.hud = hud
	return a


## death_cause() and _how_down(player, ...) for each cause and killer (see the header), on `a`'s fighters.
func _causes(g: Dictionary, a: Variant) -> void:
	var rows := []
	var how := []
	for c: String in CAUSES:
		for k: String in ["other", "victim", ""]:
			for victim: Variant in [a.player, a.bot]:
				var other: Variant = a.bot if victim == a.player else a.player
				var killer: Variant = other if k == "other" else (victim if k == "victim" else null)
				victim.last_hit_cause = c
				rows.append([c, k, "player" if victim == a.player else "bot", arena_gd.death_cause(victim, killer)])
				if victim == a.player:
					how.append([c, k, a._how_down(victim, killer)])
				victim.last_hit_cause = ""
	g["death_cause"] = rows
	g["how_down"] = how


## Plays `steps` on arena `a` (see the header): each step's "do", then its calls, marks and the state after it.
func _play(a: Variant, name: String, steps: Array, dt: float) -> Dictionary:
	game._marks.clear()
	var hud: Variant = a.hud
	var out := {"name": name, "rounds_to_win": a.rounds_to_win, "practice": a.practice, "map": a.map_name,
		"player_name": a.player.display_name, "bot_name": a.bot.display_name, "mode_name": a.mode_name, "steps": []}
	var marks_seen := 0
	var calls_seen := 0
	for st: Array in steps:
		var row := {"do": st}
		var kind := String(st[0])
		match kind:
			"prep":
				a._start_prep()
			"fight":
				a.prep_left = 0.5 * dt
				_tick(a, dt)
				if a.phase != 1:
					_fail("%s: the fight did not start" % name)
			"ticks":
				for i in int(st[1]):
					_tick(a, dt)
			"until_phase":
				var n := 0
				while a.phase != int(st[1]) and n < int(st[2]):
					_tick(a, dt)
					n += 1
				if a.phase != int(st[1]):
					_fail("%s: phase %d never came" % [name, int(st[1])])
				row["taken"] = n
			"until_results":
				var n := 0
				while a.results_tick < 0 and n < int(st[1]):
					_tick(a, dt)
					n += 1
				if a.results_tick < 0:
					_fail("%s: the results never came" % name)
				row["taken"] = n
			"move":
				a.bot.global_position = Vector3(float(st[2]), float(st[3]), float(st[4]))
				a.bot.velocity = Vector3.ZERO
			"aim":
				_who(a, String(st[1])).aim_yaw = float(st[2])
			"down":
				var f: Variant = _who(a, String(st[1]))
				f.alive = false
				f.last_hit_cause = String(st[2])
			"end_round":
				a._end_round(_who(a, String(st[1])), bool(st[2]), bool(st[3]), _who(a, String(st[4])))
			"timeout":
				a._timeout(float(st[1]), float(st[2]))
			_:
				_fail("%s: no step %s" % [name, kind])
		var calls: Array = hud.calls
		row["calls"] = calls.slice(calls_seen)
		calls_seen = calls.size()
		var keys: Array = game._marks.keys()
		row["marks"] = keys.slice(marks_seen)
		marks_seen = keys.size()
		row["state"] = _state(a)
		out.steps.append(row)
	return out


func _tick(a: Variant, dt: float) -> void:
	a.ticks += 1
	a._physics_process(dt)


func _who(a: Variant, who: String) -> Variant:
	if who == "player":
		return a.player
	if who == "bot":
		return a.bot
	return null


func _state(a: Variant) -> Dictionary:
	var p: Variant = a.player
	var b: Variant = a.bot
	var hud: Variant = a.hud
	return {"tick": a.ticks, "phase": a.phase, "round": a.round_index, "score": [int(a.score.player), int(a.score.bot)],
		"prep_left": _bits(a.prep_left), "time_left": _bits(a.time_left), "elapsed": _bits(a.elapsed),
		"match_time": _bits(a.match_time), "break_t": _bits(a._break_t), "end_t": _bits(a._end_t),
		"winner": "player" if a._winner == p else ("bot" if a._winner == b else ""), "draw": a._draw,
		"match_over": hud.match_over, "tips_time": hud.tips_time, "victory_cam": p.victory_cam,
		"alive": [p.alive, b.alive], "frozen": [p.frozen, b.frozen], "round_over": [p.round_over, b.round_over],
		"hold_fire": [p.hold_fire, b.hold_fire], "player": _v3(p.global_position) + [p.aim_yaw],
		"bot": _v3(b.global_position) + [b.aim_yaw], "outside": [_bits(a._outside[p]), _bits(a._outside[b])],
		"zone_state": a.zone_state, "zone_radius": _bits(a.zone_radius), "results_tick": a.results_tick,
		"time_scale": Engine.time_scale}


static func _v3(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


## A double's IEEE-754 bits, 16 hex digits, most significant first (make_rules.gd F).
static func _bits(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	b.reverse()
	return b.hex_encode()


## JSON with full double precision (shortest round trip) and one line per list of plain values (a vector, a row),
## so a diff shows what changed (make_motion.gd _json).
static func _json(v: Variant, indent: String) -> String:
	var inner := indent + "\t"
	if v is Dictionary:
		var d: Dictionary = v
		if d.is_empty():
			return "{}"
		var parts := PackedStringArray()
		for k: Variant in d:
			parts.append(inner + JSON.stringify(str(k)) + ": " + _json(d[k], inner))
		return "{\n" + ",\n".join(parts) + "\n" + indent + "}"
	if v is Array:
		var a: Array = v
		var flat := true
		for e: Variant in a:
			if e is Dictionary or e is Array:
				flat = false
				break
		var parts := PackedStringArray()
		if flat:
			for e: Variant in a:
				parts.append(JSON.stringify(e, "", false, true))
			return "[" + ", ".join(parts) + "]"
		for e: Variant in a:
			parts.append(inner + _json(e, inner))
		return "[\n" + ",\n".join(parts) + "\n" + indent + "]"
	return JSON.stringify(v, "", false, true)
