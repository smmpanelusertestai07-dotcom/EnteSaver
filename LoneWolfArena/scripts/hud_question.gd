class_name HudQuestion
extends Control
## A yes / no question in a match, in the reference's convention for a question there: a full-width
## dark BAND across the middle of the screen (UI.draw_dialog_band: near-black, a hazard tab, an
## accent line along its foot, a soft shadow above and below) over the dimmed match, the title in
## white caps with a short yellow bar under it at about 3/8 of the width, the question under it and
## two buttons at the band's lower right: the light grey CANCEL and the yellow yes. Every in-match
## question is this one component: SettingsPanel.ask / _ask builds it whenever the panel is in a
## match (QUIT MATCH, RESET <tab>, ...), the popup box elsewhere.
##
## Node names (tests and callers find them): this layer "Confirm" ("ConfirmClosed" once answered),
## the buttons "ConfirmCancel" and "ConfirmOk"; `column` holds the title, its bar and the question
## "Question" (a caller may add a line under them: PauseMenu's QuitWarning).
## Back (Android): the owner (SettingsPanel) closes the question first; a question with no such
## owner closes itself on back (CANCEL), nothing else.

signal answered(yes: bool)

const BAND_TOP := 0.29           # the band's share of the screen height (the reference's 0.29-0.70)
const BAND_BOTTOM := 0.70
const TEXT_X := 0.375            # the title's left edge, a share of the width (the reference's)
const BUTTON := Vector2(166, 50)

var column: VBoxContainer
var _band: Control
var _done := false


## A question ready to be added over what it asks about (added last: it covers it and takes the
## taps); `answered` tells the answer (CANCEL, back and dismiss() are a no).
static func create(title: String, text: String, ok_text: String) -> HudQuestion:
	var q := HudQuestion.new()
	q._build(title, text, ok_text)
	return q


## Closes the question as CANCEL does (its owner closing it: back, a page change).
func dismiss() -> void:
	_answer(false)


func _build(title: String, text: String, ok_text: String) -> void:
	name = "Confirm"
	UI.full_rect(self)
	mouse_filter = Control.MOUSE_FILTER_STOP
	var shade := ColorRect.new()
	shade.color = Color(0, 0, 0, 0.55)
	UI.full_rect(shade)
	shade.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(shade)
	_band = Control.new()
	_band.name = "Band"
	_band.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_band.anchor_left = 0.0
	_band.anchor_right = 1.0
	_band.anchor_top = BAND_TOP
	_band.anchor_bottom = BAND_BOTTOM
	_band.draw.connect(_draw_band)
	add_child(_band)
	column = VBoxContainer.new()
	column.name = "Column"
	column.add_theme_constant_override("separation", 10)
	column.anchor_left = TEXT_X
	column.anchor_right = 0.94
	column.anchor_top = 0.14
	column.anchor_bottom = 0.7
	column.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_band.add_child(column)
	var t := UI.label(title, 30, UI.TEXT, "heavy")
	t.name = "Title"
	column.add_child(t)
	var bar := ColorRect.new()
	bar.color = UI.ACCENT
	bar.custom_minimum_size = Vector2(42, 4)
	bar.size_flags_horizontal = Control.SIZE_SHRINK_BEGIN
	bar.mouse_filter = Control.MOUSE_FILTER_IGNORE
	column.add_child(bar)
	var l := UI.label(text, 19, Color(0.9, 0.9, 0.9), "semi")
	l.name = "Question"
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.custom_minimum_size = Vector2(380, 0)
	column.add_child(l)
	var row := HBoxContainer.new()
	row.name = "Buttons"
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 34)
	row.anchor_left = 0.4
	row.anchor_right = 0.94
	row.anchor_top = 1.0
	row.anchor_bottom = 1.0
	row.offset_top = -BUTTON.y - 56.0
	row.offset_bottom = -56.0
	_band.add_child(row)
	var no := UI.button("CANCEL", 18, "light", BUTTON)
	no.name = "ConfirmCancel"
	no.pressed.connect(_answer.bind(false))
	row.add_child(no)
	var yes := UI.button(ok_text, 18, "primary", BUTTON)
	yes.name = "ConfirmOk"
	yes.pressed.connect(_answer.bind(true))
	row.add_child(yes)


## The band: UI's dialog band with a soft shadow above and below it (it lifts off the dimmed match).
func _draw_band() -> void:
	var s := _band.size
	var fade := 26.0
	HudDraw.vband(_band, Rect2(0, -fade, s.x, fade), Color(0, 0, 0, 0.0), Color(0, 0, 0, 0.5))
	HudDraw.vband(_band, Rect2(0, s.y, s.x, fade), Color(0, 0, 0, 0.5), Color(0, 0, 0, 0.0))
	UI.draw_dialog_band(_band, s)


func _answer(yes: bool) -> void:
	if _done:
		return
	_done = true
	name = "ConfirmClosed"           # (a question asked right after takes the name "Confirm")
	visible = false
	queue_free()
	answered.emit(yes)


func _notification(what: int) -> void:
	if what == NOTIFICATION_WM_GO_BACK_REQUEST and is_inside_tree() and visible and not _done \
			and not is_queued_for_deletion():
		_answer(false)               # back answers the question with CANCEL, and only that
