class_name KeyboardLift
extends CanvasLayer
## Typing on a phone (the autoload "Keyboard"): the on-screen keyboard covers about the lower half
## of a landscape screen and the immersive window is not resized for it, so a field low on a page
## would be typed into blind. While any LineEdit or TextEdit has the focus (chat, bio, name, room
## name, password, recovery code, UPI ID, the match's chat: every one, found by the
## viewport's focus, nothing to wire per field) and the keyboard is up, a compact INPUT BAR sits right
## on top of the keyboard: the text being typed (its caret, the field's hint while empty, dots for
## a password) and OK (SEND for a chat; meta "kb_action" on the field names it). The page behind
## stays where it is. OK sends the field's text_submitted (its own ENTER) and ends the typing unless
## the field keeps it (meta "kb_keep": a chat goes on); the keyboard closed by the phone's back ends it
## too. A field with meta "no_kb_bar" is left alone.
## The keyboard's height is polled every frame while a field is focused
## (DisplayServer.virtual_keyboard_get_height, window pixels). A display with no on-screen keyboard
## (a desktop, a headless test run) is not asked: 0, no bar (asking it printed a warning every
## frame). Tests set `fake_height` (canvas pixels, -1 = the real keyboard's).
## Nodes: KbBar (KbText: the mirror, KbOk).

const BAR_H := 76.0
const LAYER := 120                     # over the lobby, its popups and toasts, the HUD; under nothing
static var fake_height := -1

var field: Control = null              # the field being typed in
var bar: Control
var text_box: Control
var ok: Button
var _seen := false                     # the keyboard was up for this field


func _ready() -> void:
	layer = LAYER
	process_mode = Node.PROCESS_MODE_ALWAYS
	_build()
	get_viewport().gui_focus_changed.connect(_on_focus)
	set_process(false)


## The keyboard's height in window pixels (fake_height in tests); 0 where the display has no
## on-screen keyboard (a phone has one: DisplayServer.FEATURE_VIRTUAL_KEYBOARD).
static func keyboard_height() -> int:
	if fake_height >= 0:
		return fake_height
	return DisplayServer.virtual_keyboard_get_height() if DisplayServer.has_feature(DisplayServer.FEATURE_VIRTUAL_KEYBOARD) else 0


## Whether a control is one this bar serves: an editable LineEdit or TextEdit, not marked off.
static func types_text(c: Control) -> bool:
	if c == null or c.has_meta("no_kb_bar"):
		return false
	return (c is LineEdit and (c as LineEdit).editable) or (c is TextEdit and (c as TextEdit).editable)


## OK's caption for a field: its meta "kb_action", SEND for a chat field, else OK.
static func action_for(c: Control) -> String:
	if c.has_meta("kb_action"):
		return String(c.get_meta("kb_action"))
	return "SEND" if String(c.name) == "ChatField" else "OK"


## The bar's top (canvas pixels) for a keyboard `kb_px` window pixels high: right on the keyboard.
static func bar_top(kb_px: int, canvas_h: float, window_h: float) -> float:
	return canvas_h - float(kb_px) * canvas_h / maxf(window_h, 1.0) - BAR_H


## What the bar shows of a field's text: dots for a secret, one line for a TextEdit.
static func shown_text(c: Control) -> String:
	if c is LineEdit:
		var le := c as LineEdit
		return "•".repeat(le.text.length()) if le.secret else le.text
	if c is TextEdit:
		return (c as TextEdit).text.replace("\n", "  ")
	return ""


func _on_focus(c: Control) -> void:
	if c == null or (bar and bar.is_ancestor_of(c)):
		return
	if types_text(c):
		field = c
		_seen = false
		ok.text = action_for(c)
		set_process(true)
	else:
		_drop()


func _process(_delta: float) -> void:
	if field == null or not is_instance_valid(field) or not field.is_inside_tree() or not field.has_focus():
		_drop()
		return
	var kb := keyboard_height()
	if kb > 0:
		_seen = true
		_place(kb)
	elif _seen:
		var f := field                   # (the keyboard went down: the phone's back) the typing ends
		_drop()
		f.release_focus()
	else:
		bar.visible = false


func _place(kb: int) -> void:
	var vs := get_viewport().get_visible_rect().size
	var wh := float(DisplayServer.window_get_size().y) if fake_height < 0 else vs.y
	bar.position = Vector2(0, roundf(bar_top(kb, vs.y, wh)))
	bar.size = Vector2(vs.x, BAR_H)
	bar.visible = true
	text_box.queue_redraw()


func _drop() -> void:
	field = null
	_seen = false
	if bar:
		bar.visible = false
	set_process(false)


## OK: the field's own ENTER (text_submitted), then the typing ends unless the field keeps it.
func submit() -> void:
	var f := field
	if f == null or not is_instance_valid(f):
		_drop()
		return
	if f is LineEdit:
		(f as LineEdit).text_submitted.emit((f as LineEdit).text)
	if is_instance_valid(f) and f.is_inside_tree() and f.has_focus() and not bool(f.get_meta("kb_keep", false)):
		f.release_focus()
		DisplayServer.virtual_keyboard_hide()
		_drop()


func _build() -> void:
	bar = Panel.new()
	bar.name = "KbBar"
	bar.visible = false
	bar.mouse_filter = Control.MOUSE_FILTER_STOP     # (a tap on it never reaches the page under it)
	var st := StyleBoxFlat.new()
	st.bg_color = Color(0.06, 0.05, 0.065, 0.98)
	st.border_width_top = 2
	st.border_color = UI.ACCENT
	bar.add_theme_stylebox_override("panel", st)
	add_child(bar)
	text_box = Control.new()
	text_box.name = "KbText"
	text_box.mouse_filter = Control.MOUSE_FILTER_IGNORE
	text_box.anchor_bottom = 1.0
	text_box.anchor_right = 1.0
	text_box.offset_left = 16
	text_box.offset_top = 10
	text_box.offset_right = -196
	text_box.offset_bottom = -10
	text_box.clip_contents = true
	text_box.draw.connect(_draw_text)
	bar.add_child(text_box)
	ok = UI.button("OK", 22, "primary", Vector2(164, 56))
	ok.name = "KbOk"
	ok.anchor_left = 1.0
	ok.anchor_right = 1.0
	ok.offset_left = -180
	ok.offset_right = -16
	ok.offset_top = 10
	ok.offset_bottom = 66
	ok.pressed.connect(submit)
	bar.add_child(ok)


## The mirror: a dark field with the text (its tail when it is longer than the box), the caret
## blinking at its place, the field's hint while it is empty.
func _draw_text() -> void:
	var s := text_box.size
	text_box.draw_rect(Rect2(Vector2.ZERO, s), Color(0, 0, 0, 0.55))
	text_box.draw_rect(Rect2(0, s.y - 2, s.x, 2), UI.ACCENT)
	if field == null or not is_instance_valid(field):
		return
	var font := UI.font("bold")
	var fs := 26
	var t := shown_text(field)
	var y := s.y * 0.5 + font.get_ascent(fs) * 0.5 - font.get_descent(fs) * 0.5
	if t == "":
		var hint := String(field.get("placeholder_text")) if field.get("placeholder_text") != null else ""
		text_box.draw_string(font, Vector2(14, y), hint, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, UI.TEXT_DIM)
	var caret := t.length()
	if field is LineEdit:
		caret = clampi((field as LineEdit).caret_column, 0, t.length())
	var before := font.get_string_size(t.substr(0, caret), HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
	var shift := maxf(before - (s.x - 40.0), 0.0)
	text_box.draw_string(font, Vector2(14 - shift, y), t, HORIZONTAL_ALIGNMENT_LEFT, -1, fs, UI.TEXT)
	if fmod(Time.get_ticks_msec() / 1000.0, 1.0) < 0.6:
		text_box.draw_rect(Rect2(14 - shift + before + 1, s.y * 0.2, 3, s.y * 0.6), UI.ACCENT)
