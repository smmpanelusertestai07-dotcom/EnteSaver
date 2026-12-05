extends SceneTree
## Godot-made golden of the shared art the Unity port's world lane copies (PLAN 2.8 "shared art has one copier";
## lanes/world.txt STEP 1b): every texture in assets/textures and every prop collider file
## (assets/props/*_colliders.json) at the pin, with what a Unity copy must match. The EditMode test
## Tests/Game/World/SharedArtTests.cs checks the copies in Assets/WolfArena/Resources/Art (byte for byte, loaded by
## name) and their Unity import settings (Scripts/Editor/Import/WorldImport.cs) against it.
##
## Run it with Godot 4.7.2 on the world lane's worktree (its Godot files are the pin's), with the lane's own user
## folder (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena --import     (once)
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_shared_art.gd -- <absolute output folder> <pin>
## It writes <output folder>/shared_art.json and nothing else (no user:// file). Compare it with the one here (`cmp`)
## and copy it over when the pin moved (PLAN 0.1: regenerate); then the test names every copy that is now stale.
## Exit code 0: written and every self-check passed; 1: a self-check failed (each one printed as "[golden] FAIL");
## 2: wrong arguments. Deterministic: a second run writes the same bytes.
##
## THE FILE. One record per line, sorted by file name.
##   meta        the pin, Godot's version
##   textures    every assets/textures/*.png: file, sha256 and bytes of the file; the PNG itself (width, height,
##               source_format: Godot's Image format of the decoded PNG, alpha: what Image.detect_alpha() finds,
##               "none", "bit" or "blend"); Godot's import settings, the [params] of <file>.import under the
##               names below (PARAMS), channels_identity (no channel remap); what Godot's importer made of it on
##               this machine (imported_format, imported_mipmaps, imported_compressed: the desktop "s3tc_bptc"
##               variant here; a phone gets the "etc2_astc" one, made from the same settings); used_by, the game
##               files that name it (scripts, autoloads, scenes and the asset data files; not tests/ or tools/)
##   data_files  every assets/props/*_colliders.json: file, sha256, bytes, used_by

const TEXTURES := "res://assets/textures/"
const PROPS := "res://assets/props/"
## The game's own files that may name a texture or a data file (not tests/, tools/ or the Unity folder).
const SCAN_ROOTS := ["res://scripts", "res://autoload", "res://scenes", "res://assets"]
const SCAN_FILES := ["res://project.godot"]
const SCAN_EXT := ["gd", "tscn", "tres", "gdshader", "json", "cfg"]
## A texture's .import [params] that the Unity import follows, and their names in the golden.
const PARAMS := {
	"compress/mode": "compress_mode",                 # 0 lossless, 1 lossy, 2 VRAM compressed, 3 VRAM uncompressed, 4 Basis
	"compress/high_quality": "high_quality",
	"compress/normal_map": "normal_map",              # 0 detect, 1 enable, 2 disable
	"compress/channel_pack": "channel_pack",
	"mipmaps/generate": "mipmaps",
	"mipmaps/limit": "mipmaps_limit",
	"roughness/mode": "roughness_mode",
	"process/fix_alpha_border": "fix_alpha_border",
	"process/premult_alpha": "premult_alpha",
	"process/normal_map_invert_y": "normal_map_invert_y",
	"process/hdr_as_srgb": "hdr_as_srgb",
	"process/size_limit": "size_limit",
	"detect_3d/compress_to": "detect_3d_compress_to"}
const ALPHA := ["none", "bit", "blend"]           # Image.AlphaMode

var fails := 0
var _formats := {}   # Image.Format value -> its name without FORMAT_ ("DXT1", "RGBA8", ...)
var _texts := {}     # res:// path -> the text of a scanned game file


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: godot --headless --path <game> -s make_shared_art.gd -- <absolute output folder> <pin>")
		quit(2)
		return
	var out: String = args[0]
	var pin: String = args[1].strip_edges()
	for n: String in ClassDB.class_get_enum_constants("Image", "Format"):
		_formats[ClassDB.class_get_integer_constant("Image", n)] = n.trim_prefix("FORMAT_")
	for root_dir: String in SCAN_ROOTS:
		_scan(root_dir)
	for f: String in SCAN_FILES:
		_texts[f] = FileAccess.get_file_as_string(f)
	for known: String in ["res://scripts/map_kit.gd", "res://scripts/map_builder.gd", "res://scripts/effects.gd"]:
		_check(_texts.has(known) and not String(_texts[known]).is_empty(), "the game's files were read (%s)" % known)

	var textures: Array = []
	for f: String in _files(TEXTURES, "png"):
		textures.append(_texture(f))
	var data_files: Array = []
	for f: String in _files(PROPS, "json"):
		if f.ends_with("_colliders.json"):
			data_files.append(_data_file(PROPS + f))
	_check(not textures.is_empty(), "assets/textures has textures")
	_check(not data_files.is_empty(), "assets/props has a *_colliders.json")

	var data := {"meta": {"about": "Golden of the shared art the Unity port's world lane copies from the Godot game "
		+ "(assets/textures, assets/props/*_colliders.json), made by Goldens/World/make_shared_art.gd (its header says "
		+ "how to run it and what each field is). Regenerate when the pin moves (PLAN 0.1).",
		"pin": pin, "godot": String(Engine.get_version_info().string)},
		"textures": textures, "data_files": data_files}
	var text := _json_text(data)
	for leak: String in ["<Object#", "<null>", "<EncodedObjectAsID", "<Freed Object>"]:
		_check(not text.contains(leak), "no Godot object text (%s) in shared_art.json" % leak)
	var back: Variant = JSON.parse_string(text)
	_check(back is Dictionary and JSON.stringify(back, "", true) == JSON.stringify(JSON.parse_string(JSON.stringify(data)), "", true),
		"shared_art.json parses back to the same data")
	DirAccess.make_dir_recursive_absolute(out)
	var fa := FileAccess.open(out.path_join("shared_art.json"), FileAccess.WRITE)
	_check(fa != null, "shared_art.json can be written to the output folder")
	if fa != null:
		fa.store_string(text)
		fa.close()
	print("[golden] shared_art.json: %d textures, %d data files" % [textures.size(), data_files.size()])
	if fails > 0:
		printerr("[golden] %d self-check(s) FAILED" % fails)
	quit(1 if fails > 0 else 0)


func _check(cond: bool, what: String) -> void:
	if not cond:
		fails += 1
		printerr("[golden] FAIL " + what)


## The files of a folder with the extension, sorted (the .import files beside them are Godot's, not the game's).
func _files(dir: String, ext: String) -> Array[String]:
	var out: Array[String] = []
	for f: String in DirAccess.get_files_at(dir):
		if f.get_extension() == ext:
			out.append(f)
	out.sort()
	return out


func _scan(dir: String) -> void:
	for f: String in DirAccess.get_files_at(dir):
		if f.get_extension() in SCAN_EXT:
			_texts[dir.path_join(f)] = FileAccess.get_file_as_string(dir.path_join(f))
	for d: String in DirAccess.get_directories_at(dir):
		if not d.begins_with("."):
			_scan(dir.path_join(d))


## The game files that name the file: by its path or name, or (a texture) by its bare name in quotes in a file
## that builds paths in assets/textures (map_kit.gd: TEX + file + ".png").
func _used_by(file: String, folder: String) -> Array:
	var stem := file.get_basename()
	var out: Array = []
	for p: String in _texts:
		var t: String = _texts[p]
		if t.contains(file) or (folder != "" and t.contains(folder) and t.contains("\"%s\"" % stem)):
			out.append(p.trim_prefix("res://"))
	out.sort()
	return out


func _texture(file: String) -> Dictionary:
	var path := TEXTURES + file
	var bytes := FileAccess.get_file_as_bytes(path)
	var rec := {"file": file, "sha256": FileAccess.get_sha256(path), "bytes": bytes.size()}
	var img := Image.new()
	_check(img.load_png_from_buffer(bytes) == OK, "%s decodes as a PNG" % file)
	rec["width"] = img.get_width()
	rec["height"] = img.get_height()
	rec["source_format"] = _formats.get(img.get_format(), str(img.get_format()))
	rec["alpha"] = ALPHA[img.detect_alpha()]
	var cf := ConfigFile.new()
	_check(cf.load(path + ".import") == OK, "%s has its .import" % file)
	_check(cf.get_value("remap", "importer", "") == "texture", "%s is imported as a texture" % file)
	for key: String in PARAMS:
		_check(cf.has_section_key("params", key), "%s.import has %s" % [file, key])
		rec[PARAMS[key]] = cf.get_value("params", key, null)
	var remap := []
	for c: String in ["red", "green", "blue", "alpha"]:
		remap.append(cf.get_value("params", "process/channel_remap/" + c, -1))
	rec["channels_identity"] = remap == [0, 1, 2, 3]
	var tex := load(path) as Texture2D
	_check(tex != null, "%s loads (Godot's importer made it)" % file)
	if tex != null:
		_check(tex.get_width() == img.get_width() and tex.get_height() == img.get_height(),
			"%s: the imported texture has the PNG's size" % file)
		var im := tex.get_image()
		_check(im != null and not im.is_empty(), "%s: the imported image can be read" % file)
		if im != null and not im.is_empty():
			rec["imported_format"] = _formats.get(im.get_format(), str(im.get_format()))
			rec["imported_mipmaps"] = im.has_mipmaps()
			rec["imported_compressed"] = im.is_compressed()
			_check(im.has_mipmaps() == bool(rec["mipmaps"]), "%s: mipmaps as its .import says" % file)
			_check(im.is_compressed() == (int(rec["compress_mode"]) == 2), "%s: VRAM-compressed as its .import says" % file)
	rec["used_by"] = _used_by(file, "assets/textures/")
	return rec


func _data_file(path: String) -> Dictionary:
	var file := path.get_file()
	_check(JSON.parse_string(FileAccess.get_file_as_string(path)) is Dictionary, "%s is a JSON object" % file)
	return {"file": file, "sha256": FileAccess.get_sha256(path), "bytes": FileAccess.get_file_as_bytes(path).size(),
		"used_by": _used_by(file, "")}


# ---------------------------------------------------------------- the JSON text

## One top-level key per line; a list of records gets one record per line (keys sorted).
func _json_text(data: Dictionary) -> String:
	var lines := PackedStringArray(["{"])
	var keys := data.keys()
	for ki in keys.size():
		var k: String = keys[ki]
		var v: Variant = data[k]
		var block := JSON.stringify(v, "", true)
		if v is Array:
			var parts := PackedStringArray()
			for e: Variant in v:
				parts.append(JSON.stringify(e, "", true))
			block = "[\n" + ",\n".join(parts) + "\n]"
		lines.append(JSON.stringify(k) + ": " + block + ("," if ki < keys.size() - 1 else ""))
	lines.append("}")
	return "\n".join(lines) + "\n"
