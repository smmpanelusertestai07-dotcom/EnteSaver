extends SceneTree
## Godot-made golden of how the Godot game's files are read and written as text, for the Unity port's
## FileStore (data lane, Scripts/App/Platform/FileStore.cs; PLAN 2.5, 3.5): every save in user:// is read with
## FileAccess.get_file_as_string (game.gd read_json, cache_cleaner.gd, server_api.gd ...) and written with
## FileAccess.store_string (game.gd write_json), so the Unity game must decode and encode the bytes exactly as
## Godot 4.7.2 does, also for a file cut short or damaged (a NUL ends the text; a byte order mark is skipped;
## a broken UTF-8 sequence becomes U+FFFD by Godot's own rules), and list, find and rename files as DirAccess
## and FileAccess do. It reads no game script: its source is the engine (filestore.json names the version).
##
## Run it with Godot 4.7.2 on the data lane's worktree, with the lane's own user folder (<scratch> is the lane's
## scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/data/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Save/make_filestore.gd -- <empty output folder> <pin>
## Then compare <output folder>/filestore.json with this folder's (cmp) and copy it over when Godot's version
## changed. It writes only inside the output folder (its files under work/ are deleted again) and never
## touches user://. Exit code 0: written; 2: wrong arguments. Deterministic: a second run writes the same bytes.

## The seed of the damaged texts (RandomNumberGenerator: the same bytes in every run of Godot 4.7.2).
const SEED := 20261209
const FUZZ_CASES := 1200

## Named texts as bytes (hex), each read back as Godot reads a save.
const READS := [
	["ascii", "616263"],
	["bom", "efbbbf616263"],
	["bom_only", "efbbbf"],
	["bom_twice", "efbbbfefbbbf61"],
	["bom_cut", "efbb61"],
	["empty", ""],
	["crlf", "7b0d0a7d0d0a"],
	["cr_only", "610d62"],
	["tabs_json", "7b0a092261223a20312e300a7d"],
	["nul_middle", "6162006364"],
	["nul_first", "00616263"],
	["nul_tail", "7b7d000000"],
	["two_bytes", "c3a9"],
	["three_bytes", "e282ac"],
	["four_bytes", "f09f9880"],
	["max_code_point", "f48fbfbf"],
	["above_max", "f4908080"],
	["surrogate", "eda080"],
	["below_surrogates", "ed9fbf"],
	["overlong_two", "c0af"],
	["overlong_three", "e080af"],
	["overlong_four", "f08080af"],
	["cut_two_at_end", "61c3"],
	["cut_three_at_end", "61e282"],
	["cut_four_at_end", "61f09f98"],
	["cut_three_then_ascii", "61e28241"],
	["cut_four_then_ascii", "f09f9841"],
	["cut_then_nul", "e2820041"],
	["lone_continuation", "6180"],
	["continuations", "80bfbf"],
	["invalid_leads", "f8fcfeff41"],
	["five_bytes", "f888808080"],
	["six_bytes", "fc8480808080"],
	["f5_lead", "f5808080"],
	["f5_cut", "f58041"],
	["name_with_accents", "7b226e616d65223a2022c389c3a9c3b1227d"],
]

## Texts written with store_string (code points, hex): the bytes Godot puts in the file.
const WRITES := [
	["ascii", "61 62 63"],
	["accents_emoji", "e9 1f600"],
	["newline", "61 a 62"],
	["crlf", "61 d a 62"],
	["empty", ""],
	["feff_first", "feff 61"],
	["json", "7b a 9 22 6e 22 3a 20 22 57 4f 4c 46 22 a 7d"],
	["cjk", "72fc 7684"],
]


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or not DirAccess.dir_exists_absolute(args[0]):
		printerr("usage: -- <existing empty output folder (absolute)> <pin>")
		quit(2)
		return
	var out: String = args[0]
	var work := out.path_join("work")
	DirAccess.make_dir_recursive_absolute(work)
	var reads := []
	for r: Array in READS:
		reads.append(_read_case(work, r[0], r[1]))
	var rng := RandomNumberGenerator.new()
	rng.seed = SEED
	# Byte ranges where UTF-8's rules change, drawn alike so every kind of broken sequence comes up.
	var pools := [[0x00, 0x00], [0x01, 0x7f], [0x80, 0x8f], [0x90, 0x9f], [0xa0, 0xbf], [0xc0, 0xc1], [0xc2, 0xdf],
		[0xe0, 0xe0], [0xe1, 0xec], [0xed, 0xed], [0xee, 0xef], [0xf0, 0xf0], [0xf1, 0xf3], [0xf4, 0xf4], [0xf5, 0xf7],
		[0xf8, 0xfb], [0xfc, 0xfd], [0xfe, 0xff]]
	for i in FUZZ_CASES:
		var b := PackedByteArray()
		for j in rng.randi_range(1, 10):
			var pool: Array = pools[rng.randi_range(0, pools.size() - 1)]
			if pool[0] == 0 and rng.randf() < 0.7:
				pool = [0x01, 0x7f]
			b.append(rng.randi_range(pool[0], pool[1]))
		reads.append(_read_case(work, "fuzz_%04d" % i, b.hex_encode()))
	var writes := []
	for w: Array in WRITES:
		var text := ""
		for h: String in (w[1] as String).split(" ", false):
			text += String.chr(h.hex_to_int())
		var p := work.path_join("w.txt")
		var f := FileAccess.open(p, FileAccess.WRITE)
		f.store_string(text)
		f.close()
		writes.append({"name": w[0], "text": w[1], "bytes": FileAccess.get_file_as_bytes(p).hex_encode()})
		DirAccess.remove_absolute(p)
	var folder := _folder_case(work)
	DirAccess.remove_absolute(work)
	var golden := {
		"about": "How Godot reads and writes a save's text and finds its files (make_filestore.gd says how it was made): "
			+ "reads[].in is a file's bytes (hex) and reads[].out the code points (hex) FileAccess.get_file_as_string "
			+ "returns; writes[].text is a text's code points and writes[].bytes what store_string writes; folder is "
			+ "DirAccess.get_files_at, FileAccess.file_exists, rename_absolute and FileAccess.open(WRITE) on a folder "
			+ "the script filled.",
		"godot": _godot_version(),
		"pin": args[1],
		"seed": SEED,
		"reads": reads,
		"writes": writes,
		"folder": folder,
	}
	var fo := FileAccess.open(out.path_join("filestore.json"), FileAccess.WRITE)
	fo.store_string(JSON.stringify(golden, "\t", false) + "\n")
	fo.close()
	print("[golden] filestore.json: %d reads, %d writes" % [reads.size(), writes.size()])
	quit(0)


## A file with these bytes, read back as the game reads a save.
func _read_case(work: String, name: String, hex: String) -> Dictionary:
	var p := work.path_join("r.bin")
	var f := FileAccess.open(p, FileAccess.WRITE)
	f.store_buffer(hex.hex_decode())
	f.close()
	var text := FileAccess.get_file_as_string(p)
	DirAccess.remove_absolute(p)
	var cps := PackedStringArray()
	for i in text.length():
		cps.append("%x" % text.unicode_at(i))
	return {"name": name, "in": hex, "out": " ".join(cps)}


## The folder rules: what get_files_at lists (sorted by code point, no folders, no hidden names: U+FF01 comes
## before U+1F600, which UTF-16 code units would sort the other way round), file_exists on a folder,
## get_files_at on a missing folder, rename over a file and from a missing one, a file opened for writing in a
## missing folder.
func _folder_case(work: String) -> Dictionary:
	var dir := work.path_join("folder")
	DirAccess.make_dir_recursive_absolute(dir.path_join("sub"))
	var names := ["b.json", "a.json", "B.json", ".hidden", "Z.bak", "a.json.unreadable-12", "_x", "10.txt", "9.txt",
		"settings.json.bak", "net_identity.key", String.chr(0x1F600) + ".txt", String.chr(0xFF01) + ".txt"]
	for n: String in names:
		var f := FileAccess.open(dir.path_join(n), FileAccess.WRITE)
		f.store_string(n)
		f.close()
	var listed := DirAccess.get_files_at(dir)
	var on_folder := FileAccess.file_exists(dir.path_join("sub"))
	var missing := DirAccess.get_files_at(dir.path_join("missing"))
	var rename_over := DirAccess.rename_absolute(dir.path_join("a.json"), dir.path_join("b.json"))
	var after := FileAccess.get_file_as_string(dir.path_join("b.json"))
	var a_left := FileAccess.file_exists(dir.path_join("a.json"))
	var rename_missing := DirAccess.rename_absolute(dir.path_join("missing.json"), dir.path_join("b.json"))
	var into_missing := FileAccess.open(dir.path_join("missing/x.json"), FileAccess.WRITE) != null
	for n: String in DirAccess.get_files_at(dir):
		DirAccess.remove_absolute(dir.path_join(n))
	DirAccess.remove_absolute(dir.path_join(".hidden"))
	DirAccess.remove_absolute(dir.path_join("sub"))
	DirAccess.remove_absolute(dir)
	return {
		"written": names,
		"get_files_at": Array(listed),
		"file_exists_on_a_folder": on_folder,
		"get_files_at_missing": Array(missing),
		"rename_over_a_file": rename_over,
		"text_after_rename": after,
		"source_left_after_rename": a_left,
		"rename_from_missing": rename_missing,
		"open_write_in_missing_folder": into_missing,
	}


func _godot_version() -> String:
	var v := Engine.get_version_info()
	return "%d.%d.%d-%s" % [v.major, v.minor, v.patch, v.status]
