extends "../UI/make_smallui.gd"
## PAID CUSTOM's drawings for the Unity port: Godot 4.7.2 headless runs the game's own source of them, drawn
## into make_smallui.gd's recorder (what that is and how a drawing function is cut from its file: see there),
## and writes paid_rooms.json into the folder given after "--":
##   fit_words     scripts/room_list.gd fit_words() on given texts and widths
##   card_draw     scripts/room_list.gd draw_paid_row (with fit, fit_words, rules_line, draw_lock, lobby_coins.gd's
##                 draw_coin and draw_gem) of rooms open, full, pressed, with a password, long texts, the create
##                 page's rules and typed ones, without a time or a host's name, of each team size, at given sizes
##   tab_draw      kind_tab's draw lambda: CUSTOM ROOM and PAID CUSTOM, each with its list shown and not
##   chip_draw     scripts/room_page.gd _paid_parts' draw lambda: the ENTRY chip, paid and not
##   icon_draw     scripts/prize_banner.gd draw_paid_icon (with draw_trophy) at times of its glint
##   text_metrics  as smallui_help.json's
## The mark on a card, a tab and the chip is one call here, "paid_icon" (where, how high, its glint's time):
## the port draws it as an element of its own (Scripts/UI/Screens/Rooms/PaidMark.cs); icon_draw is what it draws.
## The time and the server's clock are this script's (TICKS, UNIX_MS), so two runs write the same.
## Run it as make_smallui.gd (an own XDG_DATA_HOME, a project imported once):
##   XDG_DATA_HOME=<own folder> godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Money/make_paid_rooms.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Money <pin>
## Godot sources (regenerate when the pin moves past a change to any of them): scripts/room_list.gd,
## scripts/room_page.gd, scripts/prize_banner.gd, scripts/lobby_coins.gd, scripts/hud_draw.gd, scripts/ui.gd,
## scripts/server_api.gd (pool, time_left, left_text, card_rules), scripts/room_rules.gd, assets/fonts/.

const SRC_PB := "res://scripts/prize_banner.gd"
const SRC_RP := "res://scripts/room_page.gd"
const TICKS := 12_345                         # (ms; the glint's times in "paid_icon" come from it)
const UNIX_MS := 1_800_000_000_000            # (the server's clock)
const CARD := {"tid": "t1", "code": "483920", "host": "h7", "host_name": "NEO WOLF 7", "name": "gold den", "fee": 20, "size": 2,
	"paid": 3, "total": 4, "pw": false, "rules": "", "created": UNIX_MS - 442_000}
## draw_paid_row's rooms: each case's changes to CARD ("" removes a key), the card's size, whether a finger holds it, its place in the list
const CARD_CASES := [
	{"case": "open", "card": {}},
	{"case": "full, pressed", "card": {"paid": 4}, "pressed": true},
	{"case": "a password, solo, the first second", "card": {"pw": true, "size": 1, "paid": 1, "total": 2, "created": UNIX_MS}, "at": 1},
	{"case": "squad, long texts, typed rules", "card": {"name": "THE GOLDEN DEN OF WOLVES", "host_name": "WWWWWWWWWWWWWWWW", "size": 4, "paid": 7,
		"total": 8, "fee": 500, "pw": true, "rules": "no grenades, no walls, snipers only, and nobody talks to the wolf before the third round"}, "at": 2},
	{"case": "the highest fee, wide", "card": {"fee": 100_000, "size": 4, "paid": 1, "total": 8}, "size": Vector2(1520, 146), "at": 3},
	{"case": "its time is over", "card": {"created": UNIX_MS - 1_300_000}},
	{"case": "no time, no host's name", "card": {"created": 0, "host_name": ""}},
	{"case": "narrow", "card": {"name": "LOUP SOLITAIRE ÉTERNEL", "rules": "NO GRENADES, NO HEALING"}, "size": Vector2(980, 146)},
	{"case": "narrow, every text cut", "card": {"name": "WWWWWWWWWWWWWWWWWWWWWWWW", "host_name": "WWWWWWWWWWWWWWWW", "code": "888888", "size": 4, "paid": 8,
		"total": 8, "fee": 500, "pw": true, "rules": "no grenades, no walls, snipers only, and nobody talks to the wolf before the third round"},
		"size": Vector2(900, 146), "pressed": true},
]
## the create page's rules, as they come in a card's "rules" (RoomRules.text), each drawn on an open SQUAD card
const RULE_CASES := [{}, {"gun": "fixed", "throw": false, "zone": false}, {"rounds": 3, "ammo": true, "hp": 100}]
const WORD_CASES := [["RULES: CLASSIC", 400.0], ["RULES: CLASSIC", 90.0], ["RULES: CLASSIC", 20.0], ["RULES: NO GRENADES  ·  NO WALLS  ·  SNIPERS", 200.0],
	["RULES: NO GRENADES  ·  NO WALLS  ·  SNIPERS", 160.0], ["RULES: ONE, TWO, THREE; FOUR - FIVE", 130.0], ["RULES: CUT ALREADY…", 120.0], ["", 10.0],
	["ONEWORDTHATISFARTOOLONG", 60.0]]
const ICON_TIMES := [-1.0, 0.0, 0.3, 0.45, 0.59, 0.7, 0.8, 2.0]


## make_smallui.gd's recorder, each list of points as it was at its call: Godot fills a plate, then closes the very same list (an array is
## handed over, not copied) for the outline's call, which must not add a point to the fill recorded before.
class Drawn2D extends Calls2D:
	func draw_polyline(points: PackedVector2Array, color: Color, width := -1.0, antialiased := false) -> void:
		super(points.duplicate(), color, width, antialiased)

	func draw_colored_polygon(points: PackedVector2Array, color: Color, uvs := PackedVector2Array(), texture: Texture2D = null) -> void:
		super(points.duplicate(), color, uvs, texture)


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not DirAccess.dir_exists_absolute(args[0]) or args[1].length() < 7:
		printerr("make_paid_rooms: usage: godot --headless --path <worktree>/LoneWolfArena -s <this file> -- <output folder> <pin>")
		quit(2)
		return
	var ui = load(SRC_UI)
	var rl = load(SRC_RL)
	var hd = _draw_copy()
	if root.get_node_or_null("Game") == null or ui == null or rl == null or hd == null:
		_fail("the game's autoloads or scripts did not load")
		quit(1)
		return
	for k: String in FACE_KINDS:
		var f: Font = hd.face(k)
		if not _faces.has(f):
			_faces[f] = k
	var rec_script := _recorder()
	if rec_script == null:
		quit(1)
		return
	var drawing = rec_script.new()
	drawing.HD = hd
	drawing.MET = _metrics
	drawing.FACES = _faces
	var body := {
		"pin": args[1], "made_by": "LoneWolfArena/Unity/Goldens/Money/make_paid_rooms.gd", "godot": Engine.get_version_info().string,
		"what": "PAID CUSTOM's cards, tab, mark and a paid room's ENTRY chip, as the Godot game draws them",
		"sources": ["scripts/room_list.gd", "scripts/room_page.gd", "scripts/prize_banner.gd", "scripts/lobby_coins.gd", "scripts/hud_draw.gd",
			"scripts/ui.gd", "scripts/server_api.gd", "scripts/room_rules.gd", "assets/fonts/"],
		"constants": {"PAID_ROW_H": rl.PAID_ROW_H, "PAID_JOIN_W": rl.PAID_JOIN_W, "PAID_BTN_TOP": rl.PAID_BTN_TOP, "PAID_BTN_GAP": rl.PAID_BTN_GAP,
			"GOLD_DARK": rl.GOLD_DARK, "GOLD_MID": rl.GOLD_MID},
		"unix_ms": UNIX_MS, "ticks": TICKS,
		"fit_words": _words(drawing),
		"card_draw": _cards(ui, rl, drawing),
		"tab_draw": _tabs(drawing),
		"chip_draw": _chips(drawing),
		"icon_draw": _icons(drawing),
	}
	body["text_metrics"] = _metrics
	if _fails > 0:
		printerr("make_paid_rooms: %d failure(s); nothing written" % _fails)
		quit(1)
		return
	var text := _json(_value(body)) + "\n"
	if JSON.parse_string(text) == null:
		printerr("make_paid_rooms: not valid JSON; nothing written")
		quit(1)
		return
	var out := FileAccess.open(args[0].trim_suffix("/").path_join("paid_rooms.json"), FileAccess.WRITE)
	if out == null:
		printerr("make_paid_rooms: cannot write paid_rooms.json")
		quit(1)
		return
	out.store_string(text)
	out.close()
	print("make_paid_rooms: wrote paid_rooms.json (pin %s)" % args[1])
	quit(0)


## make_smallui.gd's script of drawing functions with PAID CUSTOM's added.
func _recorder() -> GDScript:
	var base := super()
	if base == null:
		return null
	var parts := PackedStringArray([base.source_code, "const TICKS := %d" % TICKS, "const UNIX_MS := %d" % UNIX_MS])
	for c: String in ["GOLD_DARK", "GOLD_MID", "PAID_JOIN_W"]:
		parts.append("const %s := RoomList.%s" % [c, c])
	for c: String in ["GOLD_HI", "GOLD_LO"]:
		parts.append("const %s := PrizeBanner.%s" % [c, c])
	parts.append("""func _paid_icon(ci, c: Vector2, h: float, glint := -1.0) -> void:
	ci.calls.append({"op": "paid_icon", "center": c, "height": h, "glint": glint})
""")
	parts.append(_swap(_plain(_cut(SRC_RL, "fit_words")), "HudDraw.text_width(", "_tw("))
	var row := _plain(_cut(SRC_RL, "draw_paid_row"))
	row = _swap(row, "func draw_paid_row(b: Button,", "func draw_paid_row(b,")
	row = _swap(row, "var sz := b.size", "var sz: Vector2 = b.size")
	row = _swap(row, "Cloud.unix_ms() + Server.server_offset", "UNIX_MS")
	row = _swap(row, " rules_line(", " RoomList.rules_line(")
	parts.append(_money(row))
	var tab := _lambda(SRC_RL, "\tvar word := \"PAID CUSTOM\" if paid else \"CUSTOM ROOM\"\n\tb.draw.connect(func() -> void:\n",
		"\n\tif paid:\n\t\tPrizeBanner.glint_on(b, 0.4)", 1, "func _kind_tab(b, paid: bool, on: bool, word: String) -> void:")
	parts.append(_money(_swap(tab, "var s := b.size", "var s: Vector2 = b.size")))
	var chip := _lambda(SRC_RP, "\tchip.draw.connect(func() -> void:\n", "\n\tchip.pressed.connect(", 1, "func _paid_chip(chip, now: Dictionary) -> void:")
	chip = _swap(chip, "\tvar now := paid_state(Game.cloud_service())\n\tif now.is_empty():\n\t\treturn\n", "")
	parts.append(_money(_swap(chip, "var sz := chip.size", "var sz: Vector2 = chip.size")))
	parts.append(_plain(_cut(SRC_PB, "draw_trophy")))
	parts.append(_swap(_plain(_cut(SRC_PB, "draw_paid_icon")), "LobbyCoins.draw_coin(", "draw_coin("))
	if _fails > 0:
		return null
	var s := GDScript.new()
	s.source_code = "\n\n".join(parts)
	var err := s.reload()
	if err != OK:
		_fail("the paid drawings' recorder did not compile (%s)" % error_string(err))
		return null
	return s


## A drawing's calls to other scripts, sent to the copies that draw into the recorder.
func _money(src: String) -> String:
	src = _swap(src, "Time.get_ticks_msec()", "TICKS")
	src = _swap(src, "PrizeBanner.draw_paid_icon(", "_paid_icon(")
	return src.replace("LobbyCoins.draw_coin(", "draw_coin(").replace("LobbyCoins.draw_gem(", "draw_gem(") \
		.replace("HudDraw.text_width(", "_tw(").replace("HudDraw.", "HD.")


func _calls(size: Vector2, draw: Callable, disabled := false, hovered := false, pressed := false) -> Array:
	var rec := Drawn2D.new()
	rec.faces = _faces
	rec.metrics = _metrics
	rec.size = size
	rec.disabled = disabled
	rec.hovered = hovered
	rec.pressed = pressed
	draw.call(rec)
	return rec.calls


func _words(drawing) -> Array:
	var out := []
	for c: Array in WORD_CASES:
		out.append([c[0], c[1], drawing.fit_words(c[0], c[1], 15, "bold")])
	return out


func _cards(ui, rl, drawing) -> Array:
	var people: Texture2D = ui.icon_texture("v_player")
	var rules = load("res://scripts/room_rules.gd")
	if people == null or rules == null:
		_fail("the people picture or the rules did not load")
		return []
	var cases := CARD_CASES.duplicate()
	for i in RULE_CASES.size():
		var r: Dictionary = rules.classic(4)
		r.merge(RULE_CASES[i], true)
		cases.append({"case": "the create page's rules %d" % i, "card": {"size": 4, "paid": 2, "total": 8, "rules": rules.text(r)}})
	var out := []
	for c: Dictionary in cases:
		var card: Dictionary = CARD.duplicate()
		card.merge(c["card"], true)
		var s: Vector2 = c.get("size", Vector2(1212, rl.PAID_ROW_H))
		var at: int = c.get("at", 0)
		out.append({"case": c["case"], "size": s, "card": card, "at": at, "pressed": c.get("pressed", false), "people_size": people.get_size(),
			"calls": _calls(s, func(rec) -> void:
				rec.set_meta("glint_phase", at * 0.9)
				drawing.draw_paid_row(rec, card, people), false, false, c.get("pressed", false))})
	return out


func _tabs(drawing) -> Array:
	var out := []
	for paid: bool in [false, true]:
		for on: bool in [false, true]:
			var s := Vector2(250 if paid else 220, 56)
			out.append({"paid": paid, "on": on, "size": s,
				"calls": _calls(s, func(rec) -> void: drawing._kind_tab(rec, paid, on, "PAID CUSTOM" if paid else "CUSTOM ROOM"))})
	return out


func _chips(drawing) -> Array:
	var out := []
	for c: Array in [[20, 1, true], [20, 2, false], [100_000, 4, false]]:
		out.append({"fee": c[0], "size": c[1], "paid": c[2],
			"calls": _calls(Vector2(300, 60), func(rec) -> void: drawing._paid_chip(rec, {"fee": c[0], "size": c[1], "paid": c[2]}))})
	return out


func _icons(drawing) -> Array:
	var out := []
	for t: float in ICON_TIMES:
		out.append({"glint": t, "center": Vector2(70, 72), "height": 88.8,
			"calls": _calls(Vector2(140, 146), func(rec) -> void: drawing.draw_paid_icon(rec, Vector2(70, 72), 88.8, t))})
	return out
