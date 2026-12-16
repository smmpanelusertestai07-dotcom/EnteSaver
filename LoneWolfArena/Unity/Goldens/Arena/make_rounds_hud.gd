extends "res://scripts/hud.gd"
## make_rounds.gd's HUD: hud.gd off the tree (no _ready: nothing is drawn), each call the arena makes on it noted in
## order as one line (the name and its arguments, "|" between them: "show_break DEFEAT|0|1|-1|2|CARGO CAGE|"), then
## hud.gd's own where it needs no tree (the result band's state, which result_won() reads; release_all). match_over and
## tips_time are hud.gd's vars: make_rounds.gd reads them after each step. Loaded at run time by make_rounds.gd.

var calls: Array[String] = []


func _note(what: String, args: Array) -> void:
	var parts := PackedStringArray()
	for a: Variant in args:
		parts.append(_text(a))
	calls.append(what + " " + "|".join(parts) if not args.is_empty() else what)


## A float in full (the shortest round trip), a bool as true / false, the rest as str() gives it.
static func _text(a: Variant) -> String:
	if a is float:
		return JSON.stringify(a, "", false, true)
	return str(a)


func reload_layout() -> void:
	_note("reload_layout", [])


func show_center(text: String, seconds: float, color := Color.WHITE, fsize := 96, sub := "") -> void:
	_note("show_center", [text, seconds, fsize, sub])


func show_round_banner(round_index: int, area: String, sub := "") -> void:
	_note("show_round_banner", [round_index, area, sub])


func show_result(title: String, sub := "", delay := RoundRules.BREAK_RESULT_AT) -> void:
	_note("show_result", [title, sub, delay])
	super(title, sub, delay)


func skip_round_banner() -> void:
	_note("skip_round_banner", [])


func show_break(title: String, mine: int, theirs: int, won: int, next_round: int, area: String, sub := "") -> void:
	_note("show_break", [title, mine, theirs, won, next_round, area, sub])
	super(title, mine, theirs, won, next_round, area, sub)


func open_weapon_pick(options: Array, preselect: String, seconds: float, on_pick: Callable, cooldown := {}, strip := []) -> void:
	_note("open_weapon_pick", [preselect, seconds])


func watch_weapon_pick(options: Array, seconds: float, picker: String, cooldown := {}, strip := []) -> void:
	_note("watch_weapon_pick", [seconds, picker])


func close_weapon_pick() -> void:
	_note("close_weapon_pick", [])


func add_kill_feed(killer: String, victim: String, weapon_name: String, weapon_icon: String, headshot: bool, mine: bool, verb := "") -> void:
	_note("add_kill_feed", [killer, victim, weapon_name, verb])


func kill_banner(victim_name: String, headshot: bool) -> void:
	_note("kill_banner", [victim_name, headshot])


func out_banner(victim_name: String, cause: String) -> void:
	_note("out_banner", [victim_name, cause])
	super(victim_name, cause)


func release_all() -> void:
	_note("release_all", [])
	super()
