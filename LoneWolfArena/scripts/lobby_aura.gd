class_name LobbyAura
extends Node3D
## The legendary outfit's aura in the lobby and the wardrobe's preview (an outfit with "aura" in
## CharacterModel.BUNDLE_INFO: NIGHT ALPHA), as the owner's concept draws it (since 1.14): blue fire
## envelops the hero (tongues of flame rising from the platform along both sides up past his
## shoulders, thin wisps round his legs and arms, brightest at his outline) and a spirit wolf's head
## of blue fire comes out right behind his left shoulder (the viewer's right), close to his head,
## snarling to the viewer's right, one eye white-hot, its neck dissolving into the body's fire; a
## soft cyan glow lies on the platform round his feet (FootGlow) and a few embers rise. The lobby
## puts it on the hero (Lobby.wear) as a child of his model, so it follows him wherever the stage
## puts him; the podium's edge and light pool turn cyan (EDGE_COLOR, POOL_COLOR) and so do the two
## rim lights behind him (RIM_COLOR: the fire's light on both his sides).
## Cheap: two quads drawn from the masks of tools/media/make_aura.py and one flat glow. The quads'
## shader places them in the camera's frame at the hero's own distance (so their sizes are his: the
## fire's outline is STAND TALL's own silhouette from the lobby's camera, narrower as he turns
## side-on: `squash`), then pushes them back along the line of sight (`push`: the same size on
## screen, but behind him, so his body hides what is behind it), and colours the masks (deep blue,
## neon blue, a white-hot core): ALBEDO adds the blue, ALPHA first dims what is behind (premultiplied
## blend), so the fire reads on the bright dusk. A scrolling noise read by TIME makes it rise and
## flicker: no script runs per frame and nothing is allocated after it is built. No depth write, no
## fog, no shadows. EMBERS GPU particles rise from the platform. LOW graphics (or VISUAL EFFECTS off):
## the same art standing still (a static glow, the noise not read), no embers.
## The fire has two layers (the art's red: the flames; its green: the bright outline round STAND
## TALL). The outline fits him in STAND TALL seen from the front only: the shader fades it once he
## is turned more than about 30 degrees (a drag turns him round), and it fades out (OUTLINE_FADE)
## while his model plays any other clip (another LOBBY POSE, its gestures, a VICTORY POSE in the
## wardrobe: _on_clip, on the model's animation changes, not per frame); the flames stay. The wolf
## keeps to his left shoulder as he turns: on the screen's left, mirrored, with his back to the
## camera, faded out side-on.

const EDGE_COLOR := Color(0.4, 0.85, 1.0)            # the podium's edge while the outfit is worn (neon blue)
const POOL_COLOR := Color(0.25, 0.8, 1.0, 0.6)       # the light pool round the podium
const RIM_COLOR := Color(0.3, 0.85, 1.0)             # both rim lights behind the hero (Lobby._dress_stage)
const EMBERS := 10
## [mask, size (m), centre (m: right as seen, up from the hero's soles), strength, rise speed,
## wobble, push (m behind the hero), dimming (how much of what is behind it the mask hides),
## squash (1: narrows as he turns side-on), layered (1: the mask's green is the outline round STAND
## TALL, its red the flames), turn (1: keeps to his left shoulder's side as he turns)] of each quad.
## The fire's quad and the silhouette in its mask: make_aura.py FIRE_QUAD, FIRE_Y0, aura_stance.png
## (tests/aura_silhouette.gd bakes it from the model under the solo view's camera).
const LAYERS := {
	"AuraFlames": ["res://assets/textures/aura_flames.png", Vector2(1.5, 2.3), Vector2(0.0, 1.11), 1.3, 0.34, 0.03, 0.45, 0.8, 1.0,
		1.0, 0.0],
	"AuraWolf": ["res://assets/textures/aura_wolf.png", Vector2(0.7, 0.7), Vector2(0.28, 1.565), 1.8, 0.16, 0.02, 0.6, 1.0, 0.0,
		0.0, 1.0],
}
## Seconds the outline takes to fade out (another clip) or back in (STAND TALL again).
const OUTLINE_FADE := 0.35
## The wolf in the group's line-up (Lobby._sync_lineup, set_lineup): [size, centre], a little
## smaller and closer to his head, clear of the member beside him.
const LINEUP_WOLF := [Vector2(0.6, 0.6), Vector2(0.26, 1.56)]
## The glow on the platform round his feet: [size (m), colour].
const FOOT_GLOW := [Vector2(2.0, 1.4), Color(0.25, 0.8, 1.0, 1.0)]
const NOISE := "res://assets/textures/aura_noise.png"
const SHADER := """
shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled, skip_vertex_transform;
uniform sampler2D art : hint_default_black, filter_linear_mipmap, repeat_disable;
uniform sampler2D noise : hint_default_black, filter_linear_mipmap, repeat_enable;
uniform vec3 deep : source_color = vec3(0.02, 0.16, 0.70);
uniform vec3 mid : source_color = vec3(0.08, 0.45, 1.00);
uniform vec3 core : source_color = vec3(0.80, 0.96, 1.00);
uniform vec2 centre = vec2(0.0);
uniform float strength = 1.0;
uniform float flow = 1.0;
uniform float rise = 0.3;
uniform float wobble = 0.03;
uniform float push = 0.5;
uniform float dim = 0.6;
uniform float squash = 0.0;
uniform float layered = 0.0;
uniform float outline = 1.0;
uniform float turn = 0.0;
varying float shown;
void vertex() {
	// the quad's centre: from the node's origin along the camera's right and the world's up, in
	// the camera's frame at the hero's distance; sized in his metres
	float sc = length(MODEL_MATRIX[0].xyz);
	vec3 right = normalize(INV_VIEW_MATRIX[0].xyz);
	vec3 o = MODEL_MATRIX[3].xyz;
	// how square he stands to the camera, level: his front (the model faces -Z) against the way
	// from him to the camera (1 facing it, -1 his back to it)
	vec2 to_cam = normalize(INV_VIEW_MATRIX[3].xz - o.xz + vec2(1e-4, 0.0));
	float face = dot(normalize(-MODEL_MATRIX[2].xz + vec2(1e-4, 0.0)), to_cam);
	vec2 at = centre;
	shown = 1.0;
	if (layered > 0.0) {
		// the outline is STAND TALL's from the front: gone once he is turned more than about 30 deg
		shown = outline * smoothstep(0.77, 0.9, face);
	}
	if (turn > 0.0) {
		// his left shoulder (-X) on the screen's right from the front, on its left with his back to
		// the camera: the wolf goes with it, mirrored (still looking away from him); side-on it fades
		float s = dot(normalize(-MODEL_MATRIX[0].xz + vec2(1e-4, 0.0)), vec2(to_cam.y, -to_cam.x));
		if (s < 0.0) {
			at.x = -at.x;
			UV.x = 1.0 - UV.x;
		}
		shown = smoothstep(0.35, 0.6, abs(s));
	}
	vec3 c = o + (right * at.x + vec3(0.0, at.y, 0.0)) * sc;
	vec2 corner = VERTEX.xy * sc;
	if (squash > 0.0) {
		// side-on he is narrower: the fire draws in
		corner.x *= mix(1.0, mix(0.62, 1.0, abs(face)), squash);
	}
	vec3 v = (VIEW_MATRIX * vec4(c, 1.0)).xyz + vec3(corner, 0.0);
	// pushed back along the line of sight: the same size on screen, behind him for the depth test
	VERTEX = v * (1.0 + push * sc / max(-v.z, 0.1));
	NORMAL = vec3(0.0, 0.0, 1.0);
}
void fragment() {
	vec2 uv = UV;
	float flick = 1.0;
	if (flow > 0.0) {
		float t = fract(TIME * rise * flow);
		vec2 n = texture(noise, UV * vec2(1.3, 0.9) + vec2(0.0, t)).rg - 0.5;
		uv += n * wobble * (1.35 - UV.y);
		flick = 0.72 + 0.56 * texture(noise, UV * vec2(2.1, 1.4) + vec2(0.37, fract(t * 1.7))).b;
	}
	vec3 a = texture(art, uv).rgb;
	float i = layered > 0.0 ? max(a.r, a.g * shown) : a.r * shown;
	i *= mix(flick, 1.0, smoothstep(0.6, 0.95, i));      // the white-hot parts hold, the flames flicker
	vec3 col = mix(deep, mid, smoothstep(0.12, 0.57, i));
	col = mix(col, core, smoothstep(0.72, 1.0, i));
	ALBEDO = col * i * strength;
	ALPHA = clamp(i * dim, 0.0, 0.8);
}
"""

static var _shader: Shader
var _quads: Array[MeshInstance3D] = []
var _foot: MeshInstance3D
var _embers: GPUParticles3D
var _animated := true
var _outline_on := true
var _fade: Tween


func _init() -> void:
	name = "LobbyAura"
	if _shader == null:
		_shader = Shader.new()
		_shader.code = SHADER
	var noise := UI.texture(NOISE)
	for key: String in LAYERS:
		var l: Array = LAYERS[key]
		var q := QuadMesh.new()
		q.size = l[1]
		var mat := ShaderMaterial.new()
		mat.shader = _shader
		mat.set_shader_parameter("art", UI.texture(String(l[0])))
		mat.set_shader_parameter("noise", noise)
		mat.set_shader_parameter("centre", l[2])
		mat.set_shader_parameter("strength", l[3])
		mat.set_shader_parameter("rise", l[4])
		mat.set_shader_parameter("wobble", l[5])
		mat.set_shader_parameter("push", l[6])
		mat.set_shader_parameter("dim", l[7])
		mat.set_shader_parameter("squash", l[8])
		mat.set_shader_parameter("layered", l[9])
		mat.set_shader_parameter("turn", l[10])
		var mi := MeshInstance3D.new()
		mi.name = key
		mi.mesh = q
		mi.material_override = mat
		mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		# the shader moves the quad up to 2.5 m from the node: cull with a box that holds it
		mi.custom_aabb = AABB(Vector3(-2.0, -0.5, -2.0), Vector3(4.0, 3.5, 4.0))
		add_child(mi)
		_quads.append(mi)
	_foot = _make_foot_glow()
	add_child(_foot)
	_embers = _make_embers()
	add_child(_embers)


## On the hero's model (Lobby._dress_stage puts it there): the outline follows the clip it plays.
func _enter_tree() -> void:
	var m := get_parent() as CharacterModel
	if m == null or m.anim == null:
		return
	if not m.anim.current_animation_changed.is_connected(_on_clip):
		m.anim.current_animation_changed.connect(_on_clip)
	_set_outline(String(m.anim.current_animation) == CharacterModel.STANCE, false)


## His model started another clip: the outline round STAND TALL shows in STAND TALL only.
func _on_clip(clip: String) -> void:
	_set_outline(clip == CharacterModel.STANCE, true)


func _set_outline(on: bool, fade: bool) -> void:
	if on == _outline_on and fade:
		return
	_outline_on = on
	if _fade:
		_fade.kill()
		_fade = null
	for mi in _quads:
		var mat := mi.material_override as ShaderMaterial
		if float(LAYERS[String(mi.name)][9]) <= 0.0:
			continue
		if fade and is_inside_tree():
			_fade = create_tween()
			_fade.tween_property(mat, "shader_parameter/outline", 1.0 if on else 0.0, OUTLINE_FADE)
		else:
			mat.set_shader_parameter("outline", 1.0 if on else 0.0)


## Whether the outline round STAND TALL shows (or is fading in): his model plays STAND TALL.
func outline_on() -> bool:
	return _outline_on


## The soft cyan glow on the platform round his feet: one flat quad just over it (his shoes hide
## its middle), added light, static.
func _make_foot_glow() -> MeshInstance3D:
	var pm := PlaneMesh.new()
	pm.size = FOOT_GLOW[0]
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
	m.albedo_texture = UI.texture("res://assets/textures/glow.png")
	m.albedo_color = FOOT_GLOW[1]
	m.disable_fog = true
	pm.material = m
	var mi := MeshInstance3D.new()
	mi.name = "FootGlow"
	mi.mesh = pm
	mi.position = Vector3(0, 0.012, 0)
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	return mi


## A few cyan embers rising round the hero from the platform (GPU particles, built once).
func _make_embers() -> GPUParticles3D:
	var p := GPUParticles3D.new()
	p.name = "AuraEmbers"
	p.amount = EMBERS
	p.lifetime = 2.6
	p.preprocess = 2.6
	p.randomness = 0.6
	p.visibility_aabb = AABB(Vector3(-1.5, -0.2, -1.5), Vector3(3.0, 3.4, 3.0))
	p.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	var pm := ParticleProcessMaterial.new()
	pm.emission_shape = ParticleProcessMaterial.EMISSION_SHAPE_BOX
	pm.emission_box_extents = Vector3(0.5, 0.05, 0.3)
	pm.direction = Vector3(0, 1, 0)
	pm.spread = 14.0
	pm.initial_velocity_min = 0.3
	pm.initial_velocity_max = 0.65
	pm.gravity = Vector3(0, 0.12, 0)
	pm.scale_min = 0.5
	pm.scale_max = 1.2
	var g := Gradient.new()
	g.offsets = PackedFloat32Array([0.0, 0.15, 0.7, 1.0])
	g.colors = PackedColorArray([Color(0.3, 0.85, 1.0, 0.0), Color(0.75, 0.97, 1.0, 1.0), Color(0.2, 0.7, 1.0, 0.7),
		Color(0.1, 0.4, 1.0, 0.0)])
	var gt := GradientTexture1D.new()
	gt.gradient = g
	gt.width = 32
	pm.color_ramp = gt
	p.process_material = pm
	var quad := QuadMesh.new()
	quad.size = Vector2(0.06, 0.06)
	var qm := StandardMaterial3D.new()
	qm.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	qm.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	qm.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
	qm.billboard_mode = BaseMaterial3D.BILLBOARD_PARTICLES
	qm.vertex_color_use_as_albedo = true
	qm.albedo_texture = UI.texture("res://assets/textures/glow.png")
	qm.disable_fog = true
	quad.material = qm
	p.draw_pass_1 = quad
	p.position = Vector3(0, 0.05, -0.1)
	return p


## The graphics level (0 LOW .. 3) and VISUAL EFFECTS: from MEDIUM up with the effects on, the
## fire moves and the embers rise; else the same art stands still and the embers are off.
func set_quality(graphics: int, effects: bool) -> void:
	_animated = graphics >= 1 and effects
	for mi in _quads:
		(mi.material_override as ShaderMaterial).set_shader_parameter("flow", 1.0 if _animated else 0.0)
	_update_embers()


## Shown or hidden with the outfit (the embers stop while it is hidden).
func set_shown(on: bool) -> void:
	visible = on
	_update_embers()


func _update_embers() -> void:
	if _embers:
		_embers.visible = visible and _animated
		_embers.emitting = _embers.visible


## Whether the fire moves (for the tests and the screenshot tour).
func animated() -> bool:
	return _animated


## The group's line-up stands (the wolf a little smaller and closer: LINEUP_WOLF) or the hero is
## alone (LAYERS). Two values set on a change, nothing per frame.
func set_lineup(on: bool) -> void:
	for mi in _quads:
		if mi.name == "AuraWolf":
			var l: Array = LAYERS.AuraWolf
			(mi.mesh as QuadMesh).size = LINEUP_WOLF[0] if on else l[1]
			(mi.material_override as ShaderMaterial).set_shader_parameter("centre", LINEUP_WOLF[1] if on else l[2])
