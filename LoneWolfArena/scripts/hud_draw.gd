class_name HudDraw
extends RefCounted
## Drawing helpers shared by the in-match HUD, its minimap / panels and the HUD editor. Every
## helper draws into the CanvasItem it is given, so the parts can live on separate canvas items.
## Icon textures are loaded once and cached (res://assets/ui/icons/, white glyphs tinted on draw).

const ICON_DIR := "res://assets/ui/icons/"

# Palette (reference look: dark translucent disks, white glyphs, team blue vs enemy orange).
# ONE BUTTON LANGUAGE for the whole HUD (round 9; the conventions of the reference, our own glyphs):
#   ACTION buttons (button): a charcoal translucent TWO-TONE disc (two_tone: the inner DISC_INNER of
#     the radius a little darker than a thin outer band, the reference's) WITHOUT a bright rim (a dark
#     hairline keeps its edge on bright ground) and a white FILLED glyph; pressed: a lighter disc, the
#     glyph a little smaller; not usable now: the glyph at 38 %.
#   ON (one rule for every button, the reference's): a toggle that is on (crouched, prone, scoped,
#     the sprint locked, TALK held, a panel open...) keeps its dark disc and only its GLYPH turns the
#     pale yellow ON_INK: no filled or yellow disc, no thick ring. Where the reference also tells a
#     state by shape, ours does too (the speaker and the mic struck through when off).
#   ITEM buttons (item_arc + count_badge): the same disc, a thin white arc round its left side and the
#     count as small digits at the lower right INSIDE the disc (red at none); the item in hand: the
#     arc and the glyph ON_INK.
#   FIRE (fire_frame): the darkest, almost opaque disc, a thin light ring on its edge with four
#     short ticks, a faint dark band and a dotted halo round it; held, the disc with its ring and
#     glyph grows over the band (HUD.fire_scale), its colours unchanged, the halo staying put.
#   SMALL utility buttons (small_disc / glyph_button): the gear, voice, chat, marker, CHANGE GUN:
#     a smaller, a little darker two-tone disc, the same glyph rules, never a text label.
const BTN_BG := Color(0.075, 0.08, 0.09, 0.44)      # (with a widget's 85 %: the ground behind a button keeps 3/4 of its light, as the reference's)
const FIRE_BG := Color(0.09, 0.071, 0.051, 0.92)    # FIRE's disc: near-black warm brown, almost opaque (the reference's)
const BTN_BG_PRESSED := Color(0.3, 0.31, 0.33, 0.66)
const DISC_INNER := 0.78                    # two_tone: the darker inner disc's share of the radius
const DISC_BAND := 0.75                     # ... and the outer band's opacity as a share of the fill's
const BTN_EDGE := Color(0, 0, 0, 0.3)
const BTN_RIM := Color(1, 1, 1, 0.24)       # (the earlier look's rim: the HUD editor's outlines still use it)
const SMALL_BG := Color(0.06, 0.065, 0.075, 0.46)
const INK := Color(0.06, 0.06, 0.07)        # cut-outs drawn over a white glyph
const GLYPH := Color(1, 1, 1, 0.96)
const GOLD := Color(1.0, 0.8, 0.26)
const ON_INK := Color(0.996, 0.886, 0.475)    # an ON button's glyph (the reference's pale yellow); its disc stays as it is
const YELLOW := Color(1.0, 0.82, 0.22)
const BLUE := Color(0.106, 0.569, 0.851)
const ORANGE := Color(0.875, 0.447, 0.216)
const RED := Color(0.93, 0.2, 0.18)
const KILL_RED := Color(0.792, 0.306, 0.259)
const DMG_BODY := Color(0.93, 0.86, 0.36)
const DMG_HEAD := Color(0.898, 0.224, 0.208)
const FEED_ELIM := Color(0.85, 0.78, 0.32)
const FEED_HEAD := Color(1.0, 0.6, 0.18)
const HP_WHITE := Color(0.933, 0.886, 0.851)   # the reference's warm off-white HP fill
const HEAL_GREEN := Color(0.36, 0.86, 0.42)
const PANEL_BG := Color(0.035, 0.04, 0.05, 0.9)
const CARD_BG := Color(0.11, 0.12, 0.14, 0.92)
const SHADOW := Color(0, 0, 0, 0.7)
const SLOT_BG := Color(0.035, 0.04, 0.05)        # weapon panel slots: near-black at ~0.7 alpha
const LIGHT_FONT := "res://assets/fonts/number_light.ttf"     # face("light"): the number face's light cut
const LIGHT_EMBOLDEN := -0.6                     # (without that file: the number face, thinner strokes)

static var _tex := {}
static var _light: Font = null


## Cached icon texture by name ("v_fire", "weapon_ar", ...); `fallback` is used when missing.
static func tex(icon_name: String, fallback := "") -> Texture2D:
	if _tex.has(icon_name):
		var t: Texture2D = _tex[icon_name]
		if t == null and fallback != "":
			return tex(fallback)
		return t
	var found: Texture2D = null
	var path := ICON_DIR + icon_name + ".png"
	if icon_name != "" and ResourceLoader.exists(path):
		found = load(path)
	_tex[icon_name] = found
	if found == null and fallback != "":
		return tex(fallback)
	return found


## Loads every listed icon now (avoids a hitch the first time a widget shows up mid-match).
static func preload_icons(names: Array) -> void:
	for n in names:
		tex(String(n))


## Icon name of a weapon definition.
static func weapon_icon_name(def: Dictionary) -> String:
	return String(def.get("icon", "weapon_ar"))


## Weapon silhouette for a weapon definition (missing icons fall back to the pump gun / the AR).
static func weapon_tex(def: Dictionary) -> Texture2D:
	var icon_name := weapon_icon_name(def)
	return tex(icon_name, "weapon_sg" if icon_name == "weapon_sg_lever" else "weapon_ar")


## The HUD's faces: UI.font's kinds plus "light", the number face's light cut for the HUD's
## read-outs (the rounds in the weapon panel and its slots, the clock, the score), as the
## reference sets its numbers in a light condensed face.
static func face(kind: String) -> Font:
	if kind != "light":
		return UI.font(kind)
	if _light == null:
		if ResourceLoader.exists(LIGHT_FONT):
			_light = load(LIGHT_FONT)
		if _light == null:
			var fv := FontVariation.new()
			fv.base_font = UI.font("number")
			fv.variation_embolden = LIGHT_EMBOLDEN
			_light = fv
	return _light


## Draws `t` with its vertical centre at pos.y; align: 0 left, 1 centre, 2 right (of pos.x).
## Returns the text width.
static func text(ci: CanvasItem, t: String, pos: Vector2, size: int, col: Color, align := 1,
		outline := 0, kind := "bold", outline_col := SHADOW) -> float:
	if t == "" or col.a <= 0.003:
		return 0.0
	var f := face(kind)
	size = maxi(size, 6)
	var w := f.get_string_size(t, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x
	var x := pos.x
	if align == 1:
		x -= w * 0.5
	elif align == 2:
		x -= w
	var base := Vector2(x, pos.y + (f.get_ascent(size) - f.get_descent(size)) * 0.5)
	if outline > 0:
		ci.draw_string_outline(f, base, t, HORIZONTAL_ALIGNMENT_LEFT, -1, size, outline, Color(outline_col, outline_col.a * col.a))
	ci.draw_string(f, base, t, HORIZONTAL_ALIGNMENT_LEFT, -1, size, col)
	return w


## text() grown `pop` times about `pos` (a pop-in or a pulse): the glyphs stay at `size` and the
## drawing scales. The TextServer keeps the glyphs of every size a font is drawn at for as long as
## the game runs, so a size that followed the pop would keep a new set at almost every frame
## (VICTORY!'s pop kept some 45 MB a win). Ends with the canvas transform back at identity.
static func text_popped(ci: CanvasItem, t: String, pos: Vector2, size: int, pop: float, col: Color,
		align := 1, outline := 0, kind := "bold", outline_col := SHADOW) -> float:
	if is_equal_approx(pop, 1.0):
		return text(ci, t, pos, size, col, align, outline, kind, outline_col)
	ci.draw_set_transform(pos, 0.0, Vector2(pop, pop))
	var w := text(ci, t, Vector2.ZERO, size, col, align, outline, kind, outline_col)
	ci.draw_set_transform(Vector2.ZERO)
	return w * pop


static func text_width(t: String, size: int, kind := "bold") -> float:
	return face(kind).get_string_size(t, HORIZONTAL_ALIGNMENT_LEFT, -1, maxi(size, 6)).x


## Width of text made of coloured parts ([[text, Color], ...]) on one line.
static func parts_width(parts: Array, size: int, kind := "bold") -> float:
	var total := 0.0
	for p in parts:
		total += text_width(String(p[0]), size, kind)
	return total


## Text made of coloured parts: [[text, Color], ...] laid out on one line.
static func text_parts(ci: CanvasItem, parts: Array, pos: Vector2, size: int, align := 1, outline := 0,
		kind := "bold", alpha := 1.0) -> float:
	var total := parts_width(parts, size, kind)
	var x := pos.x
	if align == 1:
		x -= total * 0.5
	elif align == 2:
		x -= total
	for p in parts:
		var c: Color = p[1]
		c.a *= alpha
		x += text(ci, String(p[0]), Vector2(x, pos.y), size, c, 0, outline, kind)
	return total


## Icon texture fitted into `box` (keeping its aspect) around `center`, tinted by `col`.
static func icon(ci: CanvasItem, t: Texture2D, center: Vector2, box: Vector2, col: Color) -> void:
	if t == null or col.a <= 0.003:
		return
	var ts := t.get_size()
	var k := minf(box.x / ts.x, box.y / ts.y)
	var sz := ts * k
	ci.draw_texture_rect(t, Rect2(center - sz * 0.5, sz), false, col)


static func ring(ci: CanvasItem, c: Vector2, r: float, col: Color, width: float, frac := 1.0, start := -PI * 0.5) -> void:
	if col.a <= 0.003 or frac <= 0.0:
		return
	ci.draw_arc(c, r, start, start + TAU * clampf(frac, 0.0, 1.0), maxi(12, int(72 * frac)), col, width, true)


static func disk(ci: CanvasItem, c: Vector2, r: float, col: Color) -> void:
	if col.a > 0.003:
		ci.draw_circle(c, r, col, true, -1.0, true)


## A button's two-tone disc (the reference's common recipe): a thin outer band lighter (more
## see-through) than the inner disc of DISC_INNER x the radius; on average as dark as `col` alone
## (the ground behind a button keeps the light it was tuned to).
static func two_tone(ci: CanvasItem, c: Vector2, r: float, col: Color) -> void:
	var a := two_tone_alphas(col.a)
	disk(ci, c, r, Color(col, a.x))
	disk(ci, c, r * DISC_INNER, Color(col, a.y))


## The two layers' opacities for a fill of opacity `alpha`: x the band's (the whole disc), y the
## inner disc's drawn over it, so that the inner part is a little darker and the area-weighted mean
## of the two parts is `alpha`. A nearly opaque fill keeps a denser band, so that the inner part
## never has to be more than opaque.
static func two_tone_alphas(alpha: float) -> Vector2:
	var k := DISC_INNER * DISC_INNER
	var outer := maxf(alpha * DISC_BAND, (alpha - k) / (1.0 - k))
	var inner := clampf((alpha - (1.0 - k) * outer) / k, outer, 1.0)
	return Vector2(outer, 1.0 - (1.0 - inner) / maxf(1.0 - outer, 0.001))


## Round HUD button (the ACTION button of the HUD's button language, see the palette): a charcoal
## disc without a bright rim, the glyph inside (moved by `glyph_offset`); `active` = a toggle that is on.
static func button(ci: CanvasItem, c: Vector2, r: float, glyph: Texture2D, opacity: float, pressed := false,
		active := false, enabled := true, glyph_scale := 0.62, glyph_offset := Vector2.ZERO, fill := BTN_BG) -> void:
	var bg := BTN_BG_PRESSED if pressed else fill
	if fill == FIRE_BG:
		disk(ci, c, r, Color(bg, bg.a * opacity))      # (FIRE: one almost opaque disc, its frame round it)
	else:
		two_tone(ci, c, r, Color(bg, bg.a * opacity))
	ring(ci, c, r - 0.5, Color(BTN_EDGE, BTN_EDGE.a * opacity), 1.2)
	var gc := ON_INK if active else GLYPH
	if not enabled:
		gc = Color(1, 1, 1, 0.38)
	var gs := r * 2.0 * glyph_scale * (0.92 if pressed else 1.0)
	icon(ci, glyph, c + glyph_offset, Vector2(gs, gs), Color(gc, gc.a * opacity))


## The disc of a SMALL utility button (gear, voice, chat, marker, CHANGE GUN): the caller draws its
## glyph inside (white; ON_INK while the button is on: the disc itself never changes for that).
## No rim, no label.
static func small_disc(ci: CanvasItem, c: Vector2, r: float, opacity: float, pressed := false) -> void:
	var bg := BTN_BG_PRESSED if pressed else SMALL_BG
	two_tone(ci, c, r, Color(bg, bg.a * opacity))
	ring(ci, c, r - 0.5, Color(BTN_EDGE, BTN_EDGE.a * opacity), 1.0)


## A SMALL utility button with an icon texture (the settings gear, CHANGE GUN).
static func glyph_button(ci: CanvasItem, c: Vector2, r: float, glyph: Texture2D, opacity: float, pressed := false,
		glyph_scale := 0.64, on := false) -> void:
	small_disc(ci, c, r, opacity, pressed)
	var gs := r * 2.0 * glyph_scale * (0.92 if pressed else 1.0)
	var gc := ON_INK if on else GLYPH
	icon(ci, glyph, c, Vector2(gs, gs), Color(gc, gc.a * opacity))


## An ITEM button's thin arc round the left side of its disc (medkit, wall, grenade): white, ON_INK
## while the item is in hand / in use, faint with none left. The count sits in the gap (count_badge).
static func item_arc(ci: CanvasItem, c: Vector2, r: float, opacity: float, active := false, enabled := true) -> void:
	var col := Color(ON_INK, 0.95 * opacity) if active else Color(1, 1, 1, (0.82 if enabled else 0.3) * opacity)
	ci.draw_arc(c, r - 1.5, deg_to_rad(96.0), deg_to_rad(318.0), 40, col, maxf(1.6, r * 0.055), true)


## FIRE's frame (the reference's): a thin light-grey ring on the disc's edge with four short ticks at
## 12, 3, 6 and 9 o'clock, a faint dark band round the disc out to FIRE_BAND x its resting radius
## `r`, and the dotted halo (the drag area) at FIRE_HALO x `r`. Its colours never change; held, the
## caller draws the disc `grow` x larger (HUD.fire_scale) and the ring and ticks go with its edge,
## over the band (the grown disc covers it), while the halo stays where it is, as the reference's.
## (The ticks and the dots are one draw command each.)
const FIRE_HALO := 1.42
const FIRE_BAND := 1.22
static func fire_frame(ci: CanvasItem, c: Vector2, r: float, opacity: float, grow := 1.0) -> void:
	var rd := r * grow
	if FIRE_BAND > grow + 0.01:
		ci.draw_arc(c, r * (grow + FIRE_BAND) * 0.5, 0.0, TAU, 72, Color(0, 0, 0, 0.16 * opacity), r * (FIRE_BAND - grow), true)
	var line := Color(0.86, 0.86, 0.86, 0.66 * opacity)
	var lw := maxf(1.5, rd * 0.032)
	ci.draw_arc(c, rd - lw * 0.5, 0.0, TAU, 96, line, lw, true)
	var ticks := PackedVector2Array()
	for k in 4:
		var d := Vector2.from_angle(TAU * k / 4.0)
		ticks.append(c + d * (rd - rd * 0.09))
		ticks.append(c + d * (rd - lw * 0.5))
	ci.draw_multiline(ticks, line, lw * 1.15, true)
	var dots := PackedVector2Array()
	var n := 56
	for i in n:
		var a := TAU * i / n
		var p := c + Vector2.from_angle(a) * r * FIRE_HALO
		var t := Vector2.from_angle(a + PI * 0.5) * maxf(0.8, r * 0.012)
		dots.append(p - t)
		dots.append(p + t)
	ci.draw_multiline(dots, Color(1, 1, 1, 0.24 * opacity), maxf(1.6, r * 0.026), true)


## Weapon slot background with its top-right corner cut off (the reference panel shape).
static func slot_rect(ci: CanvasItem, r: Rect2, chamfer: float, col: Color) -> void:
	if col.a <= 0.003:
		return
	var c := minf(chamfer, minf(r.size.x, r.size.y) * 0.5)
	ci.draw_colored_polygon(PackedVector2Array([r.position, Vector2(r.end.x - c, r.position.y), Vector2(r.end.x, r.position.y + c),
		r.end, Vector2(r.position.x, r.end.y)]), col)


## Dark name plate: a horizontal band fading out to both ends (kill badge, prep match-up).
static func plate(ci: CanvasItem, r: Rect2, alpha := 0.7) -> void:
	var half := Rect2(r.position, Vector2(r.size.x * 0.5, r.size.y))
	band(ci, half, Color(0, 0, 0, 0.0), Color(0, 0, 0, alpha))
	band(ci, Rect2(half.position + Vector2(half.size.x, 0), half.size), Color(0, 0, 0, alpha), Color(0, 0, 0, 0.0))


## Small count at the lower right inside an item button ("2" medkits): plain digits, no plate.
static func count_badge(ci: CanvasItem, c: Vector2, r: float, n: int, opacity: float) -> void:
	var col := Color(1, 1, 1, 0.95 * opacity) if n > 0 else Color(1, 0.45, 0.4, 0.95 * opacity)
	text(ci, str(n), c + Vector2(r * 0.6, r * 0.5), maxi(int(r * 0.5), 12), col, 1, 2, "number")


## Parallelogram from its top edge [x0, x1] at y0 to the bottom edge shifted by `slant`.
static func slanted(ci: CanvasItem, x0: float, x1: float, y0: float, h: float, slant: float, col: Color) -> void:
	if col.a <= 0.003:
		return
	var pts := PackedVector2Array([Vector2(x0, y0), Vector2(x1, y0), Vector2(x1 + slant, y0 + h), Vector2(x0 + slant, y0 + h)])
	ci.draw_colored_polygon(pts, col)


## Thin L-shaped brackets at the four corners of a rect (panel / card decoration).
static func corner_brackets(ci: CanvasItem, r: Rect2, arm: float, col: Color, width := 1.5) -> void:
	var p := r.position
	var e := r.end
	for c in [[p, Vector2(1, 1)], [Vector2(e.x, p.y), Vector2(-1, 1)], [Vector2(p.x, e.y), Vector2(1, -1)], [e, Vector2(-1, -1)]]:
		var o: Vector2 = c[0]
		var d: Vector2 = c[1]
		ci.draw_line(o, o + Vector2(d.x * arm, 0), col, width)
		ci.draw_line(o, o + Vector2(0, d.y * arm), col, width)


## Horizontal gradient band (left colour -> right colour) with vertical edges.
static func band(ci: CanvasItem, r: Rect2, left: Color, right: Color) -> void:
	var pts := PackedVector2Array([r.position, Vector2(r.end.x, r.position.y), r.end, Vector2(r.position.x, r.end.y)])
	ci.draw_polygon(pts, PackedColorArray([left, right, right, left]))


## Vertical gradient (top colour -> bottom colour).
static func vband(ci: CanvasItem, r: Rect2, top: Color, bottom: Color) -> void:
	var pts := PackedVector2Array([r.position, Vector2(r.end.x, r.position.y), r.end, Vector2(r.position.x, r.end.y)])
	ci.draw_polygon(pts, PackedColorArray([top, top, bottom, bottom]))


## Close mark of a panel: a bare orange X (no disc), `r` = half its touch square.
static func close_button(ci: CanvasItem, c: Vector2, r: float, alpha := 1.0) -> void:
	var k := r * 0.46
	var col := Color(1.0, 0.45, 0.2, alpha)
	var w := maxf(2.5, r * 0.17)
	ci.draw_line(c + Vector2(-k, -k), c + Vector2(k, k), Color(0, 0, 0, 0.5 * alpha), w + 2.0, true)
	ci.draw_line(c + Vector2(k, -k), c + Vector2(-k, k), Color(0, 0, 0, 0.5 * alpha), w + 2.0, true)
	ci.draw_line(c + Vector2(-k, -k), c + Vector2(k, k), col, w, true)
	ci.draw_line(c + Vector2(k, -k), c + Vector2(-k, k), col, w, true)


static func time_text(seconds: float) -> String:
	var s := maxi(ceili(maxf(seconds, 0.0) - 0.001), 0)
	return "%02d:%02d" % [s / 60, s % 60]
