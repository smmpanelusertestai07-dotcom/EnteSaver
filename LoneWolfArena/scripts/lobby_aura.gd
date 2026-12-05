class_name LobbyAura
extends Node3D
## The legendary outfit's aura in the lobby and the wardrobe's preview (an outfit with "aura" in
## CharacterModel.BUNDLE_INFO: NIGHT ALPHA): a spirit wolf of blue fire rising behind the hero, flames
## round his body and a few embers. The lobby puts it on the hero (Lobby.wear) as a child of his
## model, so it follows him wherever the stage puts him; the podium's edge takes its blue
## (EDGE_COLOR, POOL_COLOR).
## Cheap: two quads drawn from the masks of tools/media/make_aura.py. Their shader places them in
## the camera's frame (the wolf beside the hero's head and behind him, the flames behind his body:
## dragging the hero round never swings them) and colours the masks (deep blue, neon blue, a
## white-hot core), making them rise and flicker with a scrolling noise read by TIME: no script
## runs per frame and nothing is allocated after it is built. Additive, depth-tested (the hero
## hides what is behind him), no depth write, no fog, no shadows. EMBERS GPU particles rise from
## the podium. LOW graphics (or VISUAL EFFECTS off): the same art standing still (a static glow,
## the noise not read), no embers.

const EDGE_COLOR := Color(0.16, 0.56, 1.0)          # the podium's edge while the outfit is worn
const POOL_COLOR := Color(0.22, 0.5, 1.0, 0.6)       # the light pool round the podium
const EMBERS := 10
## [mask, size (m), offset (m: right, up, toward the camera from the hero's feet), strength,
## rise speed, wobble] of each quad.
const LAYERS := {
	"AuraWolf": ["res://assets/textures/aura_wolf.png", Vector2(1.3, 1.3), Vector3(0.58, 1.58, -0.75), 1.45, 0.16, 0.022],
	"AuraFlames": ["res://assets/textures/aura_flames.png", Vector2(1.35, 2.3), Vector3(0.0, 1.12, -0.42), 0.85, 0.32, 0.035],
}
## The wolf in the group's line-up (Lobby._sync_lineup, set_lineup): [size, offset], smaller and
## closer to the hero, so it rises over his shoulder and stays clear of the member beside him.
const LINEUP_WOLF := [Vector2(1.0, 1.0), Vector3(0.24, 1.56, -0.8)]
const NOISE := "res://assets/textures/aura_noise.png"
const SHADER := """
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled, skip_vertex_transform;
uniform sampler2D art : hint_default_black, filter_linear_mipmap, repeat_disable;
uniform sampler2D noise : hint_default_black, filter_linear_mipmap, repeat_enable;
uniform vec3 deep : source_color = vec3(0.02, 0.16, 0.70);
uniform vec3 mid : source_color = vec3(0.10, 0.55, 1.00);
uniform vec3 core : source_color = vec3(0.80, 0.96, 1.00);
uniform vec3 offset = vec3(0.0);
uniform float strength = 1.0;
uniform float flow = 1.0;
uniform float rise = 0.3;
uniform float wobble = 0.03;
void vertex() {
	// the quad's centre: from the node's origin along the camera's right, the world's up and the
	// camera's horizontal back; then the quad faces the camera (view space)
	float sc = length(MODEL_MATRIX[0].xyz);
	vec3 right = normalize(INV_VIEW_MATRIX[0].xyz);
	vec3 back = INV_VIEW_MATRIX[2].xyz;
	back = normalize(vec3(back.x, 0.0, back.z) + vec3(0.0, 0.0, 1e-4));
	vec3 centre = MODEL_MATRIX[3].xyz + (right * offset.x + vec3(0.0, offset.y, 0.0) + back * offset.z) * sc;
	VERTEX = (VIEW_MATRIX * vec4(centre, 1.0)).xyz + vec3(VERTEX.xy * sc, 0.0);
	NORMAL = vec3(0.0, 0.0, 1.0);
}
void fragment() {
	vec2 uv = UV;
	float flick = 1.0;
	if (flow > 0.0) {
		float t = fract(TIME * rise * flow);
		vec2 n = texture(noise, UV * vec2(1.3, 0.9) + vec2(0.0, t)).rg - 0.5;
		uv += n * wobble * (0.35 + 1.0 - UV.y);
		flick = 0.7 + 0.6 * texture(noise, UV * vec2(2.1, 1.4) + vec2(0.37, fract(t * 1.7))).b;
	}
	float i = texture(art, uv).r * flick;
	vec3 c = mix(deep, mid, smoothstep(0.12, 0.57, i));
	c = mix(c, core, smoothstep(0.72, 1.0, i));
	ALBEDO = c * i * strength;
}
"""

static var _shader: Shader
var _quads: Array[MeshInstance3D] = []
var _embers: GPUParticles3D
var _animated := true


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
		mat.set_shader_parameter("offset", l[2])
		mat.set_shader_parameter("strength", l[3])
		mat.set_shader_parameter("rise", l[4])
		mat.set_shader_parameter("wobble", l[5])
		var mi := MeshInstance3D.new()
		mi.name = key
		mi.mesh = q
		mi.material_override = mat
		mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		# the shader moves the quad up to 2.5 m from the node: cull with a box that holds it
		mi.custom_aabb = AABB(Vector3(-2.0, -0.5, -2.0), Vector3(4.0, 3.5, 4.0))
		add_child(mi)
		_quads.append(mi)
	_embers = _make_embers()
	add_child(_embers)


## A few blue embers rising round the hero from the podium (GPU particles, built once).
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
	g.colors = PackedColorArray([Color(0.3, 0.7, 1.0, 0.0), Color(0.75, 0.93, 1.0, 1.0), Color(0.2, 0.55, 1.0, 0.7),
		Color(0.1, 0.3, 1.0, 0.0)])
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


## The group's line-up stands (the wolf drawn in beside the hero: LINEUP_WOLF) or the hero is alone
## (LAYERS). Two values set on a change, nothing per frame.
func set_lineup(on: bool) -> void:
	for mi in _quads:
		if mi.name == "AuraWolf":
			var l: Array = LAYERS.AuraWolf
			(mi.mesh as QuadMesh).size = LINEUP_WOLF[0] if on else l[1]
			(mi.material_override as ShaderMaterial).set_shader_parameter("offset", LINEUP_WOLF[1] if on else l[2])
