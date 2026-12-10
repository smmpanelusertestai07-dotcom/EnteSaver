class_name HudPanels
extends Control
## Overlay panels of the in-match HUD, drawn above everything else:
##  - the pre-round weapon pick: near-black panel with corner brackets, a header that names the
##    rounds the pick holds for ("PICK FOR ROUNDS 1-2"; DUO / SQUAD "PICK YOUR WEAPON FOR ROUND n",
##    the target dummy "PICK YOUR WEAPON", see pick_header), a "| WEAPON" label, a 6-column grid of gun cards (silhouette, name, class; the
##    choice gets a yellow outline and a tick), the choice's STAT PANEL (the reference roster's
##    armoury: DAMAGE, RATE OF FIRE, RANGE, RELOAD SPEED, MAGAZINE, ACCURACY, MOVEMENT SPEED and
##    ARMOR PENETRATION in two columns, bars 0-100 from Weapons.stat_bars, the magazine as its
##    rounds, "5 -> 7" with the MAGAZINE), its attachments as chips with their line
##    (Weapons.attach_effect), a countdown and a yellow SELECT button. It calls on_pick exactly once: SELECT or the close X
##    confirm the current choice, so does the timer. A 1 vs 1 adds the ROUNDS strip under the title
##    (a numbered disc per round of the match: blue the rounds this player picks for, orange the
##    other's, the pair being picked ringed in yellow) and greys the guns on cooldown (our clock
##    glyph and "n ROUNDS" on the card; a tap on one does nothing). The side that does not pick
##    sees the same panel read-only (open_pick with `watch` = the picker's name): the cards, the
##    strip from its own view and the countdown ring, no choice marked, nothing to tap, SELECT
##    dimmed, the header "WAITING FOR <NAME> TO PICK FOR ROUNDS 3-4"; it never calls on_pick and
##    the HUD closes it once the pick arrives (its X closes it sooner);
##  - the scoreboard (rows from arena.scoreboard_rows()), usable while the match runs. It stays
##    between the widgets listed in `avoid` (the HUD passes the minimap and the weapon panel),
##    so on 16:9 it gets narrower and its header and columns shrink to fit instead of covering them.
##    DUO / SQUAD (a team arena): grouped by team, BLUE (the player's, the player first) then
##    ORANGE, each under its band with the rounds won; columns STATUS (UP / KNOCKED / OUT / LEFT),
##    KILLS, KNOCKS, REVIVES, DAMAGE, HP; shorter rows so a SQUAD board fits a 720 px screen.
## The HUD sends taps here first (tap() returns true when a panel used the tap).

const CLASS_NAMES := {"AR": "ASSAULT RIFLE", "SMG": "SUBMACHINE GUN", "SG": "SHOTGUN", "PISTOL": "PISTOL",
	"DMR": "MARKSMAN RIFLE", "SNIPER": "SNIPER RIFLE", "MELEE": "MELEE"}
const COLS := 6
const CARD_H := 0.16              # a gun card's height (HUD units)
const STAT_ROW := 0.03            # one row of the stat panel: its eight stats in two columns of four
const STAT_ROWS := 4

var arena: Node
var pick_open := false
var pick_options: Array = []
var pick_choice := ""
var pick_left := 0.0
var pick_total := 1.0
var pick_round := 1
var pick_cooldown := {}           # gun -> rounds it still waits (RoundRules.cooldowns): greyed, not pickable
var pick_strip: Array = []        # per round of the match: true when this player picks its gun (ROUNDS strip)
var pick_watch := ""              # the picker's name while this side only watches the pick (read-only)
var pick_last := 0                # the match's last round (0: no pairs, the target dummy)
var board_open := false
var avoid: Array[Rect2] = []      # screen rects the scoreboard keeps clear of (set by the HUD)
var _pick_cb := Callable()
var _pick_done := true
var _anim := 0.0
var _rows: Array = []
var _rows_t := 0.0
var _flash := ""
var _flash_t := 0.0
var _stats_id := "-"              # the gun the stat panel's texts below were made for (made once per choice)
var _stats: Dictionary = {}       # Weapons.stat_bars of the choice
var _stat_vals: Array = []        # per STATS entry: the number shown at the bar's end ("" for MAGAZINE)
var _mag_parts: Array = []        # the magazine as coloured parts: "30", or "5" -> "7"
var _chips: Array = []            # [name, effect] per attachment of the choice


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS


# ---------------------------------------------------------------- weapon pick

## `watch`: the picker's name when this side only watches (read-only: no choice, no callback);
## `last`: the match's last round, for the header's pair of rounds (0: just "PICK YOUR WEAPON").
func open_pick(options: Array, preselect: String, seconds: float, on_pick: Callable, round_index := 1,
		cooldown := {}, strip := [], watch := "", last := 0) -> void:
	pick_options = options.duplicate()
	if pick_options.is_empty():
		pick_options = [Weapons.DEFAULT_PICK]
	pick_cooldown = cooldown.duplicate()
	pick_strip = strip.duplicate()
	pick_watch = watch
	pick_last = last
	pick_choice = preselect if pick_options.has(preselect) and not pick_cooldown.has(preselect) else String(pick_options[0])
	if pick_cooldown.has(pick_choice):
		for o: String in pick_options:
			if not pick_cooldown.has(o):
				pick_choice = o
				break
	if watch != "":
		pick_choice = ""                 # (the other side chooses: nothing is marked here)
	pick_total = maxf(seconds, 0.1)
	pick_left = pick_total
	pick_round = round_index
	_pick_cb = Callable() if watch != "" else on_pick
	_pick_done = watch != ""
	pick_open = true
	board_open = false
	_anim = 0.0
	visible = true


## Closes the panel without a callback (the arena picked for the player, or the pick watched
## arrived).
func close_pick() -> void:
	_pick_done = true
	_pick_cb = Callable()
	pick_open = false
	pick_watch = ""
	visible = board_open


## The panel is open read-only: the other side picks (see open_pick's `watch`).
func watching() -> bool:
	return pick_open and pick_watch != ""


## The header as text parts [[text, colour], ...]: the picker "PICK FOR ROUNDS 1-2" (a pair cut
## short by the match's last round "PICK FOR ROUND 9"), the side that waits "WAITING FOR <NAME> TO
## PICK FOR ROUNDS 3-4", DUO / SQUAD (`own`: every fighter picks for its round) "PICK YOUR WEAPON
## FOR ROUND n", the target dummy (`last` 0) "PICK YOUR WEAPON".
static func pick_header(r: int, last: int, watch := "", own := false) -> Array:
	var white := Color(1, 1, 1)
	if own:
		return [["PICK YOUR WEAPON FOR ", white], ["ROUND %d" % r, HudDraw.YELLOW]]
	if last <= 0:
		return [["PICK YOUR WEAPON", white]]
	var span := RoundRules.pick_span(r, last)
	if watch != "":
		return [["WAITING FOR ", white], [watch.to_upper(), Color(1.0, 0.72, 0.52)], [" TO PICK FOR ", white], [span, HudDraw.YELLOW]]
	return [["PICK FOR ", white], [span, HudDraw.YELLOW]]


## Confirms the current choice: calls on_pick once and closes.
func finish_pick() -> void:
	if _pick_done:
		return
	_pick_done = true
	pick_open = false
	visible = board_open
	var cb := _pick_cb
	_pick_cb = Callable()
	Audio.play("ui_click", -4.0)
	if cb.is_valid():
		cb.call(pick_choice)


func select(id: String) -> void:
	if pick_options.has(id) and not pick_cooldown.has(id):
		pick_choice = id


# ---------------------------------------------------------------- scoreboard

func open_board() -> void:
	if pick_open:
		return
	board_open = true
	_rows_t = 0.0
	_anim = 0.0
	visible = true
	Audio.play("ui_select", -8.0)


func close_board() -> void:
	board_open = false
	visible = pick_open


## The seconds the pick's ring shows: the prep clock's (arena.prep_left, what the top clock reads,
## rounded the same way) while the arena is in its prep, else the panel's own pick_left.
func ring_seconds() -> float:
	if arena != null and int(arena.get("phase")) == 0:
		var pl: Variant = arena.get("prep_left")
		if pl is float or pl is int:
			return minf(float(pl), pick_total)
	return pick_left


## delta: game time (the pick timer follows the prep clock); real: unscaled time for animation.
func tick(delta: float, real: float) -> void:
	_anim += real
	_flash_t -= real
	if pick_open and not _pick_done:
		pick_left -= delta
		if pick_left <= 0.0:
			pick_left = 0.0
			finish_pick()
	elif watching():
		pick_left = maxf(pick_left - delta, 0.0)      # (the ring runs; the picker's phone picks)
	if board_open and arena != null:
		_rows_t -= real
		if _rows_t <= 0.0:
			_rows_t = 0.25
			_rows = arena.call("scoreboard_rows")
	if visible:
		queue_redraw()


# ---------------------------------------------------------------- geometry

func _u() -> float:
	return HudLayout.unit(size)


func pick_rect() -> Rect2:
	var u := _u()
	var x0 := 0.025 * u
	var w := minf(1.42 * u, size.x - x0 - 0.56 * u)
	var rows := maxi(1, ceili(pick_options.size() / float(COLS)))
	var h := u * (0.08 + 0.06 + rows * CARD_H + (rows - 1) * 0.018 + 0.1) + strip_h() + stats_h() \
		+ u * (0.016 if stats_h() > 0.0 else 0.03)
	var y0 := clampf((size.y - h) * 0.5 - 0.03 * size.y, 0.105 * size.y, maxf(size.y - h - 4.0, 0.105 * size.y))
	return Rect2(x0, y0, w, h)


## Height of the ROUNDS strip (0 without one: DUO / SQUAD, the target dummy).
func strip_h() -> float:
	return 0.07 * _u() if not pick_strip.is_empty() else 0.0


## Height of the stat panel with the gap over it (0 while only watching: no gun is chosen here).
func stats_h() -> float:
	return (0.022 + STAT_ROWS * STAT_ROW) * _u() if not watching() else 0.0


## The chosen gun's stat panel, under the cards: two columns of STAT_ROWS rows (Weapons.STATS in
## order, DAMAGE .. RELOAD SPEED on the left, MAGAZINE .. ARMOR PENETRATION on the right).
func stats_rect() -> Rect2:
	var u := _u()
	var r := pick_rect()
	var rows := maxi(1, ceili(pick_options.size() / float(COLS)))
	var top := r.position.y + 0.14 * u + strip_h() + (rows * CARD_H + (rows - 1) * 0.018 + 0.022) * u
	return Rect2(Vector2(r.position.x + 0.03 * u, top), Vector2(r.size.x - 0.06 * u, STAT_ROWS * STAT_ROW * u))


## Stat `i` of Weapons.STATS: its row (label, bar and number) in the stat panel.
func stat_rect(i: int) -> Rect2:
	var sr := stats_rect()
	var gap := 0.04 * _u()
	var cw := (sr.size.x - gap) * 0.5
	var rh := sr.size.y / STAT_ROWS
	return Rect2(Vector2(sr.position.x + (i / STAT_ROWS) * (cw + gap), sr.position.y + (i % STAT_ROWS) * rh), Vector2(cw, rh))


## Centre of the ROUNDS strip's disc for round `r` (1-based).
func strip_disc(r: int) -> Vector2:
	var u := _u()
	var pr := pick_rect()
	return Vector2(pr.position.x + 0.2 * u + (r - 1) * 0.06 * u, pr.position.y + 0.08 * u + strip_h() * 0.5)


func _card_size() -> Vector2:
	var u := _u()
	var r := pick_rect()
	var gap := 0.018 * u
	return Vector2((r.size.x - 0.05 * u - gap * (COLS - 1)) / COLS, CARD_H * u)


func card_rect(i: int) -> Rect2:
	var u := _u()
	var r := pick_rect()
	var cs := _card_size()
	var gap := 0.018 * u
	var top := r.position.y + 0.14 * u + strip_h()
	return Rect2(Vector2(r.position.x + 0.025 * u + (i % COLS) * (cs.x + gap), top + (i / COLS) * (cs.y + gap)), cs)


func select_rect() -> Rect2:
	var u := _u()
	var r := pick_rect()
	var bs := Vector2(0.26 * u, 0.072 * u)
	return Rect2(Vector2(r.end.x - 0.025 * u - bs.x, r.end.y - 0.024 * u - bs.y), bs)


func pick_close_rect() -> Rect2:
	var u := _u()
	var r := pick_rect()
	var c := Vector2(r.end.x - 0.045 * u, r.position.y + 0.042 * u)
	return Rect2(c - Vector2(0.032, 0.032) * u, Vector2(0.064, 0.064) * u)


## A team arena's board (grouped by team).
func team_board() -> bool:
	return HudTeam.wanted(arena)


## Row height of the board, in HUD units.
func board_row_h() -> float:
	if not team_board():
		return 0.085
	return 0.056 if _rows.size() > 4 else 0.07


func board_rect() -> Rect2:
	var u := _u()
	var h := (0.155 + maxi(_rows.size(), 2) * board_row_h() + (0.09 if team_board() else 0.0) + 0.085) * u
	var y0 := 0.17 * size.y
	var lo := 0.05 * u
	var hi := size.x - 0.05 * u
	for r: Rect2 in avoid:
		if r.end.y <= y0 or r.position.y >= y0 + h:
			continue
		if r.get_center().x < size.x * 0.5:
			lo = maxf(lo, r.end.x + 0.02 * u)
		else:
			hi = minf(hi, r.position.x - 0.02 * u)
	var w := clampf(hi - lo, 0.8 * u, 1.34 * u)
	var x := clampf((size.x - w) * 0.5, lo, maxf(hi - w, lo))
	return Rect2(Vector2(x, y0), Vector2(w, h))


func board_close_rect() -> Rect2:
	var u := _u()
	var r := board_rect()
	var c := Vector2(r.end.x - 0.045 * u, r.position.y + 0.045 * u)
	return Rect2(c - Vector2(0.034, 0.034) * u, Vector2(0.068, 0.068) * u)


# ---------------------------------------------------------------- input

func tap(pos: Vector2) -> bool:
	if watching():
		if pick_close_rect().grow(6).has_point(pos):
			close_pick()                     # (the prep line under PREPARE still says who picks)
			Audio.play("ui_back", -6.0)
			return true
		return pick_rect().has_point(pos)    # read-only: no card, no SELECT
	if pick_open:
		if pick_rect().has_point(pos):
			if select_rect().grow(4).has_point(pos) or pick_close_rect().grow(6).has_point(pos):
				_flash = "select"
				_flash_t = 0.15
				finish_pick()
				return true
			for i in pick_options.size():
				if card_rect(i).has_point(pos):
					if pick_cooldown.has(String(pick_options[i])):
						return true                  # resting: not pickable this time
					if pick_choice != String(pick_options[i]):
						Audio.play("ui_select", -6.0)
					pick_choice = String(pick_options[i])
					_flash = "card%d" % i
					_flash_t = 0.15
					return true
			return true
	if board_open:
		if board_close_rect().grow(8).has_point(pos):
			close_board()
			Audio.play("ui_back", -6.0)
			return true
		if board_rect().has_point(pos):
			return true
	return false


# ---------------------------------------------------------------- drawing

func _draw() -> void:
	if pick_open:
		_draw_pick()
	elif board_open:
		_draw_board()


func _draw_pick() -> void:
	var u := _u()
	var a := clampf(_anim / 0.18, 0.0, 1.0)
	var slide := (1.0 - a) * -0.06 * u
	draw_set_transform(Vector2(slide, 0))
	var r := pick_rect()
	draw_rect(r, Color(HudDraw.PANEL_BG, HudDraw.PANEL_BG.a * a))
	HudDraw.vband(self, Rect2(r.position, Vector2(r.size.x, 0.08 * u)), Color(1, 1, 1, 0.07 * a), Color(1, 1, 1, 0.02 * a))
	draw_line(Vector2(r.position.x, r.position.y + 0.08 * u), Vector2(r.end.x, r.position.y + 0.08 * u), Color(1, 1, 1, 0.1 * a), 1.0)
	HudDraw.corner_brackets(self, r.grow(-4), 0.035 * u, Color(1, 1, 1, 0.4 * a), 2.0)
	# Header: "PICK FOR ROUNDS 1-2" (waiting: "WAITING FOR <NAME> TO PICK FOR ...") with the
	# rounds in yellow, smaller when a long name would reach the X.
	var xr := pick_close_rect()
	var head := pick_header(pick_round, pick_last, pick_watch, arena is TeamArena)
	var hfs := int(0.038 * u)
	var room := (xr.position.x - r.get_center().x) * 2.0 - 0.04 * u
	var hw := HudDraw.parts_width(head, hfs)
	if hw > room:
		hfs = maxi(10, int(hfs * room / hw))
	HudDraw.text_parts(self, head, Vector2(r.get_center().x, r.position.y + 0.042 * u), hfs, 1, 0, "bold", a)
	HudDraw.close_button(self, xr.get_center(), xr.size.x * 0.5, a)
	if not pick_strip.is_empty():
		_draw_strip(a, u)
	# "| WEAPON" label.
	var ly := r.position.y + 0.11 * u + strip_h()
	draw_rect(Rect2(Vector2(r.position.x + 0.025 * u, ly - 0.014 * u), Vector2(0.007 * u, 0.028 * u)), Color(HudDraw.YELLOW, a))
	var lw := HudDraw.text(self, "WEAPON", Vector2(r.position.x + 0.045 * u, ly), int(0.03 * u), Color(1, 1, 1, a), 0, 0, "bold")
	# (DUO / SQUAD: every fighter picks its own gun, TeamArena; a 1 vs 1: both use the one picked)
	var own := arena is TeamArena
	HudDraw.text_parts(self, [["EVERY FIGHTER PICKS " if own else "BOTH FIGHTERS USE THE ", Color(0.72, 0.76, 0.82)],
		["THEIR OWN WEAPON" if own else "SELECTED WEAPON", HudDraw.YELLOW]],
		Vector2(r.position.x + 0.07 * u + lw, ly), int(0.021 * u), 0, 0, "semi", a)
	for i in pick_options.size():
		_draw_card(i, a, u)
	# Footer: the choice's numbers, countdown, SELECT.
	var sr := select_rect()
	var fy := sr.get_center().y
	var fx := r.position.x + 0.03 * u
	var watch := pick_watch != ""
	if watch:
		var wl := "%s PICKS THE GUN FOR BOTH FIGHTERS" % pick_watch.to_upper()
		HudDraw.text(self, wl, Vector2(fx, fy), _fit(wl, 0.024 * u, sr.position.x - 0.11 * u - fx, "semi"),
			Color(0.72, 0.76, 0.82, a), 0, 0, "semi")
	else:
		_draw_details(Vector2(fx, fy), sr.position.x - 0.11 * u - fx, a, u)
	var cc := Vector2(sr.position.x - 0.06 * u, fy)
	var cr := 0.03 * u
	HudDraw.disk(self, cc, cr, Color(0, 0, 0, 0.5 * a))
	HudDraw.ring(self, cc, cr, Color(1, 1, 1, 0.18 * a), 3.0)
	var shown := ring_seconds()
	var urgent := shown <= 3.0
	HudDraw.ring(self, cc, cr, Color(HudDraw.RED if urgent else HudDraw.YELLOW, a), 3.0, clampf(shown / pick_total, 0.0, 1.0))
	HudDraw.text(self, str(maxi(ceili(shown - 0.001), 0)), cc, int(0.034 * u), Color(HudDraw.RED if urgent else Color.WHITE, a), 1, 0, "number")
	var pressed := _flash == "select" and _flash_t > 0.0
	var bc := HudDraw.YELLOW.darkened(0.15) if pressed else HudDraw.YELLOW
	if watch:
		bc = Color(0.36, 0.37, 0.4)          # dimmed: the other side selects
	draw_rect(sr, Color(bc, a))            # (flat, like the reference's SELECT: no gloss)
	HudDraw.text(self, "SELECT", sr.get_center(), int(0.036 * u), Color(0.62, 0.63, 0.66, a) if watch else Color(0.1, 0.07, 0.02, a), 1, 0, "bold")
	draw_set_transform(Vector2.ZERO)


func _draw_card(i: int, a: float, u: float) -> void:
	var id := String(pick_options[i])
	var def: Dictionary = Weapons.DEFS.get(id, Weapons.DEFS[Weapons.DEFAULT_PICK])
	var r := card_rect(i)
	var sel := id == pick_choice
	var flash := _flash == "card%d" % i and _flash_t > 0.0
	draw_rect(r, Color(HudDraw.CARD_BG, HudDraw.CARD_BG.a * a))
	if sel or flash:
		HudDraw.vband(self, r, Color(1, 0.85, 0.3, 0.1 * a), Color(1, 0.85, 0.3, 0.02 * a))
	HudDraw.vband(self, Rect2(r.position, Vector2(r.size.x, 0.075 * u)), Color(1, 1, 1, 0.06 * a), Color(1, 1, 1, 0.0))
	HudDraw.corner_brackets(self, r.grow(-3), 0.02 * u, Color(1, 1, 1, (0.5 if sel else 0.28) * a), 1.5)
	var tc := Color(1, 1, 1, (1.0 if sel else 0.82) * a)
	var room := r.size.x - 0.032 * u - (0.04 * u if sel else 0.0)     # the tick sits top right
	HudDraw.text(self, String(def.name), r.position + Vector2(0.016 * u, 0.03 * u), _fit(String(def.name), 0.03 * u, room, "bold"),
		tc, 0, 0, "bold")
	var cls := String(CLASS_NAMES.get(String(def["class"]), String(def["class"])))
	HudDraw.text(self, cls, r.position + Vector2(0.016 * u, 0.062 * u), _fit(cls, 0.021 * u, r.size.x - 0.032 * u, "semi"),
		Color(0.72, 0.76, 0.82, a), 0, 0, "semi")
	var gun_box := Vector2(r.size.x * 0.8, r.size.y * 0.42)
	HudDraw.icon(self, HudDraw.weapon_tex(def), Vector2(r.get_center().x, r.position.y + r.size.y * 0.69), gun_box,
		Color(1, 1, 1, (0.97 if sel else 0.62) * a))
	if pick_cooldown.has(id):
		_draw_resting(r, int(pick_cooldown[id]), a, u)
	if sel:
		draw_rect(r, Color(HudDraw.YELLOW, a), false, maxf(2.0, 0.004 * u))
		var tcen := Vector2(r.end.x - 0.024 * u, r.position.y + 0.024 * u)
		HudDraw.disk(self, tcen, 0.017 * u, Color(HudDraw.YELLOW, a))
		HudDraw.icon(self, HudDraw.tex("v_tick"), tcen, Vector2(0.022, 0.022) * u, Color(0.1, 0.07, 0.02, a))


## A gun on cooldown: the card dimmed, our clock glyph (a ring with two hands) and "n ROUNDS".
func _draw_resting(r: Rect2, n: int, a: float, u: float) -> void:
	draw_rect(r, Color(0.02, 0.03, 0.04, 0.62 * a))
	var c := r.get_center() + Vector2(0, -0.01 * u)
	var cr := 0.026 * u
	HudDraw.disk(self, c, cr, Color(0, 0, 0, 0.55 * a))
	HudDraw.ring(self, c, cr, Color(0.86, 0.88, 0.92, a), maxf(2.0, 0.005 * u))
	var w := maxf(2.0, 0.004 * u)
	draw_line(c, c + Vector2(0, -cr * 0.62), Color(0.86, 0.88, 0.92, a), w)
	draw_line(c, c + Vector2(cr * 0.5, cr * 0.18), Color(0.86, 0.88, 0.92, a), w)
	HudDraw.text(self, "%d Round%s" % [n, "" if n == 1 else "s"], Vector2(c.x, c.y + cr + 0.026 * u), int(0.026 * u),
		Color(0.86, 0.88, 0.92, a), 1, 2, "semi")


## The ROUNDS strip: "ROUNDS", a numbered disc per round of the match (blue: this player picks its
## gun, orange: the other one does; the pair being picked ringed in yellow), and what a pick means.
func _draw_strip(a: float, u: float) -> void:
	var pr := pick_rect()
	var cy := pr.position.y + 0.08 * u + strip_h() * 0.5
	# (a darker bar holds the strip; a yellow mark and "Rounds" at its left end, like the reference's)
	var bar := Rect2(pr.position.x + 0.012 * u, cy - strip_h() * 0.42, pr.size.x - 0.024 * u, strip_h() * 0.84)
	draw_rect(bar, Color(0, 0, 0, 0.42 * a))
	draw_rect(Rect2(bar.position.x + 0.008 * u, cy - 0.013 * u, 0.004 * u, 0.026 * u), Color(HudDraw.YELLOW, a))
	HudDraw.text(self, "Rounds", Vector2(pr.position.x + 0.034 * u, cy), int(0.027 * u), Color(1, 1, 1, 0.92 * a), 0, 0, "semi")
	var dr := 0.022 * u
	var first := pick_round - (pick_round - 1) % RoundRules.PICK_ROUNDS
	for i in pick_strip.size():
		var rr := i + 1
		var c := strip_disc(rr)
		var col: Color = HudDraw.BLUE if bool(pick_strip[i]) else HudDraw.ORANGE
		if rr < first:
			col = col.darkened(0.45)
		HudDraw.disk(self, c, dr, Color(col, a))
		if rr == first or rr == first + 1:
			HudDraw.ring(self, c, dr + 0.006 * u, Color(HudDraw.YELLOW, a), maxf(2.0, 0.004 * u))
		HudDraw.text(self, str(rr), c, int(0.024 * u), Color(1, 1, 1, a), 1, 0, "number")
	var nx := strip_disc(pick_strip.size()).x + 0.05 * u
	var note := "THE GUN %s RESTS FOR THE %d ROUNDS AFTER" % ["PICKED" if pick_watch != "" else "YOU PICK", RoundRules.COOLDOWN_ROUNDS]
	HudDraw.text(self, note, Vector2(nx, cy), _fit(note, 0.02 * u, pr.end.x - nx - 0.03 * u, "semi"),
		Color(0.72, 0.76, 0.82, a), 0, 0, "semi")


## Font size for `t`: `px` px, smaller when the text would be wider than `room`.
func _fit(t: String, px: float, room: float, kind: String) -> int:
	var w := HudDraw.text_width(t, int(px), kind)
	return maxi(9, int(px * minf(1.0, room / maxf(w, 1.0))))


## The chosen gun's stat panel (stats_rect) and, on the footer's line left of the countdown
## (`at`, `width`), its attachments: the eight stats of Weapons.STATS in two columns, each its
## label, a bar on the one scale every gun shares (0-100, Weapons.stat_bars: a longer bar is
## always better) and its number, the MAGAZINE as its rounds ("5 -> 7" with the MAGAZINE); then
## a chip per attachment with what it does (Weapons.attach_effect), all at one size that fits.
## The texts are made once per choice (_stats_for), never per frame.
func _draw_details(at: Vector2, width: float, a: float, u: float) -> void:
	_stats_for(pick_choice)
	var sr := stats_rect()
	var line_y := sr.position.y - 0.011 * u
	draw_line(Vector2(sr.position.x, line_y), Vector2(sr.end.x, line_y), Color(1, 1, 1, 0.08 * a), 1.0)
	var label_w := 0.2 * u
	var num_w := 0.05 * u
	var bh := maxf(0.009 * u, 3.0)
	var grey := Color(0.72, 0.76, 0.82, a)
	for i in Weapons.STATS.size():
		var key: String = Weapons.STATS[i]
		var row := stat_rect(i)
		var cy := row.get_center().y
		HudDraw.text(self, key, Vector2(row.position.x, cy), _fit(key, 0.019 * u, label_w - 0.012 * u, "semi"), grey, 0, 0, "semi")
		var bx := row.position.x + label_w
		if key == "MAGAZINE":
			HudDraw.text_parts(self, _mag_parts, Vector2(bx, cy), int(0.022 * u), 0, 0, "bold", a)
			continue
		var bw := maxf(row.size.x - label_w - num_w, 0.04 * u)
		draw_rect(Rect2(bx, cy - bh * 0.5, bw, bh), Color(1, 1, 1, 0.14 * a))
		draw_rect(Rect2(bx, cy - bh * 0.5, bw * clampf(float(_stats[key]) / 100.0, 0.0, 1.0), bh), Color(HudDraw.YELLOW, 0.95 * a))
		HudDraw.text(self, String(_stat_vals[i]), Vector2(row.end.x, cy), int(0.021 * u), Color(1, 1, 1, 0.92 * a), 2, 0, "number")
	if _chips.is_empty():
		HudDraw.text(self, "NO ATTACHMENTS", Vector2(at.x, at.y), int(0.019 * u), grey, 0, 0, "semi")
		return
	var cfs := chip_size(width, u)
	var k := cfs / (0.019 * u)
	var pad := 0.014 * u
	var gap := 0.01 * u
	var sep := 0.012 * u
	var ch := 0.044 * u
	var x := at.x
	for c: Array in _chips:
		var nw := HudDraw.text_width(String(c[0]), cfs, "bold")
		var ew := HudDraw.text_width(String(c[1]), cfs, "semi")
		var box := Rect2(x, at.y - ch * 0.5, nw + ew + (pad * 2.0 + sep) * k, ch)
		draw_rect(box, Color(1, 1, 1, 0.07 * a))
		draw_rect(Rect2(box.position, Vector2(maxf(2.0, 0.004 * u), ch)), Color(HudDraw.YELLOW, 0.9 * a))
		HudDraw.text(self, String(c[0]), Vector2(x + pad * k, at.y), cfs, Color(1, 1, 1, a), 0, 0, "bold")
		HudDraw.text(self, String(c[1]), Vector2(x + pad * k + nw + sep * k, at.y), cfs, grey, 0, 0, "semi")
		x = box.end.x + gap


## The chips' font size (px): 0.019 u, smaller when the choice's chips would be wider than `width`.
func chip_size(width: float, u: float) -> int:
	var fs := 0.019 * u
	var total := 0.01 * u * maxi(_chips.size() - 1, 0)
	for c: Array in _chips:
		total += HudDraw.text_width(String(c[0]), int(fs), "bold") + HudDraw.text_width(String(c[1]), int(fs), "semi") + 0.04 * u
	return maxi(9, int(fs * minf(1.0, width / maxf(total, 1.0))))


## The stat panel's numbers and texts for gun `id`, made when the choice changes.
func _stats_for(id: String) -> void:
	if id == _stats_id:
		return
	_stats_id = id
	_stats = Weapons.stat_bars(id)
	_stat_vals = []
	for key: String in Weapons.STATS:
		_stat_vals.append("" if key == "MAGAZINE" else str(roundi(float(_stats[key]))))
	var mag := Weapons.magazine_text(id)
	var arrow := mag.find(" -> ")
	var grey := Color(0.72, 0.76, 0.82)
	_mag_parts = [[mag, Color.WHITE]] if arrow < 0 else [[mag.left(arrow), grey], ["  ->  ", grey], [mag.substr(arrow + 4), HudDraw.YELLOW]]
	_chips = []
	var def: Dictionary = Weapons.DEFS.get(id, Weapons.DEFS[Weapons.DEFAULT_PICK])
	for att: String in def.get("attach", []):
		_chips.append([att, Weapons.attach_effect(att, id)])


func _draw_board() -> void:
	var u := _u()
	var a := clampf(_anim / 0.15, 0.0, 1.0)
	var r := board_rect()
	draw_rect(r, Color(HudDraw.PANEL_BG, HudDraw.PANEL_BG.a * a))
	HudDraw.vband(self, Rect2(r.position, Vector2(r.size.x, 0.09 * u)), Color(1, 1, 1, 0.08 * a), Color(1, 1, 1, 0.02 * a))
	HudDraw.corner_brackets(self, r.grow(-4), 0.035 * u, Color(1, 1, 1, 0.4 * a), 2.0)
	var mode := Game.mode_name()
	var map_name := "CARGO CAGE"
	var round_i := 1
	var goal := 1
	if arena != null:
		if arena.get("mode_name") != null:
			mode = String(arena.get("mode_name"))
		map_name = String(arena.get("map_name"))
		round_i = int(arena.get("round_index"))
		goal = int(arena.get("rounds_to_win"))
	# Header: title on the left, round / objective on the right; on a narrow board the mode
	# name goes first, then the title shrinks, so the two never run into each other.
	var hy := r.position.y + 0.045 * u
	draw_rect(Rect2(Vector2(r.position.x + 0.03 * u, hy - 0.016 * u), Vector2(0.007 * u, 0.032 * u)), Color(HudDraw.YELLOW, a))
	var rfs := int(0.026 * u)
	var right_parts := [["ROUND %d   ·   OBJECTIVE " % round_i, Color(1, 1, 1, 0.85)], [str(goal), HudDraw.YELLOW]]
	var right_w := HudDraw.parts_width(right_parts, rfs, "semi")
	var right_x := r.end.x - 0.1 * u
	var title_x := r.position.x + 0.05 * u
	var room := right_x - right_w - 0.03 * u - title_x
	var tfs := int(0.032 * u)
	var title := [["SCOREBOARD   ", Color(1, 1, 1)], [mode + "  ·  " + map_name, Color(0.72, 0.76, 0.82)]]
	if HudDraw.parts_width(title, tfs, "bold") > room:
		title = [["SCOREBOARD   ", Color(1, 1, 1)], [map_name, Color(0.72, 0.76, 0.82)]]
	var tw := HudDraw.parts_width(title, tfs, "bold")
	if tw > room:
		tfs = maxi(10, int(tfs * room / tw))
	HudDraw.text_parts(self, title, Vector2(title_x, hy), tfs, 0, 0, "bold", a)
	HudDraw.text_parts(self, right_parts, Vector2(right_x, hy), rfs, 2, 0, "semi", a)
	var xr := board_close_rect()
	HudDraw.close_button(self, xr.get_center(), xr.size.x * 0.5, a)
	if team_board():
		_draw_team_rows(r, u, a)
		return
	# Columns (header and value fonts fit the column width).
	var cols := ["ROUNDS", "KILLS", "DAMAGE", "HEADSHOTS", "ACCURACY", "HP"]
	var name_w := r.size.x * 0.33
	var col_w := (r.size.x - name_w - 0.06 * u) / cols.size()
	var hfs := int(0.022 * u)
	var widest := 0.0
	for c in cols:
		widest = maxf(widest, HudDraw.text_width(String(c), hfs, "semi"))
	if widest > col_w * 0.92:
		hfs = maxi(8, int(hfs * col_w * 0.92 / widest))
	var vfs := mini(int(0.032 * u), int(col_w * 0.92 / maxf(HudDraw.text_width("100%", 100, "number") / 100.0, 0.01)))
	var x0 := r.position.x + 0.03 * u
	var hy2 := r.position.y + 0.125 * u
	HudDraw.text(self, "PLAYER", Vector2(x0 + 0.03 * u, hy2), hfs, Color(0.7, 0.74, 0.8, a), 0, 0, "semi")
	for c in cols.size():
		HudDraw.text(self, String(cols[c]), Vector2(x0 + name_w + col_w * (c + 0.5), hy2), hfs, Color(0.7, 0.74, 0.8, a), 1, 0, "semi")
	var row_h := 0.085 * u
	var y := r.position.y + 0.155 * u
	var rows := _rows
	if rows.is_empty():
		rows = [{"name": "YOU", "me": true, "alive": true, "hp": 200, "kills": 0, "damage": 0, "headshots": 0, "accuracy": 0, "rounds": 0},
			{"name": "BOT", "me": false, "alive": true, "hp": 200, "kills": 0, "damage": 0, "headshots": 0, "accuracy": 0, "rounds": 0}]
	for row: Dictionary in rows:
		var me := bool(row.get("me", false))
		var team := HudDraw.BLUE if me else HudDraw.ORANGE
		var rr := Rect2(Vector2(x0, y), Vector2(r.size.x - 0.06 * u, row_h - 0.012 * u))
		HudDraw.band(self, rr, Color(team, 0.3 * a), Color(team, 0.06 * a))
		draw_rect(Rect2(rr.position, Vector2(0.008 * u, rr.size.y)), Color(team, a))
		var cy := rr.get_center().y
		var nfs := int(0.032 * u)
		var nm := String(row.get("name", "?"))
		var nw0 := HudDraw.text_width(nm, nfs, "bold")
		if nw0 > name_w - 0.07 * u:
			nfs = maxi(10, int(nfs * (name_w - 0.07 * u) / nw0))
		var nw := HudDraw.text(self, nm, Vector2(x0 + 0.03 * u, cy), nfs, Color(1, 1, 1, a), 0, 0, "bold")
		if not bool(row.get("alive", true)):
			var tag_x := x0 + 0.045 * u + nw
			if tag_x + HudDraw.text_width("ELIMINATED", int(0.02 * u), "bold") < x0 + name_w - 0.01 * u:
				HudDraw.text(self, "ELIMINATED", Vector2(tag_x, cy), int(0.02 * u), Color(1, 0.4, 0.35, a), 0, 0, "bold")
			else:
				HudDraw.icon(self, HudDraw.tex("v_skull"), Vector2(tag_x + 0.012 * u, cy), Vector2(0.026, 0.026) * u, Color(1, 0.4, 0.35, a))
		var vals := [str(row.get("rounds", 0)), str(row.get("kills", 0)), str(row.get("damage", 0)), str(row.get("headshots", 0)),
			"%d%%" % int(row.get("accuracy", 0)), str(row.get("hp", 0))]
		for c in vals.size():
			var vc := Color(1, 1, 1, a)
			if c == 0:
				vc = Color(team.lightened(0.35), a)
			HudDraw.text(self, String(vals[c]), Vector2(x0 + name_w + col_w * (c + 0.5), cy - (0.008 * u if c == 5 else 0.0)), vfs, vc, 1, 0, "number")
		# HP mini bar under the number.
		var hpf := clampf(float(row.get("hp", 0)) / float(row.get("hp_max", Fighter.MAX_HP)), 0.0, 1.0)
		var bw := col_w * 0.6
		var bx := x0 + name_w + col_w * 5.5 - bw * 0.5
		draw_rect(Rect2(bx, cy + 0.016 * u, bw, 0.006 * u), Color(0, 0, 0, 0.5 * a))
		draw_rect(Rect2(bx, cy + 0.016 * u, bw * hpf, 0.006 * u), Color(HudDraw.HP_WHITE, a))
		y += row_h
	HudDraw.text(self, "TAP THE SCORE BAR TO OPEN / CLOSE", Vector2(r.get_center().x, r.end.y - 0.03 * u),
		int(0.019 * u), Color(1, 1, 1, 0.45 * a), 1, 0, "semi")


## The team rows (scoreboard_rows with "team", "ally", "status", "knocks", "revives", "bot"): my team
## first under a blue band, then the other under an orange one.
func _draw_team_rows(r: Rect2, u: float, a: float) -> void:
	var cols := ["STATUS", "KILLS", "KNOCKS", "REVIVES", "DAMAGE", "HP"]
	var name_w := r.size.x * 0.3
	var x0 := r.position.x + 0.03 * u
	var col_w := (r.size.x - name_w - 0.06 * u) / cols.size()
	var hfs := int(0.02 * u)
	var widest := 0.0
	for c in cols:
		widest = maxf(widest, HudDraw.text_width(String(c), hfs, "semi"))
	if widest > col_w * 0.92:
		hfs = maxi(8, int(hfs * col_w * 0.92 / widest))
	var hy2 := r.position.y + 0.115 * u
	HudDraw.text(self, "PLAYER", Vector2(x0 + 0.03 * u, hy2), hfs, Color(0.7, 0.74, 0.8, a), 0, 0, "semi")
	for c in cols.size():
		HudDraw.text(self, String(cols[c]), Vector2(x0 + name_w + col_w * (c + 0.5), hy2), hfs, Color(0.7, 0.74, 0.8, a), 1, 0, "semi")
	var rh := board_row_h() * u
	var y := r.position.y + 0.145 * u
	var score: Dictionary = arena.get("score") if arena != null and arena.get("score") is Dictionary else {}
	var vfs := mini(int(0.028 * u), int(col_w * 0.9 / maxf(HudDraw.text_width("100", 100, "number") / 100.0, 0.01)))
	for side in 2:
		var mine := side == 0
		var col := HudDraw.BLUE if mine else HudDraw.ORANGE
		var band := Rect2(Vector2(x0, y), Vector2(r.size.x - 0.06 * u, 0.04 * u))
		HudDraw.band(self, band, Color(col, 0.75 * a), Color(col, 0.1 * a))
		HudDraw.text(self, "BLUE TEAM" if mine else "ORANGE TEAM", Vector2(x0 + 0.02 * u, band.get_center().y), int(0.024 * u), Color(1, 1, 1, a), 0, 0, "bold")
		var won := int(score.get("player" if mine else "bot", 0))
		HudDraw.text(self, "ROUNDS %d" % won, Vector2(band.end.x - 0.02 * u, band.get_center().y), int(0.022 * u), Color(1, 1, 1, 0.9 * a), 2, 0, "bold")
		y += 0.045 * u
		for row: Dictionary in _rows:
			if bool(row.get("ally", bool(row.get("me", false)))) != mine:
				continue
			var rr := Rect2(Vector2(x0, y), Vector2(r.size.x - 0.06 * u, rh - 0.008 * u))
			var st := String(row.get("status", "up" if bool(row.get("alive", true)) else "out"))
			var gone := st == "out" or st == "left"
			HudDraw.band(self, rr, Color(col, (0.12 if gone else 0.26) * a), Color(col, 0.04 * a))
			draw_rect(Rect2(rr.position, Vector2(0.006 * u, rr.size.y)), Color(col, a))
			var cy := rr.get_center().y
			var nm := String(row.get("name", "?")).to_upper()
			var nfs := int(0.028 * u)
			var nw := HudDraw.text_width(nm, nfs, "bold")
			if nw > name_w - 0.05 * u:
				nfs = maxi(9, int(nfs * (name_w - 0.05 * u) / nw))
			var name_col := HudDraw.YELLOW if bool(row.get("me", false)) else Color.WHITE
			HudDraw.text(self, nm, Vector2(x0 + 0.025 * u, cy), nfs, Color(name_col, (0.55 if gone else 1.0) * a), 0, 0, "bold")
			var st_col: Color = {"up": HudDraw.HEAL_GREEN, "knocked": HudTeam.KNOCK_RED, "left": HudTeam.OUT_GREY}.get(st, Color(1, 0.4, 0.35))
			var vals := [st.to_upper(), str(row.get("kills", 0)), str(row.get("knocks", 0)), str(row.get("revives", 0)),
				str(row.get("damage", 0)), str(row.get("hp", 0)) if st == "up" else "-"]
			for c in vals.size():
				var vc := Color(st_col, a) if c == 0 else Color(1, 1, 1, (0.6 if gone else 1.0) * a)
				HudDraw.text(self, String(vals[c]), Vector2(x0 + name_w + col_w * (c + 0.5), cy), int(0.02 * u) if c == 0 else vfs, vc, 1, 0,
					"bold" if c == 0 else "number")
			y += rh
		y += 0.005 * u
	HudDraw.text(self, "TAP THE SCORE BAR TO OPEN / CLOSE", Vector2(r.get_center().x, r.end.y - 0.025 * u),
		int(0.019 * u), Color(1, 1, 1, 0.45 * a), 1, 0, "semi")
