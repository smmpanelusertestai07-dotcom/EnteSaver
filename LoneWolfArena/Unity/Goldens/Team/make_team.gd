extends SceneTree
## unity/squad STEP 1: the goldens of DUO / SQUAD's pure rules, made by the real Godot game on main (the worktree's own
## LoneWolfArena: team_arena.gd and fighter.gd run as they are). One file, team.json, read by the squad lane's Unity
## tests (Tests/Core.Rules/Combat/TeamRulesGoldenTests.cs):
##   sources        the Godot files this golden runs
##   constants      fighter.gd's KNOCK_HP, BLEED_S, KNOCK_SPEED, REVIVE_S, REVIVE_HP, REVIVE_RANGE; team_arena.gd's
##                  TEAM_ROUNDS_TO_WIN, TEAM_PREP_S, REVIVE_CANCEL_M, SPAWN_SIDE, SPAWN_BACK, ENEMY_TEAM_NAME,
##                  SHADOW_CUT_M, SHADOW_CUT_S, BOT_OUTFITS; arena.gd's BOT_NAMES
##   spawns         team_gd.spawn_spot(base, yaw, i) for the map's two spawns and a few other bases and yaws
##   bleed          a knocked Bot left alone: its knock_hp after each physics step of BLEED_STEP s, until it is out
##   offline        team_gd.offline_match(n, mode, diff) (the profile's name and bundle as given in "profile")
##   link           team_gd.link_match(size, coop, host, guest, am_host, seed, diff) over sizes, coop, sides, seeds
##   link_roster    team_gd.link_roster(size, roster, my_id, host_id, seed) over good and refused rosters
## Godot space throughout: right-handed, -Z forward, Y up, radians; GDScript floats are doubles, a Vector3's parts
## float32 (written as the doubles they are).
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file.

const MAIN := "46a80e5"
const SOURCES := ["scripts/team_arena.gd", "scripts/fighter.gd", "scripts/arena.gd", "scripts/map_builder.gd"]
const BLEED_STEP := 1.0 / 60.0

var _failed := false
var team_gd: Variant           # the game's scripts, loaded once the autoloads are up (their names are not this
var fighter_gd: Variant        # script's to compile with)
var bot_gd: Variant
var map_gd: Variant


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_team: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
		quit(2)
		return
	_run()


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
	printerr("make_team FAIL: ", why)


func _run() -> void:
	await process_frame
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --path . -s make_team.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	team_gd = load("res://scripts/team_arena.gd")
	fighter_gd = load("res://scripts/fighter.gd")
	bot_gd = load("res://scripts/bot.gd")
	map_gd = load("res://scripts/map_builder.gd")
	for sc: Variant in [team_gd, fighter_gd, bot_gd, map_gd]:
		if not sc is GDScript or not (sc as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	var golden := {
		"main": MAIN,
		"space": "godot (right-handed, -Z forward, Y up, radians)",
		"sources": SOURCES,
		"constants": _constants(),
		"spawns": _spawns(),
		"bleed": _bleed(),
		"offline": _offline(),
		"link": _link(),
		"link_roster": _link_roster(),
	}
	if _failed:
		quit(1)
		return
	var f := FileAccess.open(out.path_join("team.json"), FileAccess.WRITE)
	if f == null:
		_fail("cannot write team.json: %s" % error_string(FileAccess.get_open_error()))
		quit(1)
		return
	f.store_string(_json(golden, "") + "\n")
	f.close()
	print("make_team: wrote team.json")
	quit(0)


func _constants() -> Dictionary:
	return {
		"KNOCK_HP": fighter_gd.KNOCK_HP, "BLEED_S": fighter_gd.BLEED_S, "KNOCK_SPEED": fighter_gd.KNOCK_SPEED,
		"REVIVE_S": fighter_gd.REVIVE_S, "REVIVE_HP": fighter_gd.REVIVE_HP, "REVIVE_RANGE": fighter_gd.REVIVE_RANGE,
		"TEAM_ROUNDS_TO_WIN": team_gd.TEAM_ROUNDS_TO_WIN, "TEAM_PREP_S": team_gd.TEAM_PREP_S,
		"REVIVE_CANCEL_M": team_gd.REVIVE_CANCEL_M, "SPAWN_SIDE": team_gd.SPAWN_SIDE,
		"SPAWN_BACK": team_gd.SPAWN_BACK, "ENEMY_TEAM_NAME": team_gd.ENEMY_TEAM_NAME,
		"SHADOW_CUT_M": team_gd.SHADOW_CUT_M, "SHADOW_CUT_S": team_gd.SHADOW_CUT_S,
		"BOT_OUTFITS": team_gd.BOT_OUTFITS, "BOT_NAMES": team_gd.BOT_NAMES,
	}


## [base, yaw, index, spot] rows: the map's two spawns first (index 0..3 each), then other bases and yaws.
func _spawns() -> Dictionary:
	var mb: Variant = map_gd.new()
	var bases: Array = [[mb.spawn_a, mb.spawn_a_yaw], [mb.spawn_b, mb.spawn_b_yaw],
		[Vector3(3.5, 0.25, -7.75), 0.7], [Vector3(-12.0, 1.5, 4.0), -2.6], [Vector3.ZERO, PI], [Vector3(0.1, 0, 0.2), 0.0]]
	var rows := []
	for b: Array in bases:
		var base: Vector3 = b[0]
		var yaw: float = b[1]
		for i in 4:
			var p: Vector3 = team_gd.spawn_spot(base, yaw, i)
			rows.append([base.x, base.y, base.z, yaw, i, p.x, p.y, p.z])
	return {"columns": ["bx", "by", "bz", "yaw", "index", "x", "y", "z"], "rows": rows,
		"map": {"HX": map_gd.HX, "AL_D": map_gd.AL_D, "AL_HW": map_gd.AL_HW}}


## A Bot of team 0 knocked by a hit and left to bleed: knock_hp after each step (fighter.gd _physics_process's bleed
## as the Bot's own tick runs it), the step it ran out at and the cause it was left with.
func _bleed() -> Dictionary:
	var a: Variant = bot_gd.new()
	var b: Variant = bot_gd.new()
	a.team = 0
	b.team = 1
	var finished := [0, -1]
	b.knock_finished.connect(func(_v: Variant, k: Variant, h: bool) -> void:
		finished[0] += 1
		if k != null or h:
			_fail("a bleed-out has no killer and no headshot"))
	b.take_damage(9999.0, "body", a, Vector3.ZERO)
	if not b.knocked or b.knock_hp != fighter_gd.KNOCK_HP:
		_fail("the Bot was not knocked")
	var hps := []
	var step := 0
	while b.knock_hp > 0.0 and step < 4000:
		step += 1
		# fighter.gd _physics_process's bleed, as written there (the Bot is not in the tree here)
		if b.knocked and not b.frozen and b.revived_by == null and b.knock_hp > 0.0:
			b.knock_hp = maxf(b.knock_hp - fighter_gd.KNOCK_HP / fighter_gd.BLEED_S * BLEED_STEP, 0.0)
			if b.knock_hp <= 0.0:
				b.last_hit_cause = "bleed"
				b.knock_finished.emit(b, null, false)
		hps.append(b.knock_hp)
	var out := {"step_s": BLEED_STEP, "knock_hp": hps, "out_at_step": step, "finished": finished[0],
		"cause": b.last_hit_cause, "alive": b.alive, "knocked": b.knocked}
	a.free()
	b.free()
	return out


func _offline() -> Array:
	var game: Node = root.get_node_or_null("Game")             # the autoload (not a name this script compiles with)
	if game == null:
		_fail("the Game autoload is not up")
		return []
	var rows := []
	for n in [1, 2, 4]:
		for diff in [-1, 0, 2, 5]:
			rows.append({"players_a_team": n, "mode_id": "training" if n != 1 else "solo", "diff": diff,
				"profile": {"name": String(game.profile.name), "bundle": String(game.profile.bundle)},
				"match": team_gd.offline_match(n, "training" if n != 1 else "solo", diff)})
	return rows


func _link() -> Array:
	var host := {"id": "AAAA", "name": "HOSTY", "bundle": "neon"}
	var guest := {"id": "BBBB", "name": "GUESTY", "bundle": "royal"}
	var rows := []
	for size in [2, 4]:
		for coop: bool in [true, false]:
			for am_host: bool in [true, false]:
				for seed_value in [1234, 0, -77, 123456789012]:
					rows.append({"size": size, "coop": coop, "am_host": am_host, "seed": seed_value, "diff": 1,
						"host": host, "guest": guest,
						"match": team_gd.link_match(size, coop, host, guest, am_host, seed_value)})
	rows.append({"size": 2, "coop": false, "am_host": true, "seed": 5, "diff": 7, "host": host, "guest": {},
		"match": team_gd.link_match(2, false, host, {}, true, 5, 7)})
	return rows


func _link_roster() -> Array:
	var p := func(slot: int, id: String, team: int) -> Dictionary:
		return {"slot": slot, "id": id, "name": "P" + id, "bundle": "neon", "team": team}
	var cases := [
		{"size": 2, "roster": [p.call(3, "D", 1), p.call(0, "A", 0), p.call(1, "B", 0), p.call(2, "C", 1)], "my_id": "C", "host_id": "A"},
		{"size": 4, "roster": [p.call(0, "A", 0), p.call(5, "E", 1)], "my_id": "A", "host_id": "E"},
		{"size": 3, "roster": [p.call(0, "A", 0), p.call(1, "B", 1)], "my_id": "A", "host_id": "A"},
		{"size": 2, "roster": [p.call(0, "A", 0), p.call(1, "A", 1)], "my_id": "A", "host_id": "A"},
		{"size": 2, "roster": [p.call(0, "A", 0), p.call(1, "B", 0)], "my_id": "A", "host_id": "A"},
		{"size": 2, "roster": [p.call(0, "A", 0), p.call(1, "B", 1)], "my_id": "Z", "host_id": "A"},
		{"size": 2, "roster": [p.call(0, "A", 0), p.call(1, "B", 1)], "my_id": "A", "host_id": "Z"},
		{"size": 2, "roster": [p.call(0, "A", 0), p.call(1, "B", 2)], "my_id": "A", "host_id": "A"},
		{"size": 2, "roster": [p.call(0, "A", 0), p.call(1, "", 1)], "my_id": "A", "host_id": "A"},
		{"size": 2, "roster": [p.call(0, "A", 0), p.call(1, "B", 0), p.call(2, "C", 0), p.call(3, "D", 1)], "my_id": "A", "host_id": "A"},
		{"size": 2, "roster": [p.call(0, "A", 0), 7], "my_id": "A", "host_id": "A"},
	]
	var rows := []
	for c: Dictionary in cases:
		var row := c.duplicate()
		row["seed"] = 42
		row["match"] = team_gd.link_roster(int(c.size), c.roster, String(c.my_id), String(c.host_id), 42)
		rows.append(row)
	return rows


## JSON with full double precision (shortest round trip) and one line per list of plain values (make_combat.gd _json).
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
