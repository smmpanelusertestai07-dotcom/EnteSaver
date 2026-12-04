class_name IntroSting
extends Control
## The studio mark at launch, over the boot screen, in the reference's convention for the start:
## on black our emblem (assets/ui/emblem.png: the logo's own emblem, nothing redrawn) comes in with
## a plain fade (FADE_IN), holds (until HOLD_END: under a second), is cut to black, and after a
## short black gap (LENGTH) the layer goes, so the boot screen (the key art, the logo, the progress
## line) comes in with a cut. No sound, no other animation. A tap or Android back after SKIP_AFTER
## cuts to the boot screen at once.
## The boot preloads keep loading on their threads underneath (loading.gd adds the mark before it
## starts them); the boot screen counts its own time from when the mark is gone (IntroSting.playing).
## The timeline is a function of the time since the first frame (the wall clock), so a slow frame
## skips ahead instead of making the mark longer.
## Automated runs skip it unless a screenshot tour sets `show_for_test`; hold_at() freezes it.

signal finished

const FADE_IN := 0.3            # the plain fade in (s)
const HOLD_END := 1.0           # the mark is cut to black here (a hold of 0.7 s)
const LENGTH := 1.3             # the natural end (s), after the black gap: the boot screen is cut in
const SKIP_AFTER := 0.4         # a tap skips the mark only after this
const LAYER_NAME := "IntroLayer"
const MARK := "emblem.png"
const MARK_H := 0.36            # the emblem's height, a share of the screen height
const MARK_Y := 0.46            # its centre (a little above the middle, as the reference's)

## Screenshot tours set this to see the mark in an automated run.
static var show_for_test := false

var done := false
var _host: Node
var _layer: CanvasLayer
var _t0 := -1                   # ticks (usec) of the first frame; -1 = not yet
var _hold := -1.0               # a frozen time (tours), or -1
var _mark: TextureRect


## Puts the mark over the boot screen `host`, in its own canvas layer on top, unless this is an
## automated run (see show_for_test); returns it, or null.
static func play_over(host: Node) -> IntroSting:
	if Game.autotest != "" and not show_for_test:
		return null
	var layer := CanvasLayer.new()
	layer.name = LAYER_NAME
	layer.layer = 90
	var s := IntroSting.new()
	s._host = host
	s._layer = layer
	layer.add_child(s)
	host.add_child(layer)
	return s


## Whether a mark still covers `host` (the boot screen shows its loading text only after it).
static func playing(host: Node) -> bool:
	var layer := host.get_node_or_null(LAYER_NAME)
	return layer != null and not layer.is_queued_for_deletion()


## The mark's opacity at `t` s: the plain fade in, the hold, then black (a cut, no fade out).
static func mark_alpha(t: float) -> float:
	if t >= HOLD_END:
		return 0.0
	return clampf(t / FADE_IN, 0.0, 1.0)


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	UI.full_rect(self)
	mouse_filter = Control.MOUSE_FILTER_STOP
	var bg := ColorRect.new()
	bg.name = "Black"
	bg.color = Color.BLACK
	bg.mouse_filter = Control.MOUSE_FILTER_IGNORE
	UI.full_rect(bg)
	add_child(bg)
	_mark = TextureRect.new()
	_mark.name = "Mark"
	_mark.texture = UI.texture(MARK)
	_mark.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	_mark.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	_mark.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	_mark.anchor_right = 1.0
	_mark.anchor_top = MARK_Y - MARK_H * 0.5
	_mark.anchor_bottom = MARK_Y + MARK_H * 0.5
	_mark.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(_mark)
	Game.mark("intro sting")
	_apply(0.0)


## The timeline's time in seconds since the first frame (or the frozen time).
func now() -> float:
	if _hold >= 0.0:
		return _hold
	if _t0 < 0:
		return 0.0
	return float(Time.get_ticks_usec() - _t0) / 1000000.0


## Cuts to the boot screen at once (a tap or back); false before SKIP_AFTER and once the mark is
## already cut to black (it ends by itself a moment later).
func skip() -> bool:
	var t := now()
	if done or t < SKIP_AFTER or t >= HOLD_END:
		return false
	_finish()
	return true


## Tours: freezes the mark at `t` seconds; a negative `t` lets it run on from the frozen time.
func hold_at(t: float) -> void:
	if t >= 0.0:
		_hold = t
		_apply(t)
	elif _hold >= 0.0:
		_t0 = Time.get_ticks_usec() - int(_hold * 1000000.0)
		_hold = -1.0


func _process(_delta: float) -> void:
	if done:
		return
	if _t0 < 0:
		_t0 = Time.get_ticks_usec()         # the clock starts on the first frame (after the boot screen's build)
	var t := now()
	_apply(t)
	if _hold < 0.0 and t >= LENGTH:
		_finish()


func _apply(t: float) -> void:
	_mark.modulate.a = mark_alpha(t)


func _input(event: InputEvent) -> void:
	if done:
		return
	var touch := event as InputEventScreenTouch
	var click := event as InputEventMouseButton
	if (touch and touch.pressed) or (click and click.pressed):
		get_viewport().set_input_as_handled()
		skip()


func _notification(what: int) -> void:
	if what == NOTIFICATION_WM_GO_BACK_REQUEST:
		skip()


func _finish() -> void:
	done = true
	Game.mark("intro done")
	finished.emit()
	if _layer:
		_layer.queue_free()
	else:
		queue_free()
