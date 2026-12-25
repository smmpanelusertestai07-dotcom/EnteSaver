## Goldens/Bot/make_bot_fight.gd (brain lane of the Unity port): what Godot 4.7.2 makes of scripts/bot.gd's aim sums
## (_aim_and_shoot on main b2353d6, the file's last commit 3508844: err_deg, the next aim_err, the goal kept under the
## neck), for their C# port WolfArena.Core.Rules.BotFight (ErrorDeg, NextAimErr, AimGoal). The lines below between
## "bot.gd" marks are bot.gd's own as they stand at the pin (bot.gd needs a fighter, a target and a world to run them;
## the sums need none of those): a GDScript float is a double, a Vector3 Godot's float32 vector, and the bot's generator
## is drawn in their order. 600 cases from a seeded generator of the script's own: the three levels' error and random
## ones, tracking times from 0, still and moving targets (some crouching), the eyes on the aim point and far from it,
## and every level aiming at the head or the chest. BotFightGoldenTests replays each case and compares bit for bit
## (the generator's state after each case too).
##
## RUN IT with a user folder of the lane's own and an empty project (<scratch> is the port's scratch folder: never write
## a machine path into a file here; the project folder holds only a project.godot with config_version=5):
##   XDG_DATA_HOME=<scratch>/brain/xdg godot --headless --path <empty project> \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Bot/make_bot_fight.gd -- <empty output folder>
## then diff <output folder>/bot_fight.json with this folder's (PLAN 0.1: regenerate when Godot or bot.gd changes).
## Exit code 0: written; 1: it could not write; 2: wrong arguments. Deterministic: a second run writes the same bytes.
## The encoding (Goldens/Core/make_core.gd's): a float is the IEEE-754 bits of the double that holds it, 16 hex digits;
## a Vector3 [x, y, z] of those; the generator's seed and state as decimal strings (int64).
extends SceneTree

const CASES := 600
const HEAD_CLEAR_M := 0.12        # bot.gd's
const LEVEL_ERROR := [11.0, 7.6, 5.0]   # bot.gd DIFF's "error", EASY to HARD


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --path <empty project> -s make_bot_fight.gd -- <empty output folder>")
		quit(2)
		return
	var src := RandomNumberGenerator.new()
	src.seed = 20261215
	var rows := []
	for i in CASES:
		var error: float = LEVEL_ERROR[i % 3] if i % 4 != 3 else src.randf_range(0.0, 12.0)
		var track_time: float = 0.0 if i % 7 == 0 else src.randf_range(0.0, 4.0)
		var velocity := Vector3.ZERO if i % 5 == 0 else Vector3(src.randf_range(-7, 7), src.randf_range(-3, 3), src.randf_range(-7, 7))
		var target_crouching := src.randf() < 0.3
		var aim_point := Vector3(src.randf_range(-40, 40), src.randf_range(0.2, 2.0), src.randf_range(-40, 40))
		var eye := aim_point if i % 37 == 0 else Vector3(src.randf_range(-40, 40), src.randf_range(0.4, 1.7), src.randf_range(-40, 40))
		var aim_err := Vector3.ZERO if i % 11 == 0 else Vector3(src.randf_range(-1, 1), src.randf_range(-1, 1), src.randf_range(-1, 1))
		var difficulty: int = i % 3
		var aim_head := (i / 3) % 2 == 1
		var seed := src.randi()
		var rng := RandomNumberGenerator.new()
		rng.seed = seed
		var aim_err_in := aim_err
		# ---- bot.gd _aim_and_shoot (target.velocity: velocity; target.crouching: target_crouching; float(p.error): error;
		# eye_position(): eye) ----
		var tv := Vector2(velocity.x, velocity.z).length()
		var err_deg := float(error) * (1.0 + 1.4 * exp(-track_time * 1.6)) * (0.75 + tv / 5.0 * 0.6)
		if target_crouching:
			err_deg *= 1.1
		var dist := eye.distance_to(aim_point)
		var err_m := tan(deg_to_rad(err_deg)) * dist
		aim_err = aim_err.lerp(Vector3(rng.randf_range(-1, 1), rng.randf_range(-0.6, 0.8), rng.randf_range(-1, 1)).normalized() * err_m * rng.randf(), 0.6)
		var goal := aim_point + aim_err
		if difficulty < 2 and not aim_head:
			# EASY / NORMAL aiming at the chest: the spread stays under the neck, so headshots come
			# only from the bursts aimed at the head (p.head).
			goal.y = minf(goal.y, aim_point.y + HEAD_CLEAR_M)
		# ---- bot.gd ends ----
		rows.append([F(error), F(track_time), FV3(velocity), target_crouching, FV3(aim_point), FV3(eye), FV3(aim_err_in),
			difficulty, aim_head, str(seed), F(err_deg), FV3(aim_err), FV3(goal), str(rng.state)])
	var text := "{\n\"about\": \"bot.gd _aim_and_shoot's aim sums in Godot, per case: [error, track_time, target velocity, target crouching, aim point, eyes, aim_err before, difficulty, aim_head, the bot generator's seed, err_deg, aim_err after, goal, the generator's state after]; floats as double bits. Made by make_bot_fight.gd.\",\n"
	text += "\"godot\": " + JSON.stringify(Engine.get_version_info().string) + ",\n\"cases\": [\n"
	for i in rows.size():
		text += JSON.stringify(rows[i]) + (",\n" if i < rows.size() - 1 else "\n")
	text += "]\n}\n"
	var path := String(args[0]).path_join("bot_fight.json")
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("cannot write ", path)
		quit(1)
		return
	f.store_string(text)
	f.close()
	print("wrote ", path, " (", rows.size(), " cases)")
	quit(0)


static func F(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	b.reverse()
	return b.hex_encode()


static func FV3(v: Vector3) -> Array:
	return [F(v.x), F(v.y), F(v.z)]
