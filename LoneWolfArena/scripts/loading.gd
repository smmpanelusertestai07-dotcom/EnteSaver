class_name Loading
extends Control
## Boot / loading screen (the main scene) and the "match loading" card, both in the reference's
## convention for its loading screens.
##
## BOOT: on launch the studio mark (IntroSting) plays on top; then this screen is cut in (no fade):
## ONE static key art (assets/ui/keyart_clean.jpg, a soft dark vignette over its foot), the logo
## small in the top-right corner (make_logo / place_logo: about 18 % of the width) and a hair-thin
## progress line near the bottom (draw_line_bar: a 4 px fill on an 8 px hatched track, 86 % of the
## width, 4.5 % above the bottom edge, a spark at its head) with one line of small white caps centred
## over it (boot_text): LOADING... while the bar is still empty, then the percent, then the last
## status sentence once the files are in. No tips and no version here (the version is on the login
## screen, the tips on the match card). Meanwhile the heavy resources (character + animation GLBs,
## the props the arena and the fighters use, every sound) load on worker threads
## (ResourceLoader.load_threaded_request). They stay referenced by a small holder node under the
## root ("LoadingCache"), so later scene changes reuse them instead of reading the disk again; the
## sounds also go into Audio's cache. Then a cut to Game.goto_login() (the guest login, or the
## lobby). It never hangs: after TIMEOUT_S it moves on anyway; the files that are still loading then
## are collected by the holder as they finish (every threaded request gets its load_threaded_get,
## so no load token is left behind). The screen's own times (LOADING_S, VISIBLE_MIN, STATUS_S) count
## from when the mark is gone, and the whole way to the next screen is no longer than before.
## The percent never runs backwards (step_progress) and never reads 100 % (pct_text: the screen is
## cut away when the load is complete). Automated runs (Game.autotest) skip the boot and the mark
## and go to the lobby (their scripts expect it) unless a screenshot tour sets `hold_for_test` to
## look at this screen.
##
## MATCH: Loading.start_match(host) puts the card on top of `host`, cut in: the key art dark and
## blurred (blurred_art), a teaching card in the middle (one of TOPICS drawn by us with dashed
## callouts) with ONE tip line under it (the tips live here), the topic's title and the match's own
## card top left (the mode, "TRAINING GROUND" or "LONE WOLF", with the match's chips, see
## match_info(), or for DUO / SQUAD team_info()), the logo top right as at boot, "LOADING <MODE>
## (CARGO CAGE)..." over the left end of the same progress line and the percent over its right end.
## It loads the arena scene (Game.arena_scene()) on a thread for at least MATCH_MIN_S, then
## Game.goto_arena().

const TIMEOUT_S := 12.0
const LOADING_S := 0.3           # boot: LOADING... with the bar empty, once the mark is gone
const VISIBLE_MIN := 1.0         # boot: the bar's time floor (the screen is seen at least this long)
const STATUS_S := 0.3            # boot: the last status sentence before the cut
const LAST_STATUS := "PREPARING THE ARENA..."
const MATCH_MIN_S := 1.2
const MATCH_MAX_S := 6.0
## Prop GLBs loaded at boot. forklift and tank have no GLB yet (the map builds them from boxes
## and the loader skips missing files).
const PROPS := ["container", "container_40", "container_open", "crate", "wall_bay", "wall_column", "rollup_door",
	"roof_truss", "lamp_tube", "barrel", "pallet", "bollard", "fire_cabinet", "forklift", "tank",
	"weapon_ar", "weapon_smg", "weapon_sg", "weapon_pistol", "weapon_sniper", "medkit", "grenade", "shield_wall"]
const TIPS := [
	"Hold FIRE and drag to keep aiming while you shoot.",
	"Headshots hit 2 to 4 times harder, legs take less. Aim for the head.",
	"A medkit heals 75 HP over 4 seconds. Firing cancels it.",
	"One tap on WALL puts up a shield wall. Tap the frag, then FIRE to throw it.",
	"Put up a shield wall, then heal behind it.",
	"Push the joystick past the ring to sprint.",
	"Pick the gun in the prep: a 1 VS 1 shares it (15 s), DUO and SQUAD pick their own (10 s).",
	"In a 1 VS 1 a gun picked for two rounds rests for the 4 rounds after.",
	"Magazine empty up close? SWITCH to the WREN 9 sidearm: quicker than a reload.",
	"The first 20 seconds the zone covers the hall; then it closes until the clock runs out. Stay inside.",
	"Crouch or go prone to make yourself a smaller target.",
	"A frag does up to 150 damage after a 3-second fuse. A vest stops a third of it.",
]
## The progress line: x from BAR_X over BAR_W of the width, its centre BAR_Y down (boot); on the
## match card a little higher and shorter (MATCH_BAR_Y, MATCH_BAR_W) with the percent right of its
## end, the status over it and the tip under it.
const BAR_X := 0.07
const BAR_W := 0.86
const BAR_Y := 0.955
const MATCH_BAR_Y := 0.913
const MATCH_BAR_W := 0.826
const TRACK := 8.0               # the hatched track's height (px)
const FILL := 4.0                # the fill's height (px)
const SHOWN_MAX := 0.99          # the line and the percent stop short of full: the screen is cut away
const BOOT_RATE := 10.0          # boot: how fast the shown progress follows its goal (1/s)
const BOOT_DONE := 0.97          # boot: the shown progress at which the load counts as complete
## The logo in the top-right corner (boot, match card, login): its width a share of the screen's,
## at most LOGO_MAX_H of the height, LOGO_RIGHT from the right edge, LOGO_TOP from the top.
const LOGO_W := 0.18
const LOGO_MAX_H := 0.12
const LOGO_RIGHT := 0.06
const LOGO_TOP := 0.022

## Screenshot tours set this to keep the boot screen up (no automatic lobby).
static var hold_for_test := false
## Checks set this to keep the match overlay up at least this many seconds (a slow phone's load).
static var delay_for_test := 0.0


## The root node "LoadingCache": keeps the boot preloads referenced (meta "resources") and
## collects the requests that were still in flight when the boot screen timed out.
class Cache extends Node:
	var pending: Array[String] = []

	func _ready() -> void:
		process_mode = Node.PROCESS_MODE_ALWAYS
		set_process(not pending.is_empty())

	func collect(paths: Array[String]) -> void:
		pending.append_array(paths)
		set_process(not pending.is_empty())

	func _process(_delta: float) -> void:
		var keep: Array = get_meta("resources", [])
		for i in range(pending.size() - 1, -1, -1):
			var st := ResourceLoader.load_threaded_get_status(pending[i])
			if st == ResourceLoader.THREAD_LOAD_IN_PROGRESS:
				continue
			if st == ResourceLoader.THREAD_LOAD_LOADED or st == ResourceLoader.THREAD_LOAD_FAILED:
				var r := ResourceLoader.load_threaded_get(pending[i])
				if r:
					keep.append(r)
			pending.remove_at(i)
		set_meta("resources", keep)
		if pending.is_empty():
			set_process(false)

var mode := "boot"
var progress := 0.0                # shown value 0..1 (smoothed, never goes back)
var done := false
var _target := 0.0
var _paths: Array[String] = []
var _weights: Array[float] = []
var _t := 0.0
var _vis_t := 0.0                  # boot: seconds shown (the mark gone)
var _done_at := 0.0                # boot: _vis_t when the load was complete
var _tip_i := 0
var _content: Control              # everything but the art, kept clear of a camera cutout
var _bar: Control
var _text: Label                   # boot: the one line over the bar
var _pct: Label                    # match: the percent over the bar's right end
var _status: Label                 # match: LOADING <MODE> (CARGO CAGE)... over its left end
var _tip: Label                    # match: the one tip line
var _art: TextureRect
var _arena_scene: Resource
var _match_status := "LOADING..."
## The teaching topic the match card shows (TOPICS key; a test may set it), random when "".
static var topic_for_test := ""
var _leaving := false
var _start_ms := 0


## Shows the match loading overlay above `host` and then starts the match.
static func start_match(host: Node) -> void:
	var layer := CanvasLayer.new()
	layer.layer = 100
	layer.process_mode = Node.PROCESS_MODE_ALWAYS
	var l := Loading.new()
	l.mode = "match"
	layer.add_child(l)
	host.add_child(layer)


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	UI.full_rect(self)
	mouse_filter = Control.MOUSE_FILTER_STOP
	_start_ms = Time.get_ticks_msec()
	_tip_i = randi() % TIPS.size()
	if mode == "boot":
		if Game.autotest != "" and not hold_for_test:
			Game.goto_login.call_deferred()
			return
		Game.mark("boot screen")
		_build_boot()
		IntroSting.play_over(self)          # the studio mark on top: the loads below run under it
		_start_boot_loads()
	else:
		_build_match()
		if ResourceLoader.exists("res://scenes/arena.tscn"):
			ResourceLoader.load_threaded_request("res://scenes/arena.tscn")
	# (both come in with a cut: no fade)


# ---------------------------------------------------------------- layout

## The key art over the whole screen (cover), static: sharp at boot, blurred under the match card;
## a light shade at the top (the logo) and a soft dark vignette over the foot (the progress line).
func _backdrop(blur: bool) -> void:
	var bg := ColorRect.new()
	bg.color = Color(0.06, 0.05, 0.08)
	UI.full_rect(bg)
	add_child(bg)
	var tex := blurred_art() if blur else UI.texture("keyart_clean.jpg")
	if tex:
		_art = UI.cover(tex)
		_art.name = "KeyArt"
		_art.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR
		add_child(_art)
	var shade := UI.gradient_rect([[0.0, Color(0, 0, 0, 0.28)], [0.14, Color(0, 0, 0, 0.0)], [0.86, Color(0, 0, 0, 0.0)], [1.0, Color(0, 0, 0, 0.7)]])
	UI.full_rect(shade)
	add_child(shade)


static var _blurred: Texture2D

## The key art blurred for the match card, made once: halved down to 160 px wide (each halving
## averages 2 x 2 pixels) and drawn back up with linear filtering. The sharp art when its pixels
## cannot be read back (a headless run).
static func blurred_art() -> Texture2D:
	if _blurred:
		return _blurred
	var tex := UI.texture("keyart_clean.jpg")
	var img := tex.get_image() if tex else null
	if img == null or img.is_empty() or (img.is_compressed() and img.decompress() != OK):
		return tex
	while img.get_width() > 320:
		img.resize(img.get_width() / 2, maxi(img.get_height() / 2, 1), Image.INTERPOLATE_BILINEAR)
	img.resize(160, maxi(roundi(160.0 * img.get_height() / img.get_width()), 1), Image.INTERPOLATE_BILINEAR)
	_blurred = ImageTexture.create_from_image(img)
	return _blurred


## The logo for the top-right corner (place_logo), or null without the picture.
static func make_logo(node_name: String, vs: Vector2) -> TextureRect:
	var tex := UI.texture("logo.png")
	if tex == null:
		return null
	var lg := TextureRect.new()
	lg.name = node_name
	lg.texture = tex
	lg.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	lg.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT
	lg.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	lg.mouse_filter = Control.MOUSE_FILTER_IGNORE
	place_logo(lg, vs)
	return lg


## Puts the logo small in the top-right corner of a `vs` screen: LOGO_W of its width (at most
## LOGO_MAX_H of its height), LOGO_RIGHT from the right edge, LOGO_TOP from the top.
static func place_logo(lg: TextureRect, vs: Vector2) -> void:
	var aspect := 3.4
	if lg.texture and lg.texture.get_height() > 0:
		aspect = float(lg.texture.get_width()) / float(lg.texture.get_height())
	var w := minf(vs.x * LOGO_W, vs.y * LOGO_MAX_H * aspect)
	lg.anchor_left = 1.0
	lg.anchor_right = 1.0
	lg.anchor_top = 0.0
	lg.anchor_bottom = 0.0
	lg.offset_right = -roundf(vs.x * LOGO_RIGHT)
	lg.offset_left = lg.offset_right - roundf(w)
	lg.offset_top = roundf(vs.y * LOGO_TOP)
	lg.offset_bottom = lg.offset_top + roundf(w / aspect)


func _build_boot() -> void:
	_backdrop(false)
	_content = _content_layer()
	var lg := make_logo("BootLogo", get_viewport_rect().size)
	if lg:
		_content.add_child(lg)
	_build_line(BAR_Y, BAR_W)
	_text = _small_caps("LOADING...", "ProgressText", 0.2, 0.8, BAR_Y, -34.0, -10.0)
	_text.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER


## Everything but the art, kept clear of a camera cutout (the art runs on under it).
func _content_layer() -> Control:
	var c := Control.new()
	c.name = "Content"
	c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	UI.full_rect(c)
	add_child(c)
	UI.keep_clear_of_cutout(c)
	return c


## A line of small white caps with a soft dark shadow (the loading screens' text) in _content: from
## `left` to `right` of the width, `top` .. `bottom` px about `y` of the height.
func _small_caps(text: String, node_name: String, left: float, right: float, y: float, top: float, bottom: float,
		px := 16) -> Label:
	var l := UI.shadowed(UI.label(text, px, UI.TEXT, "heavy"), Vector2(0, 1), Color(0, 0, 0, 0.8))
	l.name = node_name
	l.anchor_left = left
	l.anchor_right = right
	l.anchor_top = y
	l.anchor_bottom = y
	l.offset_top = top
	l.offset_bottom = bottom
	l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	l.clip_text = true
	l.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	l.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_content.add_child(l)
	return l


## The progress line: `w` of the width from BAR_X, its centre `y` down, drawn by draw_line_bar
## with the shown fraction.
func _build_line(y: float, w: float) -> void:
	_bar = Control.new()
	_bar.name = "ProgressLine"
	_bar.anchor_left = BAR_X
	_bar.anchor_right = BAR_X + w
	_bar.anchor_top = y
	_bar.anchor_bottom = y
	_bar.offset_top = -TRACK * 0.5
	_bar.offset_bottom = TRACK * 0.5
	_bar.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_bar.draw.connect(func() -> void: draw_line_bar(_bar, _bar.size, minf(progress, SHOWN_MAX)))
	_content.add_child(_bar)


## The line in `ci` (`s`: the track): a near-black track with fine diagonal hatching, the fill FILL px
## tall through its middle in the accent yellow with a lighter top edge, and at the fill's head a
## small bright spark with a few short ticks trailing it.
static func draw_line_bar(ci: CanvasItem, s: Vector2, frac: float) -> void:
	ci.draw_rect(Rect2(Vector2.ZERO, s), Color(0.07, 0.07, 0.08, 0.9))
	var hatch := PackedVector2Array()
	var x := 0.0
	while x + s.y <= s.x:
		hatch.append(Vector2(x, s.y))
		hatch.append(Vector2(x + s.y, 0.0))
		x += 4.0
	if hatch.size() >= 2:
		ci.draw_multiline(hatch, Color(1, 1, 1, 0.07), 1.0)
	var w := s.x * clampf(frac, 0.0, 1.0)
	if w < 1.0:
		return
	var y0 := (s.y - FILL) * 0.5
	ci.draw_rect(Rect2(0.0, y0, w, FILL), UI.ACCENT)
	ci.draw_rect(Rect2(0.0, y0, w, 1.0), Color(1.0, 0.88, 0.5, 0.95))
	var head := Vector2(w, s.y * 0.5)
	ci.draw_circle(head, 8.0, Color(1.0, 0.78, 0.3, 0.2))
	ci.draw_circle(head, 2.5, Color(1.0, 0.97, 0.86))
	for i in 3:
		var tx := w - 5.0 - i * 5.0
		if tx <= 1.0:
			break
		var a := 0.6 - i * 0.16
		ci.draw_line(Vector2(tx, y0 - 3.0), Vector2(tx, y0 - 1.0), Color(1.0, 0.9, 0.6, a), 1.0)
		ci.draw_line(Vector2(tx - 2.5, y0 + FILL + 1.0), Vector2(tx - 2.5, y0 + FILL + 3.0), Color(1.0, 0.9, 0.6, a), 1.0)


## A percentage as the loading screens show it: whole percent, at most 99 (the screen is cut away
## when the load is complete, so 100 % never sits on screen).
static func pct_text(p: float) -> String:
	return "%d%%" % clampi(floori(p * 100.0 + 0.0001), 0, 99)


## The shown progress one frame on: eased toward `goal`, never back.
static func step_progress(shown: float, goal: float, delta: float, rate: float) -> float:
	return maxf(shown, lerpf(shown, goal, minf(1.0, delta * rate)))


## One frame of the boot screen's bar: the shown progress `shown` toward the loads' `target`, under a
## time floor that keeps the bar empty for LOADING_S of the `vis_t` seconds shown and lets it fill by
## VISIBLE_MIN at the earliest.
static func boot_step(shown: float, target: float, vis_t: float, delta: float) -> float:
	var floor_p := clampf((vis_t - LOADING_S) / (VISIBLE_MIN - LOADING_S), 0.0, 1.0)
	return step_progress(shown, minf(target, floor_p), delta, BOOT_RATE)


## Whether the boot load counts as complete: every file in, the screen seen VISIBLE_MIN and the bar
## all but full.
static func boot_complete(shown: float, target: float, vis_t: float) -> bool:
	return target >= 1.0 and vis_t >= VISIBLE_MIN and shown >= BOOT_DONE


## The boot screen's one line over the bar: LOADING... while the bar is still empty (the first
## LOADING_S shown), then the percent, then the last status sentence once the files are in.
static func boot_text(vis_t: float, shown: float, complete: bool) -> String:
	if complete:
		return LAST_STATUS
	if vis_t < LOADING_S or shown < 0.01:
		return "LOADING..."
	return pct_text(shown)


## What the match card says about the match being loaded: {"mode", "badge", "chips", "desc"}.
## Online it is LONE WOLF (FIRST TO n, 1 VS 1 ONLINE, the opponent's name), else TRAINING GROUND
## against the bot (FIRST TO n, 1 VS BOT, its level) or the target dummy.
static func match_info(online: bool, opponent: String, dummy: bool, difficulty: int, rounds: int, local := false) -> Dictionary:
	if online:
		return {"mode": Game.mode_name("lonewolf"), "badge": "1 VS 1",
			"chips": ["FIRST TO %d" % rounds, "1 VS 1 LOCAL" if local else "1 VS 1 ONLINE", "VS " + opponent],
			"desc": "Win the duel before the zone closes in."}
	if dummy:
		return {"mode": Game.mode_name("training"), "badge": "TRAINING",
			"chips": ["TARGET DUMMY", "ENDLESS HP", "NO ZONE"],
			"desc": "Practise your aim: the dummy never goes down."}
	var level := String(Game.DIFFICULTY_NAMES[clampi(difficulty, 0, Game.DIFFICULTY_NAMES.size() - 1)])
	return {"mode": Game.mode_name("training"), "badge": "1 VS 1",
		"chips": ["FIRST TO %d" % rounds, "1 VS BOT", "BOT: " + level],
		"desc": "Win the duel before the zone closes in."}


## The rounds a DUO / SQUAD match is played to: TeamArena.TEAM_ROUNDS_TO_WIN, or LW_ROUNDS_TO_WIN
## in test runs of the editor binary (never an exported game).
static func team_rounds_to_win() -> int:
	if not OS.has_feature("template") and OS.get_environment("LW_ROUNDS_TO_WIN") != "":
		return maxi(int(OS.get_environment("LW_ROUNDS_TO_WIN")), 1)
	return TeamArena.TEAM_ROUNDS_TO_WIN


## What the match card says about a DUO / SQUAD match (`tm`: Game.team_match): "2 VS 2" / "4 VS 4",
## FIRST TO n, and who plays: "WITH <NAME> VS BOTS" (a TEAM INVITE), "VS <NAME>" (a player found by
## the team search), "VS BOTS" (on this phone: TRAINING GROUND, or a search that found nobody, which
## says so: "NO PLAYER FOUND: YOUR TEAM VS BOTS").
static func team_info(tm: Dictionary, rounds: int) -> Dictionary:
	var n := int(tm.get("size", 2))
	var word := "DUO" if n <= 2 else "SQUAD"
	var mine := int(tm.get("my_slot", 0))
	var my_team := 0
	var mate := ""
	var foe := ""
	var level := 1
	for e: Variant in tm.get("roster", []):
		if e is Dictionary and int((e as Dictionary).get("slot", -1)) == mine:
			my_team = int((e as Dictionary).get("team", 0))
	for e: Variant in tm.get("roster", []):
		if not e is Dictionary:
			continue
		var d := e as Dictionary
		if bool(d.get("bot", true)):
			level = int(d.get("diff", 1))
		elif int(d.get("slot", -1)) != mine:
			if int(d.get("team", 0)) == my_team:
				mate = String(d.get("name", "PLAYER"))
			else:
				foe = String(d.get("name", "PLAYER"))
	var online := bool(tm.get("online", false))
	var training := String(tm.get("mode_id", "")) == "training"
	var chips := ["FIRST TO %d" % rounds, "%d VS %d" % [n, n]]
	var desc := "Knock the other team down, revive your teammates, win the round together."
	if online and mate != "":
		chips.append("WITH %s VS BOTS" % mate)
	elif online:
		chips.append("VS %s" % (foe if foe != "" else "PLAYER"))
	else:
		chips.append("VS BOTS")
		chips.append("BOT: " + String(Game.DIFFICULTY_NAMES[clampi(level, 0, Game.DIFFICULTY_NAMES.size() - 1)]))
		if not training:
			desc = "NO PLAYER FOUND: YOUR TEAM VS BOTS"
	return {"mode": Game.mode_name("training" if training else "lonewolf"), "badge": word,
		"chips": chips, "desc": desc}


## The match card is a teaching card, as the reference's loading screen: over the key art dark and
## blurred, the topic's title by a yellow bar with a grey line under it (top left), a big diagram of
## it drawn by us with dashed yellow callouts (TeachCard), the logo top right as at boot, the match's
## own card (MatchCard: the mode, the chips, one line) under the title; at the foot the progress line
## with "LOADING <MODE> (CARGO CAGE)..." centred over it on a soft dark band, the percent right of its
## end and ONE tip in caps under it (the tips live here, not at boot).
const TOPICS := {
	"zone": ["THE CLOSING ZONE", "Where the round is fought"],
	"wall": ["SHIELD WALL", "Cover you carry with you"],
	"rounds": ["ROUNDS", "How a match is won"],
}


func _build_match() -> void:
	_backdrop(true)
	var shade := ColorRect.new()
	shade.color = Color(0.02, 0.02, 0.04, 0.45)          # the blurred art dark behind the diagram
	shade.mouse_filter = Control.MOUSE_FILTER_IGNORE
	UI.full_rect(shade)
	add_child(shade)
	_content = _content_layer()
	var online := Game.online and Game.session != null
	var opponent := String(Game.session.opponent.get("name", "")) if online else ""
	var info := match_info(online, opponent if opponent != "" else "PLAYER", Game.practice and not online,
		int(Game.settings.difficulty), Game.rounds_to_win(online), online and Game.session is Lan)
	if not Game.team_match.is_empty():
		info = team_info(Game.team_match, team_rounds_to_win())
	var topic := topic_for_test if TOPICS.has(topic_for_test) else String(TOPICS.keys()[randi() % TOPICS.size()])
	# The topic's title and line, top left.
	var head := VBoxContainer.new()
	head.name = "TeachHead"
	head.position = Vector2(48, 40)
	head.add_theme_constant_override("separation", 2)
	head.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_content.add_child(head)
	var title := UI.section(String(TOPICS[topic][0]), 32)
	title.name = "TeachTitle"
	head.add_child(title)
	var sub := UI.label(String(TOPICS[topic][1]), 19, UI.TEXT_DIM, "semi")
	sub.name = "TeachSub"
	head.add_child(sub)
	head.add_child(UI.spacer(14))
	# The match's own card under it: the mode, the chips, one line.
	var card := PanelContainer.new()
	card.name = "MatchCard"
	card.add_theme_stylebox_override("panel", UI.chamfer(Color(0.07, 0.065, 0.06, 0.82), 10, 1, Color(1, 1, 1, 0.1), 12.0, ["br"]))
	card.custom_minimum_size = Vector2(300, 0)
	card.size_flags_horizontal = Control.SIZE_SHRINK_BEGIN
	head.add_child(card)
	var bv := VBoxContainer.new()
	bv.add_theme_constant_override("separation", 4)
	card.add_child(bv)
	var t_row := HBoxContainer.new()
	t_row.add_theme_constant_override("separation", 10)
	var badge := UI.label(" %s " % String(info.badge), 14, UI.INK, "heavy")
	badge.add_theme_stylebox_override("normal", UI.chamfer(UI.ACCENT, 5, 0, Color.TRANSPARENT, 4.0, ["br"]))
	badge.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	t_row.add_child(badge)
	var mode_l := UI.label(String(info.mode), 24, UI.AMBER, "heavy")
	mode_l.name = "MatchMode"
	t_row.add_child(mode_l)
	bv.add_child(t_row)
	var chips := HFlowContainer.new()
	chips.name = "MatchChips"
	chips.add_theme_constant_override("h_separation", 4)
	chips.add_theme_constant_override("v_separation", 4)
	for c: String in info.chips:
		var cp := PanelContainer.new()
		cp.add_theme_stylebox_override("panel", UI.chamfer(Color(1, 1, 1, 0.1), 4, 0, Color.TRANSPARENT, 8.0, []))
		cp.add_child(UI.label(c, 14, UI.TEXT, "bold"))
		chips.add_child(cp)
	bv.add_child(chips)
	var said := String(info.desc).begins_with("NO PLAYER FOUND")      # the team search found nobody: said plainly
	var desc := UI.label(String(info.desc), 16 if said else 14, UI.ACCENT if said else UI.TEXT_DIM, "heavy" if said else "semi")
	desc.name = "MatchDesc"
	desc.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	desc.custom_minimum_size = Vector2(280, 0)
	bv.add_child(desc)
	# The logo, top right (the boot screen's place and size).
	var lg := make_logo("MatchLogo", get_viewport_rect().size)
	if lg:
		_content.add_child(lg)
	# The diagram in the middle.
	var teach := TeachCard.new()
	teach.name = "TeachCard"
	teach.topic = topic
	teach.rounds = Game.rounds_to_win(online) if Game.team_match.is_empty() else team_rounds_to_win()
	teach.anchor_left = 0.33
	teach.anchor_right = 0.75
	teach.anchor_top = 0.2
	teach.anchor_bottom = 0.8
	teach.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_content.add_child(teach)
	# The foot: the status centred over the line on a soft dark band, the percent right of the
	# line's end, one tip under it.
	_match_status = "LOADING %s (CARGO CAGE)..." % String(info.mode)
	_build_line(MATCH_BAR_Y, MATCH_BAR_W)
	var band := UI.gradient_rect([[0.0, Color(0, 0, 0, 0.0)], [0.22, Color(0, 0, 0, 0.55)], [0.78, Color(0, 0, 0, 0.55)],
		[1.0, Color(0, 0, 0, 0.0)]], true)
	band.name = "StatusBand"
	band.anchor_left = 0.29
	band.anchor_right = 0.71
	band.anchor_top = MATCH_BAR_Y
	band.anchor_bottom = MATCH_BAR_Y
	band.offset_top = -44.0
	band.offset_bottom = -12.0
	_content.add_child(band)
	_status = _small_caps(_match_status, "ProgressStatus", 0.22, 0.78, MATCH_BAR_Y, -44.0, -12.0, 18)
	_status.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_pct = _small_caps("0%", "ProgressPct", BAR_X + MATCH_BAR_W + 0.008, 0.985, MATCH_BAR_Y, -14.0, 14.0, 17)
	_tip = _small_caps(String(TIPS[_tip_i % TIPS.size()]).to_upper(), "ProgressTip", 0.05, 0.95, MATCH_BAR_Y, 10.0, 38.0, 17)
	_tip.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER


## The teaching diagram (ours, drawn): ZONE the arena from above with the closing ring, SHIELD WALL
## a fighter crouched behind a wall with shots stopping on it, ROUNDS the score band; each with
## dashed yellow callouts to short labels.
class TeachCard extends Control:
	var topic := "zone"
	var rounds := 5

	func _draw() -> void:
		var r := Rect2(Vector2.ZERO, size)
		draw_rect(r, Color(0.05, 0.05, 0.06, 0.85))
		draw_rect(r, Color(1, 1, 1, 0.85), false, 3.0)
		match topic:
			"wall":
				_wall(r)
			"rounds":
				_rounds(r)
			_:
				_zone(r)

	func _callout(at: Vector2, to: Vector2, text: String) -> void:
		draw_dashed_line(at, to, UI.ACCENT, 3.0, 9.0)
		draw_circle(at, 5.0, UI.ACCENT)
		var right := to.x >= at.x
		HudDraw.text(self, text, to + Vector2(8.0 if right else -8.0, 0), 18, UI.TEXT, 0 if right else 2, 3, "heavy")

	func _zone(r: Rect2) -> void:
		var c := r.get_center()
		var s := minf(r.size.x, r.size.y)
		# the hall from above: the floor, its containers
		var floor_r := Rect2(c - Vector2(s * 0.42, s * 0.42), Vector2(s * 0.84, s * 0.84))
		draw_rect(floor_r, Color(0.2, 0.21, 0.24))
		for b: Array in [[0.12, 0.15, 0.22, 0.1, Color(0.62, 0.22, 0.16)], [0.6, 0.12, 0.1, 0.24, Color(0.18, 0.36, 0.62)],
				[0.18, 0.66, 0.1, 0.22, Color(0.7, 0.48, 0.14)], [0.58, 0.7, 0.26, 0.1, Color(0.24, 0.5, 0.3)], [0.42, 0.42, 0.14, 0.14, Color(0.5, 0.5, 0.52)]]:
			draw_rect(Rect2(floor_r.position + Vector2(b[0], b[1]) * floor_r.size, Vector2(b[2], b[3]) * floor_r.size), b[4])
		# outside the ring: the zone's colour; the ring and where it closes to
		var ring_c := c + Vector2(s * 0.05, s * 0.03)
		var ring_r := s * 0.3
		draw_rect(floor_r, Color(0.3, 0.45, 0.95, 0.22))
		draw_circle(ring_c, ring_r, Color(0.2, 0.21, 0.24, 0.55))
		draw_arc(ring_c, ring_r, 0.0, TAU, 72, Color(1, 1, 1, 0.95), 3.0, true)
		draw_arc(ring_c, ring_r * 0.45, 0.0, TAU, 48, Color(1, 1, 1, 0.6), 2.0, true)
		for i in 4:
			var a := TAU * i / 4.0 + 0.6
			var p0 := ring_c + Vector2.from_angle(a) * ring_r * 0.92
			var p1 := ring_c + Vector2.from_angle(a) * ring_r * 0.55
			draw_line(p0, p1, Color(1, 1, 1, 0.7), 2.0, true)
			draw_colored_polygon(PackedVector2Array([p1, p1 + Vector2.from_angle(a + 2.6) * 9.0, p1 + Vector2.from_angle(a - 2.6) * 9.0]), Color(1, 1, 1, 0.7))
		_callout(ring_c + Vector2(-ring_r * 0.2, -ring_r * 0.1), Vector2(r.position.x - 30.0, r.position.y + r.size.y * 0.55), "SAFE ZONE")
		_callout(ring_c + Vector2.from_angle(-0.7) * ring_r, Vector2(r.end.x + 30.0, r.position.y + r.size.y * 0.18), "IT CLOSES IN")
		_callout(floor_r.position + floor_r.size * Vector2(0.92, 0.92), Vector2(r.end.x + 30.0, r.position.y + r.size.y * 0.82), "OUTSIDE: YOU LOSE HP")

	func _wall(r: Rect2) -> void:
		var g := r.position.y + r.size.y * 0.78
		draw_rect(Rect2(r.position.x + 6, g, r.size.x - 12, r.end.y - g - 6), Color(0.18, 0.18, 0.2))
		# the wall: a tall panel with its hazard stripes
		var wall := Rect2(r.position.x + r.size.x * 0.52, r.position.y + r.size.y * 0.34, r.size.x * 0.06, g - r.position.y - r.size.y * 0.34)
		draw_rect(wall, Color(0.35, 0.62, 0.95, 0.85))
		draw_rect(wall, Color(0.8, 0.9, 1.0), false, 2.0)
		UI.draw_hazard(self, Rect2(wall.position.x, wall.position.y, wall.size.x, 10.0), 6.0)
		# the fighter crouched behind it (a simple figure of ours)
		var fx := r.position.x + r.size.x * 0.4
		var col := Color(0.92, 0.92, 0.94)
		draw_circle(Vector2(fx, g - r.size.y * 0.3), r.size.y * 0.045, col)
		draw_colored_polygon(PackedVector2Array([Vector2(fx - r.size.x * 0.05, g - r.size.y * 0.25), Vector2(fx + r.size.x * 0.04, g - r.size.y * 0.25),
			Vector2(fx + r.size.x * 0.06, g - r.size.y * 0.1), Vector2(fx - r.size.x * 0.06, g - r.size.y * 0.1)]), col)
		draw_rect(Rect2(fx - r.size.x * 0.06, g - r.size.y * 0.1, r.size.x * 0.12, r.size.y * 0.1), col.darkened(0.25))
		# the medkit's cross by it
		var mk := Vector2(fx - r.size.x * 0.13, g - r.size.y * 0.06)
		draw_rect(Rect2(mk - Vector2(14, 14), Vector2(28, 28)), Color(0.9, 0.2, 0.2))
		draw_rect(Rect2(mk - Vector2(3, 10), Vector2(6, 20)), Color.WHITE)
		draw_rect(Rect2(mk - Vector2(10, 3), Vector2(20, 6)), Color.WHITE)
		# shots from the right stopping on it
		for i in 3:
			var y := wall.position.y + wall.size.y * (0.25 + 0.25 * i)
			draw_dashed_line(Vector2(r.end.x - 20.0, y - 10.0 + i * 6.0), Vector2(wall.end.x + 4.0, y), Color(1, 0.6, 0.2, 0.9), 2.0, 12.0)
			draw_circle(Vector2(wall.end.x + 2.0, y), 4.0, Color(1, 0.85, 0.4))
		_callout(wall.position + Vector2(wall.size.x * 0.5, 4.0), Vector2(r.end.x + 30.0, r.position.y + r.size.y * 0.16), "SHIELD WALL")
		_callout(mk, Vector2(r.position.x - 30.0, r.position.y + r.size.y * 0.5), "HEAL BEHIND IT")
		_callout(Vector2(wall.end.x + 2.0, wall.position.y + wall.size.y * 0.75), Vector2(r.end.x + 30.0, r.position.y + r.size.y * 0.74), "SHOTS STOP HERE")

	func _rounds(r: Rect2) -> void:
		var c := r.get_center()
		var band := Rect2(c.x - r.size.x * 0.4, c.y - 44.0, r.size.x * 0.8, 88.0)
		draw_rect(band, Color(0.08, 0.08, 0.1, 0.95))
		var half := band.size.x * 0.5
		draw_rect(Rect2(band.position, Vector2(half - 30.0, band.size.y)), Color(0.18, 0.4, 0.85, 0.85))
		draw_rect(Rect2(band.position + Vector2(half + 30.0, 0), Vector2(half - 30.0, band.size.y)), Color(0.9, 0.42, 0.14, 0.85))
		HudDraw.text(self, "3", Vector2(band.position.x + half * 0.5, c.y), 56, Color.WHITE, 1, 4, "number")
		HudDraw.text(self, "2", Vector2(band.end.x - half * 0.5, c.y), 56, Color.WHITE, 1, 4, "number")
		HudDraw.text(self, "VS", c, 22, UI.TEXT_DIM, 1, 0, "heavy")
		# the round pips under the band: won ones lit
		var n := clampi(rounds, 1, 9)
		for side in 2:
			for i in n:
				var won := i < (3 if side == 0 else 2)
				var x := band.position.x + 18.0 + i * 22.0 if side == 0 else band.end.x - 18.0 - i * 22.0
				var pc := Vector2(x, band.end.y + 22.0)
				draw_circle(pc, 7.0, (Color(0.4, 0.65, 1.0) if side == 0 else Color(1, 0.6, 0.3)) if won else Color(1, 1, 1, 0.18))
		_callout(Vector2(band.position.x + half * 0.5, band.position.y), Vector2(r.position.x - 30.0, r.position.y + r.size.y * 0.62), "YOUR ROUNDS")
		_callout(Vector2(band.end.x - half * 0.5, band.position.y), Vector2(r.end.x + 30.0, r.position.y + r.size.y * 0.15), "THEIRS")
		_callout(Vector2(band.position.x + 18.0 + (n - 1) * 22.0, band.end.y + 22.0), Vector2(r.end.x + 30.0, r.position.y + r.size.y * 0.86),
			"FIRST TO %d WINS" % n)


## Vertical gradient for big outlined titles: glyph fill fades from `top` to `bottom` over
## `height` px of the label; the (dark) outline keeps its colour.
static func gradient_text_material(top: Color, bottom: Color, height: float) -> ShaderMaterial:
	var sh := Shader.new()
	sh.code = "shader_type canvas_item;\nuniform vec4 top_col : source_color;\nuniform vec4 bottom_col : source_color;\nuniform float height = 100.0;\nvarying float vy;\nvoid vertex() { vy = clamp(VERTEX.y / height, 0.0, 1.0); }\nvoid fragment() {\n\tvec4 tex = texture(TEXTURE, UV);\n\tfloat fill = step(0.5, COLOR.r + COLOR.g + COLOR.b - 1.0);\n\tvec3 g = mix(top_col.rgb, bottom_col.rgb, smoothstep(0.25, 0.8, vy));\n\tCOLOR = vec4(mix(COLOR.rgb, g, fill), COLOR.a * tex.a);\n}\n"
	var m := ShaderMaterial.new()
	m.shader = sh
	m.set_shader_parameter("top_col", top)
	m.set_shader_parameter("bottom_col", bottom)
	m.set_shader_parameter("height", height)
	return m


# ---------------------------------------------------------------- loading

func _start_boot_loads() -> void:
	var paths: Array[String] = []
	var weights: Array[float] = []
	for p in ["res://assets/character/character.glb"] + CharacterModel.EXTRA_GLBS:
		paths.append(p)
		weights.append(8.0 if p.ends_with("character.glb") else 2.0)
	for n in PROPS:
		paths.append("res://assets/props/%s.glb" % n)
		weights.append(1.0)
	# the player's outfit's own body (scripts/bundle_body.gd), when it has one: the lobby wears it at once
	var body := BundleBody.glb_path(BundleBody.key_of(String(Game.profile.get("bundle", ""))))
	if body != "":
		paths.append(body)
		weights.append(3.0)
	for f in _list("res://assets/audio/"):
		if f.ends_with(".wav") or f.ends_with(".ogg"):
			paths.append("res://assets/audio/" + f)
			weights.append(0.25)
	paths.append("res://scenes/lobby.tscn")
	weights.append(0.5)
	# One worker task per file (no sub-threads: with them the engine leaks its load tokens).
	for i in paths.size():
		if ResourceLoader.exists(paths[i]) and ResourceLoader.load_threaded_request(paths[i], "", false) == OK:
			_paths.append(paths[i])
			_weights.append(weights[i])


## File names in a res:// folder (works in exported builds, where the originals are remapped).
func _list(dir: String) -> PackedStringArray:
	var out := PackedStringArray()
	for f in ResourceLoader.list_directory(dir):
		if not f.ends_with("/"):
			out.append(f)
	return out


func _poll_boot() -> void:
	var total := 0.0
	var got := 0.0
	var finished := true
	var prog := []
	for i in _paths.size():
		var st := ResourceLoader.load_threaded_get_status(_paths[i], prog)
		total += _weights[i]
		match st:
			ResourceLoader.THREAD_LOAD_IN_PROGRESS:
				finished = false
				got += _weights[i] * (float(prog[0]) if prog.size() > 0 else 0.0)
			_:
				got += _weights[i]
	_target = 1.0 if total <= 0.0 else got / total
	if finished:
		_target = 1.0


## Takes every finished request (load_threaded_get) into the holder; requests still in flight
## (only after a timeout) are left to the holder, which collects them when they finish (a get
## now would block the main thread).
func _finish_boot() -> void:
	var keep: Array[Resource] = []
	var pending: Array[String] = []
	for p in _paths:
		var st := ResourceLoader.load_threaded_get_status(p)
		if st == ResourceLoader.THREAD_LOAD_IN_PROGRESS:
			pending.append(p)
		elif st == ResourceLoader.THREAD_LOAD_LOADED or st == ResourceLoader.THREAD_LOAD_FAILED:
			var r := ResourceLoader.load_threaded_get(p)
			if r:
				keep.append(r)
				if p.begins_with("res://assets/audio/"):
					Audio.stream(p.get_file().get_basename())
	if not CharacterModel.EXTRA_GLBS.any(func(q: String) -> bool: return pending.has(q)):
		CharacterModel.extra_animations()
	var root := get_tree().root
	var holder := root.get_node_or_null("LoadingCache")
	if holder == null:
		holder = Cache.new()
		holder.name = "LoadingCache"
		root.add_child.call_deferred(holder)
	holder.set_meta("resources", keep)
	if holder is Cache:
		(holder as Cache).collect(pending)
	if pending.is_empty():
		Game.mark("boot loaded %d files in %.1fs" % [keep.size(), _t])
	else:
		Game.mark("boot timeout: %d files still loading" % pending.size())
	# The arena's shaders compile now, under the boot screen, not in a match's first frames (an
	# online match waits for a loading phone only so long). Under the root: it outlives the boot.
	if not hold_for_test and Game.autotest == "" and DisplayServer.get_name() != "headless":
		root.add_child.call_deferred(ShaderWarmup.new())


func _process(delta: float) -> void:
	if _bar == null:
		return
	_t += delta
	if mode == "boot":
		_process_boot(delta)
	else:
		_process_match(delta)
	_bar.queue_redraw()


## The boot screen's own time runs from when the mark is gone: LOADING... with the bar empty for
## LOADING_S, then the real progress with a time floor (seen at least VISIBLE_MIN), the percent over
## the bar; once the files are in, the last status sentence for STATUS_S, then a cut to the login
## (or the lobby). The loads themselves run from the start, under the mark too.
func _process_boot(delta: float) -> void:
	var mark_on := IntroSting.playing(self)
	if not mark_on:
		_vis_t += delta
	if not done:
		_poll_boot()
		progress = boot_step(progress, _target, _vis_t, delta)
		if boot_complete(progress, _target, _vis_t):
			done = true
			_done_at = _vis_t
			_finish_boot()
		elif (Time.get_ticks_msec() - _start_ms) / 1000.0 > TIMEOUT_S:   # real time: never hangs
			done = true
			_done_at = _vis_t
			Game.mark("boot timeout")
			_finish_boot()
	_text.text = boot_text(_vis_t, progress, done)
	if done and not _leaving and not hold_for_test and not mark_on and _vis_t - _done_at >= STATUS_S:
		_leaving = true
		# A cut: the next screen's first frame is drawn on the project's near-black clear colour.
		Game.goto_login()


func _process_match(delta: float) -> void:
	var path := Game.arena_scene()
	var loaded := true
	if _arena_scene == null and ResourceLoader.exists(path):
		var st := ResourceLoader.load_threaded_get_status(path)
		if st == ResourceLoader.THREAD_LOAD_LOADED:
			_arena_scene = ResourceLoader.load_threaded_get(path)
		elif st == ResourceLoader.THREAD_LOAD_IN_PROGRESS:
			loaded = false
	var goal := clampf(_t / MATCH_MIN_S, 0.0, 1.0) * (1.0 if loaded else 0.85)
	progress = step_progress(progress, goal, delta, 8.0)
	_pct.text = pct_text(progress)
	var real_s := (Time.get_ticks_msec() - _start_ms) / 1000.0
	if not _leaving and real_s >= delay_for_test and ((loaded and _t >= MATCH_MIN_S) or real_s >= MATCH_MAX_S):
		_leaving = true
		# A cut to the arena: the card goes with the lobby's scene, its percent short of 100.
		Game.goto_arena()
