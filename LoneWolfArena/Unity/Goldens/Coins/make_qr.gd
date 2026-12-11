extends SceneTree
## The coins lane's golden of the order QR: Godot's own pictures of the SVGs in qr_cases.json, for
## QrSvg (Unity has no SVG: WolfArena.Server, Scripts/Server/Coins/QrSvg.cs) to be checked against, pixel by pixel.
## A case of mode "texture" goes through the game's own scripts/lobby_buy.gd qr_texture (its source, with QR_PX,
## cut from the game's file at run time: what the PAY page shows) with the SVG in base64; a case of mode "scale"
## through Image.load_svg_from_buffer at its scale. It writes qr.json into the folder given:
##   godot   the engine's version (ThorVG draws the SVGs)
##   cases   per case: name, ok (a picture was made), w, h and rgba (the picture's RGBA8 bytes, the top row first,
##           deflated by PackedByteArray.compress(COMPRESSION_DEFLATE) — a zlib stream — then base64)
## Run it with no game code at all (no autoload, nothing that talks to a server), from an empty folder that holds
## only a project.godot of one line (config_version=5), with a user folder of its own:
##   XDG_DATA_HOME=<scratch>/coins/xdg godot --headless --path <that folder> \
##     -s <worktree>/LoneWolfArena/Unity/Goldens/Coins/make_qr.gd -- <worktree>/LoneWolfArena <worktree>/LoneWolfArena/Unity/Goldens/Coins
## Exit code 0 = written.


func _init() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2:
		push_error("usage: godot --headless --path <empty project> -s make_qr.gd -- <game folder> <golden folder>")
		quit(2)
		return
	var game := String(args[0])
	var out := String(args[1])
	var buy := FileAccess.get_file_as_string(game.path_join("scripts/lobby_buy.gd"))
	var cases_text := FileAccess.get_file_as_string(out.path_join("qr_cases.json"))
	if buy == "" or cases_text == "":
		push_error("make_qr: cannot read scripts/lobby_buy.gd or qr_cases.json")
		quit(1)
		return
	var gd := GDScript.new()
	gd.source_code = "extends RefCounted\n\n" + _cut(buy, "const QR_PX ") + "\n\n" + _cut(buy, "static func qr_texture(")
	if gd.reload() != OK:
		push_error("make_qr: lobby_buy.gd's qr_texture did not compile on its own (update this script when it changes)")
		quit(1)
		return
	var buyer: RefCounted = gd.new()
	var parsed: Variant = JSON.parse_string(cases_text)
	if not parsed is Dictionary:
		push_error("make_qr: qr_cases.json is not JSON")
		quit(1)
		return
	var cases := []
	for c: Dictionary in (parsed as Dictionary).cases:
		var img: Image = null
		var svg := String(c.svg)
		if String(c.mode) == "texture":
			var tex: Texture2D = buyer.call("qr_texture", Marshalls.utf8_to_base64(svg))
			img = tex.get_image() if tex != null else null
		else:
			var probe := Image.new()
			if probe.load_svg_from_buffer(svg.to_utf8_buffer(), float(c.scale)) == OK:
				img = probe
		var row := {"name": c.name, "ok": img != null, "w": 0, "h": 0, "rgba": ""}
		if img != null:
			if img.get_format() != Image.FORMAT_RGBA8:
				img.convert(Image.FORMAT_RGBA8)
			row.w = img.get_width()
			row.h = img.get_height()
			row.rgba = Marshalls.raw_to_base64(img.get_data().compress(FileAccess.COMPRESSION_DEFLATE))
		cases.append(row)
	var f := FileAccess.open(out.path_join("qr.json"), FileAccess.WRITE)
	if f == null:
		push_error("make_qr: cannot write qr.json")
		quit(1)
		return
	f.store_string(JSON.stringify({"godot": Engine.get_version_info().string, "cases": cases}, " ", false) + "\n")
	f.close()
	print("make_qr: %d cases" % cases.size())
	quit(0)


## A top-level declaration of the game's file: its first line that starts with `head`, and the indented lines
## after it (a function's body).
func _cut(src: String, head: String) -> String:
	var lines := src.split("\n")
	for i in lines.size():
		if lines[i].begins_with(head):
			var got := [lines[i]]
			var j := i + 1
			while j < lines.size() and (lines[j].begins_with("\t") or lines[j].strip_edges() == ""):
				got.append(lines[j])
				j += 1
			return "\n".join(got).strip_edges(false, true)
	push_error("make_qr: no %s in lobby_buy.gd" % head)
	return ""
