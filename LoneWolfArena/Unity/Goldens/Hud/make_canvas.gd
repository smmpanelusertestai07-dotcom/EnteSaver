extends SceneTree
## The canvas goldens for the Unity port (hud lane): what Godot 4.7.2's own canvas makes of the CanvasItem
## draw calls the HUD uses, for the tests of the geometry layer (Assets/WolfArena/Scripts/UI/Canvas).
## The pixels come from a drawn frame, so run it with a real renderer (the game's own gl_compatibility, on
## Mesa's software OpenGL under a virtual X server), with the lane's own user folder (the game's autoloads
## read and write their files there, so it refuses to start without XDG_DATA_HOME: _not_own_user_folder):
##   XDG_DATA_HOME=<scratch>/hud/xdg xvfb-run -a -s "-screen 0 1280x720x24" godot --rendering-driver opengl3 \
##       --resolution 1280x720 --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Hud/make_canvas.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Hud <pin>
## (the output folder and the pin are arguments, so no machine path is ever written into a golden; check
## it first with --check-only: a script that does not compile makes Godot run the game.)
## It exits 1 and writes nothing when a check fails (a headless run fails: its frame has no pixels).
## Writes into the output folder:
##   canvas_bounds.json   cases of draw calls (Godot's parameter names; a texture as {"texture": its name},
##                        TEXTURES) and the box of everything Godot's canvas made of each case
##                        (RenderingServer.debug_canvas_item_get_rect: every vertex, antialiasing feathers
##                        included; under a transform, the box of the transformed box of each call),
##                        [x, y, w, h]; triangulations: polygons and the triangles Godot cuts them into
##                        (Geometry2D.triangulate_polygon, which canvas_item_add_polygon uses)
##   canvas_pixels.json   white shapes drawn on black (antialiased lines of several widths, thin ones too, at
##                        sub-pixel offsets, their ends and end corners, discs, a ring, small antialiased
##                        rects, polylines that turn straight back; a hard line and disc for contrast) and the
##                        red value (0..255) of pixels across their edges: [px, py, value], the pixel's centre
##                        at (px + 0.5, py + 0.5)
## Godot sources: the engine (servers/rendering/renderer_canvas_cull.cpp, scene/main/canvas_item.cpp):
## regenerate when the Godot version changes.

var out_dir := ""
var pin := ""
var checks := 0
var failures := PackedStringArray()
var files := {}
var textures := {}                  # TEXTURES, made in _initialize
## The textures the cases draw, by name: name -> its size (white pixels).
const TEXTURES := {"white_4x2": Vector2i(4, 2)}
## Polygons for triangulations: a near-flat first corner (Godot skips ears flatter than CMP_EPSILON), a concave
## one, points in a row, a step of a millionth.
const POLYGONS := [
	[Vector2(0, 0), Vector2(5e-7, -10), Vector2(10, 0), Vector2(0, 10)],
	[Vector2(0, 0), Vector2(100, 0), Vector2(50, 40), Vector2(100, 80), Vector2(0, 80)],
	[Vector2(0, 0), Vector2(50, 0), Vector2(100, 0), Vector2(100, 50), Vector2(0, 50)],
	[Vector2(0, 0), Vector2(10, 0), Vector2(10, 0.000001), Vector2(0, 10)],
	[Vector2(0, 0), Vector2(10, 0), Vector2(10, 10), Vector2(10, 10.000005), Vector2(0, 10)],
]


## Draws its calls on its own canvas item (so Godot's canvas measures them alone).
class Case extends Node2D:
	var calls: Array = []
	var textures := {}

	func _draw() -> void:
		for d: Dictionary in calls:
			match String(d.op):
				"draw_texture_rect":
					draw_texture_rect(textures[d.texture.texture], d.rect, d.tile, d.modulate, d.transpose)
				"draw_texture_rect_region":
					draw_texture_rect_region(textures[d.texture.texture], d.rect, d.src_rect, d.modulate, d.transpose, d.clip_uv)
				"draw_rect":
					draw_rect(d.rect, d.color, d.filled, d.width, d.antialiased)
				"draw_circle":
					draw_circle(d.position, d.radius, d.color, d.filled, d.width, d.antialiased)
				"draw_arc":
					draw_arc(d.center, d.radius, d.start_angle, d.end_angle, d.point_count, d.color, d.width, d.antialiased)
				"draw_line":
					draw_line(d.from, d.to, d.color, d.width, d.antialiased)
				"draw_polyline":
					draw_polyline(d.points, d.color, d.width, d.antialiased)
				"draw_multiline":
					draw_multiline(d.points, d.color, d.width, d.antialiased)
				"draw_colored_polygon":
					draw_colored_polygon(d.points, d.color, d.uvs, d.texture)
				"draw_polygon":
					draw_polygon(d.points, d.colors, d.uvs, d.texture)
				"draw_set_transform":
					draw_set_transform(d.position, d.rotation, d.scale)
				"draw_set_transform_matrix":
					draw_set_transform_matrix(d.xform)


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so
		# nothing of the game reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_canvas: %s; run it with XDG_DATA_HOME=<scratch>/hud/xdg (the game's autoloads use that folder)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not DirAccess.dir_exists_absolute(args[0]) or args[1].length() < 7:
		printerr("make_canvas: usage: xvfb-run ... godot --rendering-driver opengl3 --resolution 1280x720 --path <worktree>/LoneWolfArena -s <this file> -- <output folder> <pin>")
		quit(2)
		return
	out_dir = args[0].trim_suffix("/")
	pin = args[1]
	_check(RenderingServer.get_current_rendering_method() == "gl_compatibility" and DisplayServer.get_name() != "headless",
		"a real gl_compatibility frame (got %s on %s)" % [RenderingServer.get_current_rendering_method(), DisplayServer.get_name()])
	RenderingServer.set_default_clear_color(Color.BLACK)
	for t: String in TEXTURES:
		var img := Image.create_empty(TEXTURES[t].x, TEXTURES[t].y, false, Image.FORMAT_RGBA8)
		img.fill(Color.WHITE)
		textures[t] = ImageTexture.create_from_image(img)
	# first the boxes (every case on its own canvas item), then, with those gone, the frame of the pixels
	var bounds := _bounds_cases()
	var nodes := {}
	for k: String in bounds:
		nodes[k] = _node(bounds[k])
	for i in 2:
		await process_frame
	var out := []
	for k: String in bounds:
		var r := RenderingServer.debug_canvas_item_get_rect((nodes[k] as Node2D).get_canvas_item())
		out.append({"name": k, "calls": bounds[k], "godot_bounds": r})
		(nodes[k] as Node).free()
	_check(_find(out, "line_w10").godot_bounds == Rect2(0, -5, 100, 10), "a 10 px line is 10 px wide")
	_check(_find(out, "poly_bad").godot_bounds.size == Vector2.ZERO, "Godot refuses a self-crossing polygon")
	_check(_find(out, "texture_rect_negative_w").godot_bounds == Rect2(100, 20, 50, 30),
		"a texture rect of negative width keeps its position (got %s)" % _find(out, "texture_rect_negative_w").godot_bounds)
	var triangulations := []
	for poly: Array in POLYGONS:
		triangulations.append({"points": PackedVector2Array(poly), "indices": Geometry2D.triangulate_polygon(PackedVector2Array(poly))})
	_check(triangulations[0].indices == PackedInt32Array([0, 1, 2, 2, 3, 0]), "Godot skips the near-flat ear (got %s)" % triangulations[0].indices)
	var pixels := _pixel_cases()
	var pix_node := _node([])
	for p: Dictionary in pixels:
		pix_node.calls.append_array(p.calls)
	for i in 4:
		await process_frame
	_check(root.get_visible_rect().size == Vector2(1280, 720) and Vector2i(root.get_viewport().get_texture().get_size()) == Vector2i(1280, 720),
		"the canvas is 1280 x 720 at scale 1 (got %s, frame %s)" % [root.get_visible_rect().size, root.get_viewport().get_texture().get_size()])
	var img := root.get_viewport().get_texture().get_image()
	var pout := []
	for p: Dictionary in pixels:
		var samples := []
		for s: Vector2i in p.at:
			samples.append([s.x, s.y, int(round(img.get_pixel(s.x, s.y).r * 255.0))])
		pout.append({"name": p.name, "calls": p.calls, "samples": samples})
	var w10 := _find(pout, "line_aa_w10")
	_check(w10.samples[9][2] == 255 and w10.samples[0][2] == 0, "the frame has pixels (a 10 px white line on black)")
	if not failures.is_empty():
		for f in failures:
			printerr("make_canvas: CHECK FAILED: ", f)
		printerr("make_canvas: %d of %d checks failed, nothing written" % [failures.size(), checks])
		quit(1)
		return
	_put("canvas_bounds.json", "Cases of CanvasItem draw calls (Godot's parameter names; Transform2D as [x.x, x.y, y.x, y.y, origin.x, origin.y]; a texture as {\"texture\": its name}, a white picture of textures[name] = [w, h] pixels) and godot_bounds, the box [x, y, w, h] of every vertex Godot's canvas made of them, antialiasing feathers included (RenderingServer.debug_canvas_item_get_rect; under a transform, the box of each call's transformed box); triangulations: polygons and Geometry2D.triangulate_polygon of each (canvas_item_add_polygon's triangles)", {
		"textures": TEXTURES, "cases": out, "triangulations": triangulations})
	_put("canvas_pixels.json", "White shapes drawn on black in one frame of the game's gl_compatibility renderer (canvas scale 1) and samples [px, py, value]: the red value 0..255 of pixel (px, py), whose centre is (px + 0.5, py + 0.5)", {
		"cases": pout})
	for name: String in files:
		var f := FileAccess.open(out_dir + "/" + name, FileAccess.WRITE)
		f.store_string(files[name])
		f.close()
	print("make_canvas: %d checks passed; wrote %s (pin %s)" % [checks, ", ".join(files.keys()), pin])
	quit(0)


func _node(calls: Array) -> Case:
	var n := Case.new()
	n.calls = calls
	n.textures = textures
	root.add_child(n)
	return n


func _find(cases: Array, name: String) -> Dictionary:
	for c: Dictionary in cases:
		if c.name == name:
			return c
	return {}


## Why this run's user folder is not one of its own ("" when it is). The game's autoloads read and
## write their files in user://, so the run never uses the machine's shared default folder
## (~/.local/share/godot/app_userdata/Wolf Arena), whose saves belong to every Godot run on the
## machine (Tools/AGENTS.txt, THE MACHINE).
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set, or not an absolute path (Godot would then use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _check(ok: bool, what: String) -> void:
	checks += 1
	if not ok:
		failures.append(what)


# ---------------------------------------------------------------------------------------- the calls

const W := Color(1, 1, 1, 1)

static func rect(r: Rect2, filled := true, width := -1.0, aa := false) -> Dictionary:
	return {"op": "draw_rect", "rect": r, "color": W, "filled": filled, "width": width, "antialiased": aa}

static func circle(p: Vector2, r: float, filled := true, width := -1.0, aa := false) -> Dictionary:
	return {"op": "draw_circle", "position": p, "radius": r, "color": W, "filled": filled, "width": width, "antialiased": aa}

static func arc(c: Vector2, r: float, a0: float, a1: float, n: int, width := -1.0, aa := false) -> Dictionary:
	return {"op": "draw_arc", "center": c, "radius": r, "start_angle": a0, "end_angle": a1, "point_count": n, "color": W,
		"width": width, "antialiased": aa}

static func line(a: Vector2, b: Vector2, width := -1.0, aa := false) -> Dictionary:
	return {"op": "draw_line", "from": a, "to": b, "color": W, "width": width, "antialiased": aa}

static func polyline(pts: Array, width := -1.0, aa := false) -> Dictionary:
	return {"op": "draw_polyline", "points": PackedVector2Array(pts), "color": W, "width": width, "antialiased": aa}

static func multiline(pts: Array, width := -1.0, aa := false) -> Dictionary:
	return {"op": "draw_multiline", "points": PackedVector2Array(pts), "color": W, "width": width, "antialiased": aa}

static func colored_polygon(pts: Array) -> Dictionary:
	return {"op": "draw_colored_polygon", "points": PackedVector2Array(pts), "color": W, "uvs": PackedVector2Array(), "texture": null}

static func polygon(pts: Array, cols: Array) -> Dictionary:
	return {"op": "draw_polygon", "points": PackedVector2Array(pts), "colors": PackedColorArray(cols), "uvs": PackedVector2Array(),
		"texture": null}

static func texture_rect(r: Rect2) -> Dictionary:
	return {"op": "draw_texture_rect", "texture": {"texture": "white_4x2"}, "rect": r, "tile": false, "modulate": W, "transpose": false}

static func texture_region(r: Rect2, src: Rect2) -> Dictionary:
	return {"op": "draw_texture_rect_region", "texture": {"texture": "white_4x2"}, "rect": r, "src_rect": src, "modulate": W,
		"transpose": false, "clip_uv": true}

static func set_transform(p: Vector2, rot := 0.0, sc := Vector2.ONE) -> Dictionary:
	return {"op": "draw_set_transform", "position": p, "rotation": rot, "scale": sc}

static func set_matrix(t: Transform2D) -> Dictionary:
	return {"op": "draw_set_transform_matrix", "xform": t}


## The point at `deg` degrees from (100, 0) back towards the start: a polyline (0, 0) - (100, 0) - it
## turns by 180 - deg degrees (deg is the angle between its two segments).
static func bend(deg: float) -> Vector2:
	var a := deg_to_rad(180.0 - deg)
	return Vector2(100, 0) + Vector2(cos(a), sin(a)) * 100.0


func _bounds_cases() -> Dictionary:
	var o := Vector2.ZERO
	var sq := [Vector2(0, 0), Vector2(100, 0), Vector2(100, 100), Vector2(0, 100), Vector2(0, 0)]
	var c := {
		"rect_fill": [rect(Rect2(10.5, 20.25, 100, 50))],
		"rect_negative_size": [rect(Rect2(110, 70, -100, -50))],
		"rect_fill_aa": [rect(Rect2(10, 20, 100, 50), true, -1.0, true)],
		"rect_outline_w8": [rect(Rect2(10, 20, 100, 50), false, 8.0)],
		"rect_outline_w8_aa": [rect(Rect2(10, 20, 100, 50), false, 8.0, true)],
		"rect_outline_thin": [rect(Rect2(10, 20, 100, 50), false)],
		"rect_outline_thin_aa": [rect(Rect2(10, 20, 100, 50), false, -1.0, true)],
		"rect_outline_w0": [rect(Rect2(10, 20, 100, 50), false, 0.0)],
		"rect_outline_wider_than_high": [rect(Rect2(10, 20, 100, 6), false, 8.0)],
		"line_w10": [line(o, Vector2(100, 0), 10.0)],
		"line_thin": [line(o, Vector2(100, 0))],
		"line_thin_aa": [line(o, Vector2(100, 0), -1.0, true)],
		"line_w0_aa": [line(o, Vector2(100, 0), 0.0, true)],
		"line_diagonal_w3_aa": [line(Vector2(10, 10), Vector2(60, 40), 3.0, true)],
		"line_backwards_w4_aa": [line(Vector2(100, 0), o, 4.0, true)],
		"polyline_open_w10_aa": [polyline([o, Vector2(100, 0)], 10.0, true)],
		"polyline_right_angle": [polyline([o, Vector2(100, 0), Vector2(100, 100)], 10.0)],
		"polyline_60": [polyline([o, Vector2(100, 0), bend(60.0)], 10.0)],
		"polyline_45": [polyline([o, Vector2(100, 0), bend(45.0)], 10.0)],
		"polyline_39": [polyline([o, Vector2(100, 0), bend(39.0)], 10.0)],
		"polyline_38_9": [polyline([o, Vector2(100, 0), bend(38.9)], 10.0)],
		"polyline_sharp": [polyline([o, Vector2(100, 0), Vector2(0, 20)], 10.0)],
		"polyline_sharp_aa": [polyline([o, Vector2(100, 0), Vector2(0, 20)], 10.0, true)],
		"polyline_reverses": [polyline([o, Vector2(100, 0), Vector2(50, 0)], 10.0)],
		"polyline_loop": [polyline(sq, 10.0)],
		"polyline_loop_aa": [polyline(sq, 10.0, true)],
		"polyline_repeated_points": [polyline([o, o, Vector2(100, 0), Vector2(100, 0)], 10.0)],
		"polyline_repeated_start": [polyline([o, o, Vector2(100, 0), Vector2(100, 50)], 10.0)],
		"polyline_thin": [polyline([o, Vector2(100, 0), Vector2(0, 20)])],
		"polyline_thin_aa": [polyline([o, Vector2(100, 0), Vector2(0, 20)], -1.0, true)],
		"circle": [circle(o, 100.0)],
		"circle_aa": [circle(o, 100.0, true, -1.0, true)],
		"circle_outline_w40": [circle(o, 100.0, false, 40.0)],
		"circle_outline_w40_aa": [circle(o, 100.0, false, 40.0, true)],
		"circle_outline_wider_than_round": [circle(o, 10.0, false, 30.0)],
		"circle_outline_thin": [circle(o, 100.0, false)],
		"arc_ring_w10": [arc(o, 100.0, 0.0, TAU, 72, 10.0)],
		"arc_ring_w10_aa": [arc(o, 100.0, 0.0, TAU, 72, 10.0, true)],
		"arc_quarter_w10": [arc(o, 100.0, 0.0, PI * 0.5, 10, 10.0)],
		"arc_quarter_w10_aa": [arc(o, 100.0, 0.0, PI * 0.5, 10, 10.0, true)],
		"arc_thin_aa": [arc(o, 100.0, 0.0, PI * 0.5, 10, -1.0, true)],
		"arc_hud_ring": [arc(Vector2(640.5, 360.25), 49.5, -PI * 0.5, -PI * 0.5 + TAU, 72, 1.2, true)],
		"arc_hud_item": [arc(Vector2(640.5, 360.25), 36.5, deg_to_rad(96.0), deg_to_rad(318.0), 40, 2.09, true)],
		"multiline_w10": [multiline([o, Vector2(100, 0), Vector2(0, 50), Vector2(0, 150)], 10.0)],
		"multiline_w10_aa": [multiline([o, Vector2(100, 0), Vector2(0, 50), Vector2(0, 150)], 10.0, true)],
		"multiline_thin": [multiline([o, Vector2(100, 0), Vector2(0, 50), Vector2(0, 150)])],
		"transform_rotate_scale": [set_transform(Vector2(5, 7), PI / 4, Vector2(2, 0.5)), rect(Rect2(0, 0, 100, 10))],
		"transform_scale_after_rotation": [set_transform(Vector2(100, 50), PI / 2, Vector2(0.5, 1)), rect(Rect2(0, 0, 100, 10))],
		"transform_skew_matrix": [set_matrix(Transform2D(0.0, Vector2.ONE, -0.22, Vector2(50, 60))), rect(Rect2(0, 0, 100, 10))],
		"transform_then_reset": [set_transform(Vector2(500, 0)), rect(Rect2(0, 0, 10, 10)), set_transform(Vector2.ZERO),
			rect(Rect2(0, 0, 10, 10))],
		"polygon_concave": [colored_polygon([o, Vector2(100, 0), Vector2(50, 40), Vector2(100, 80), Vector2(0, 80)])],
		"poly_bad": [colored_polygon([o, Vector2(100, 100), Vector2(100, 0), Vector2(0, 100)])],
		"polygon_colors": [polygon([o, Vector2(100, 0), Vector2(100, 50), Vector2(0, 50)],
			[Color(1, 0, 0), Color(0, 1, 0), Color(0, 0, 1), Color(1, 1, 1, 0.5)])],
		"polyline_repeated_start_aa": [polyline([o, o, Vector2(100, 0), Vector2(100, 50)], 10.0, true)],
		"polyline_reverses_aa": [polyline([o, Vector2(100, 0), Vector2(50, 0)], 10.0, true)],
		"texture_rect": [texture_rect(Rect2(100, 20, 50, 30))],
		"texture_rect_negative_w": [texture_rect(Rect2(100, 20, -50, 30))],
		"texture_rect_negative_h": [texture_rect(Rect2(100, 20, 50, -30))],
		"texture_rect_negative_both": [texture_rect(Rect2(100, 20, -50, -30))],
		"texture_region": [texture_region(Rect2(100, 20, 50, 30), Rect2(1, 0, 2, 1))],
		"texture_region_negative_rect": [texture_region(Rect2(100, 20, -50, -30), Rect2(1, 0, 2, 1))],
		"texture_region_negative_src": [texture_region(Rect2(100, 20, 50, 30), Rect2(1, 0, -2, -1))],
	}
	# under 1.625 px the shrunk rect is under 1 px (its feather narrows), under 0.625 px its size is negative
	for w in [0.5, 1.0, 1.25, 1.625, 2.0]:
		c["rect_fill_aa_w%s" % str(w).replace(".", "_")] = [rect(Rect2(10, 20, w, 20), true, -1.0, true)]
	c["rect_fill_aa_1x0_75"] = [rect(Rect2(10, 20, 1.0, 0.75), true, -1.0, true)]
	for w in [0.1, 0.5, 1.0, 1.5, 2.0, 2.25, 2.5, 2.75, 3.0, 3.5, 4.0, 4.5, 5.0, 6.0, 10.0, 20.0]:
		c["line_w%s_aa" % str(w).replace(".", "_")] = [line(o, Vector2(100, 0), w, true)]
	# the feather narrows when the opaque disc (the radius less FEATHER_INSET) is under 1 px across: r < 0.8125
	for r in [0.25, 0.5, 0.75, 0.8, 0.8125, 0.85, 0.95, 1.0, 3.0]:
		c["circle_r%s_aa" % str(r).replace(".", "_")] = [circle(o, r, true, -1.0, true)]
	c["circle_outline_r2_w2_aa"] = [circle(o, 2.0, false, 2.0, true)]
	return c


## Shapes for the pixels: each with the pixels to read across its edges.
func _pixel_cases() -> Array:
	var out := []
	var y0 := 20
	for w in [0.5, 1.0, 1.5, 2.0, 3.0, 4.0, 10.0]:
		# eight lines, the n-th 1/8 px lower than the one before; the column across each, and the
		# row through the first one's start (its antialiased end)
		var calls := []
		var at: Array[Vector2i] = []
		for s in 8:
			var x := 40 + s * 30
			var y := y0 + 0.5 + s / 8.0
			calls.append(line(Vector2(x, y), Vector2(x + 20, y), w, true))
			for dy in range(-9, 10):
				at.append(Vector2i(x + 10, y0 + dy))
		for dx in range(-4, 5):
			at.append(Vector2i(40 + dx, y0))
		out.append({"name": "line_aa_w%s" % str(w).replace(".0", ""), "calls": calls, "at": at})
		y0 += 40
	# thin (width -1) antialiased lines: Godot's one-pixel line inside the feather; not 1/2 px lower, where the
	# line runs between two pixel rows and the GPU's line rule picks one; the rows through both ends
	var thin := {"name": "line_aa_thin", "calls": [], "at": [] as Array[Vector2i]}
	for s: int in [0, 1, 2, 3, 5, 6, 7]:
		var x := 40 + s * 30
		var y := y0 + 0.5 + s / 8.0
		thin.calls.append(line(Vector2(x, y), Vector2(x + 20, y), -1.0, true))
		for dy in range(-9, 10):
			thin.at.append(Vector2i(x + 10, y0 + dy))
	for dx in range(-4, 5):
		thin.at.append(Vector2i(40 + dx, y0))
	for dx in range(-4, 5):
		thin.at.append(Vector2i(60 + dx, y0))
	out.append(thin)
	var hard := {"name": "line_w3", "calls": [line(Vector2(340, 20.5), Vector2(360, 20.5), 3.0)], "at": [] as Array[Vector2i]}
	for dy in range(-4, 5):
		hard.at.append(Vector2i(350, 20 + dy))
	for dx in range(-4, 5):
		hard.at.append(Vector2i(340 + dx, 20))
	out.append(hard)
	var cx := 420
	for r in [0.75, 1.5, 3.0, 10.0]:
		var d := {"name": "disc_aa_r%s" % str(r).replace(".", "_"), "calls": [circle(Vector2(cx + 0.5, 300.5), r, true, -1.0, true)],
			"at": [] as Array[Vector2i]}
		for dx in range(-14, 15):
			d.at.append(Vector2i(cx + dx, 300))
		out.append(d)
		cx += 40
	# (a quarter pixel off the pixel centres: no rim point on one, where the GPU's fill rule would decide)
	var disc := {"name": "disc_r10", "calls": [circle(Vector2(600.75, 300.25), 10.0)], "at": [] as Array[Vector2i]}
	for dx in range(-14, 15):
		disc.at.append(Vector2i(600 + dx, 300))
	out.append(disc)
	var ring := {"name": "ring_aa_w3", "calls": [arc(Vector2(500.5, 500.5), 40.0, 0.0, TAU, 72, 3.0, true)],
		"at": [] as Array[Vector2i]}
	for dx in range(-48, -31):
		ring.at.append(Vector2i(500 + dx, 500))
	for dx in range(32, 49):
		ring.at.append(Vector2i(500 + dx, 500))
	out.append(ring)
	# the end corners of a wide antialiased line and polyline, where the seam of each corner quad decides
	for k in 2:
		var x := 700.25 + k * 60
		var a := Vector2(x, 40.5)
		var b := Vector2(x + 20, 40.5)
		var corners := {"name": ["line_aa_w10_corners", "polyline_aa_w10_corners"][k],
			"calls": [line(a, b, 10.0, true) if k == 0 else polyline([a, b], 10.0, true)], "at": [] as Array[Vector2i]}
		for py in range(33, 49):
			for px in range(int(x) - 4, int(x) + 3):
				corners.at.append(Vector2i(px, py))
			for px in range(int(x) + 18, int(x) + 25):
				corners.at.append(Vector2i(px, py))
		out.append(corners)
	# polylines that turn straight back at (880, y): Godot's offset there is the way back's normal (a quarter
	# pixel off the pixel centres: no hard edge through one, where the GPU's fill rule would decide)
	for k in 2:
		var y := 80.25 + k * 40
		var back := {"name": ["polyline_reverses", "polyline_reverses_aa"][k],
			"calls": [polyline([Vector2(820.25, y), Vector2(880.25, y), Vector2(850.25, y)], 10.0, k == 1)],
			"at": [] as Array[Vector2i]}
		for py in range(int(y) - 8, int(y) + 9):
			for px in range(816, 886, 2):
				back.at.append(Vector2i(px, py))
		out.append(back)
	# small antialiased rects: the row across each and the column through its top end
	var small := {"name": "rect_aa_small", "calls": [], "at": [] as Array[Vector2i]}
	var sx := 700
	for w in [0.5, 1.0, 1.25, 1.625, 2.0, 3.0]:
		small.calls.append(rect(Rect2(sx + 0.25, 200.5, w, 20), true, -1.0, true))
		for dx in range(-3, 7):
			small.at.append(Vector2i(sx + dx, 210))
		for dy in range(-4, 4):
			small.at.append(Vector2i(sx, 200 + dy))
		sx += 14
	out.append(small)
	return out


# ------------------------------------------------------------------------------------------ JSON

## A value as JSON data: Vector2 [x, y], Vector2i [x, y], Rect2 [x, y, w, h], Color [r, g, b, a],
## Transform2D [x.x, x.y, y.x, y.y, origin.x, origin.y], arrays and dictionaries of those.
func _j(v: Variant) -> Variant:
	match typeof(v):
		TYPE_VECTOR2, TYPE_VECTOR2I:
			return [v.x, v.y]
		TYPE_RECT2:
			return [v.position.x, v.position.y, v.size.x, v.size.y]
		TYPE_COLOR:
			return [v.r, v.g, v.b, v.a]
		TYPE_TRANSFORM2D:
			return [v.x.x, v.x.y, v.y.x, v.y.y, v.origin.x, v.origin.y]
		TYPE_PACKED_VECTOR2_ARRAY, TYPE_PACKED_COLOR_ARRAY, TYPE_PACKED_INT32_ARRAY, TYPE_ARRAY:
			var a := []
			for e in v:
				a.append(_j(e))
			return a
		TYPE_DICTIONARY:
			var d := {}
			for k in v:
				d[k] = _j(v[k])
			return d
	return v


## JSON text with every top-level key on its own line and the cases one per line; numbers with every
## digit (Godot's full precision: exact doubles).
func _put(name: String, about: String, body: Dictionary) -> void:
	var all := {"_about": about, "pin": pin, "godot": Engine.get_version_info().string}
	all.merge(body)
	var lines := PackedStringArray()
	var keys := all.keys()
	for i in keys.size():
		var v: Variant = _j(all[keys[i]])
		var head := JSON.stringify(String(keys[i])) + ": "
		var tail := "," if i < keys.size() - 1 else ""
		if v is Array:
			var rows := PackedStringArray()
			for e in v:
				rows.append("  " + JSON.stringify(e, "", true, true))
			lines.append(" " + head + "[\n" + ",\n".join(rows) + "\n ]" + tail)
		else:
			lines.append(" " + head + JSON.stringify(v, "", true, true) + tail)
	files[name] = "{\n" + "\n".join(lines) + "\n}\n"
