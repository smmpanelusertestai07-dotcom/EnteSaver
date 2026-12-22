extends SceneTree
## The rematch lane's golden for the Unity port: Godot 4.7 headless runs the game's own functions and writes what they give
## into results_sides.json, in the folder given after "--":
##   names     scripts/results_screen.gd: side_names(seed) and tagline(kind, seed) for given seeds (small, below 0, whole 64 bits)
##   matches   scripts/cloud.gd: match_seed("sides") of a match whose room and MAC key come from a match server's room id as
##             the Unity client makes its talk room's (OnlineTalk.cs MatchTalkKeys: HMAC-SHA256 under the id of "talk room",
##             its first 16 bytes in hex, and of "talk mac"), then side_names and tagline of it: [room id, room, mac hex, seed,
##             the two names, the victory's and the defeat's line]
## The functions and what they read are cut from the files at run time (their own source, compiled as they stand), so nothing of
## the project is loaded: any folder with an empty project.godot does as the project. A seed is written as text (64 bits).
##   godot --headless --path <a folder with an empty project.godot> -s <this file> -- <worktree>/LoneWolfArena/scripts \
##       <worktree>/LoneWolfArena/Unity/Goldens/UI <pin>
## Exit code 0 = written. Regenerate when the pin moves past a change to SIDE_NAMES, TAGLINES, side_names, tagline or match_seed.

const SEEDS := [0, 1, 2, 3, 7, 19, 20, 21, 42, 12345, 4294967295, 4294967296, -1, -2, -20, -4294967297, 9223372036854775807,
	-9223372036854775807, 6148914691236517205, -6148914691236517206]
const ROOMS := ["q-0123456789abcdef01234567", "q-fedcba9876543210fedcba98", "m-7f3a9c5e1b2d4f60718293a4", "c-00000000", "t-42-1", "ROOM"]


func _init() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() < 3:
		printerr("give: <scripts folder> <output folder> <pin>")
		quit(1)
		return
	var results := FileAccess.get_file_as_string(args[0].path_join("results_screen.gd"))
	var cloud := FileAccess.get_file_as_string(args[0].path_join("cloud.gd"))
	var src := "extends RefCounted\n\nvar _crypto := Crypto.new()\nvar _mac := PackedByteArray()\nvar _room := \"\"\n\n"
	for part: String in [_const(results, "SIDE_NAMES"), _const(results, "TAGLINES"), _func(results, "static func side_names("),
			_func(results, "static func tagline("), _func(cloud, "func match_seed(")]:
		if part.is_empty():
			printerr("a source no longer has the expected shape: update this script")
			quit(1)
			return
		src += part + "\n"
	var script := GDScript.new()
	script.source_code = src
	if script.reload() != OK:
		printerr("the functions do not compile alone: update this script")
		quit(1)
		return
	var game: RefCounted = script.new()
	var names := []
	for s: int in SEEDS:
		names.append(_row(game, s))
	var matches := []
	var hmac := Crypto.new()
	for id: String in ROOMS:
		var key := id.to_utf8_buffer()
		game.set("_room", hmac.hmac_digest(HashingContext.HASH_SHA256, key, "talk room".to_utf8_buffer()).hex_encode().substr(0, 32))
		game.set("_mac", hmac.hmac_digest(HashingContext.HASH_SHA256, key, "talk mac".to_utf8_buffer()))
		var row := _row(game, int(game.call("match_seed", "sides")))
		row["id"] = id
		row["room"] = game.get("_room")
		row["mac"] = (game.get("_mac") as PackedByteArray).hex_encode()
		matches.append(row)
	var out := {"pin": args[2], "names": names, "matches": matches}
	var f := FileAccess.open(args[1].path_join("results_sides.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(out, "\t") + "\n")
	f.close()
	quit(0)


func _row(game: RefCounted, s: int) -> Dictionary:
	var lines := {}
	for kind: String in ["victory", "defeat", "draw", "invalid"]:
		lines[kind] = game.call("tagline", kind, s)
	return {"seed": str(s), "names": Array(game.call("side_names", s)), "lines": lines}


## A constant of `text` with its value's further lines.
func _const(text: String, name: String) -> String:
	var at := text.find("\nconst " + name + " ")
	if at < 0:
		return ""
	var open := text.find(":= ", at) + 3
	var close := {"[": "]", "{": "}"}
	var end := text.find("\n" + close[text[open]] + "\n", open) if text[open] == "{" else text.find("]\n", open)
	return text.substr(at + 1, end + (2 if text[open] == "{" else 1) - at - 1) + "\n" if end > 0 else ""


## A function of `text` with its body.
func _func(text: String, head: String) -> String:
	var at := text.find("\n" + head)
	if at < 0:
		return ""
	var end := text.find("\n\n\n", at)
	return text.substr(at + 1, (end if end > 0 else text.length()) - at - 1) + "\n"
