class_name ShaderWarmup
extends SubViewport
## Builds the arena (MapBuilder: its floor, walls, props, lights and environment, and a fighter) once in a tiny
## off-screen viewport of its own world while the boot screen is up (Loading), draws it for a few
## frames from a player's spawn and from above, then frees it (an outlined enemy too, the
## legendary outfit and a double-sided body). The renderer (Compatibility) compiles
## a material's shaders the first time it is drawn: on a phone's first match that froze the arena's
## first frames for seconds. The materials stay referenced (`kept`), so their compiled shaders are
## still there when the real arena builds the same ones. Automated runs skip it (Loading); the unit
## tests call finish() at once (tests/bundle_unit.gd).
##
## The skins (an outfit's own textures on its meshes: NIGHT ALPHA's) are warmed at the graphics
## level's glow, on LOW too: with their glow off they are still shaders of their own (their
## emission operator and the gloves' alpha cut are part of the material's shader), which a
## NIGHT ALPHA enemy would otherwise compile in the match. Their textures are not part of the
## shader: finish() lets them go on every level, so none of the outfit's twelve (about 16 MB) stays
## loaded for the session. The bodies (scripts/bundle_body.gd: NIGHT ALPHA's since 1.14, and the
## double-sided ones bots wear too) are shaders of their own as well; their maps go the same way.

const FRAMES := 4                 # frames drawn from each camera
## The outfit whose body warms the double-sided bodies' shader (scripts/bundle_body.gd).
const WARM_OPEN_BODY := "blaze"
static var kept: Array = []       # the warmed materials (their shaders stay compiled)

var _cam: Camera3D
var _map: MapBuilder
var _models: Array[CharacterModel] = []    # every fighter it builds (their skins' textures go in finish())
var _frames := 0
var _t0 := 0


func _ready() -> void:
	name = "ShaderWarmup"
	_t0 = Time.get_ticks_msec()
	own_world_3d = true
	size = Vector2i(160, 90)
	render_target_update_mode = SubViewport.UPDATE_ALWAYS
	var root := Node3D.new()
	add_child(root)
	_map = MapBuilder.new()
	_map.build(root)
	_cam = Camera3D.new()
	_cam.fov = 75.0
	add_child(_cam)
	_cam.global_position = _map.spawn_a + Vector3(0, 1.6, 0)
	_cam.look_at(_map.zone_center + Vector3(0, 1.0, 0), Vector3.UP)
	_cam.current = true
	# A fighter (outfit and gun) in front of that camera, as a match shows one at once.
	var model := CharacterModel.new()
	root.add_child(model)
	model.setup(String(Game.profile.get("bundle", "default")))
	model.global_position = _map.spawn_a + (_map.zone_center - _map.spawn_a).normalized() * 3.0
	_models.append(model)
	# ... and an enemy beside it with the ENEMY OUTLINE (its stencil variants and the hull's shader).
	var foe := CharacterModel.new()
	root.add_child(foe)
	foe.setup(String(Game.profile.get("bundle", "default")))
	foe.set_outline(true)
	foe.global_position = model.global_position + _cam.global_basis.x * 0.8
	_models.append(foe)
	# Looks with shaders of their own on a teammate and an enemy each, unless the player wears them
	# already: the legendary outfit (its body, BundleBody; its skins, glowing or not, when bodies
	# are off) and a body with open sheets (double-sided: BLAZE RUNNER's, the same shader as VOID
	# PHANTOM's and GOLD STRIKE's), which bots wear too.
	var own := String(CharacterModel.bundle_info(String(Game.profile.get("bundle", ""))).id)
	var k := 0
	for id: String in [CharacterModel.LEGENDARY_ID, WARM_OPEN_BODY]:
		if id == own:
			continue
		for i in 2:
			var w := CharacterModel.new()
			root.add_child(w)
			w.setup(id)
			w.set_outline(i == 1)
			w.global_position = model.global_position - _cam.global_basis.x * (0.8 + 0.8 * k)
			_models.append(w)
			k += 1


func _process(_delta: float) -> void:
	_frames += 1
	if _frames == FRAMES:
		_cam.global_position = _map.spawn_b + Vector3(0, 1.6, 0)
		_cam.look_at(_map.zone_center + Vector3(0, 1.0, 0), Vector3.UP)
	elif _frames == FRAMES * 2:
		_cam.global_transform = Transform3D(Basis(Vector3.RIGHT, -PI * 0.5), Vector3(0, 30.0, 0))
	elif _frames >= FRAMES * 3:
		finish()


## Keeps every material drawn (`kept`: their shaders stay compiled), lets the fighters' skins'
## textures go and frees the stage. The skins were drawn for their shaders only; a texture is a
## material parameter, not part of its shader, so they go whatever the glow (on LOW its skins are
## kept unlit: before 1.14 their textures stayed loaded there).
func finish() -> void:
	_keep_materials(self)
	for w in _models:
		if w.bundle_body:
			w.bundle_body.drop_maps()   # (a body's maps go like the skins' textures)
			if w.bundle_body.data:
				kept.erase(w.bundle_body.data.material)   # (the body's material in its GLB is never drawn: its copies are)
		for n: String in (CharacterModel.bundle_def(w.bundle).get("skins", {}) as Dictionary):
			var mi := w.meshes.get(n) as MeshInstance3D
			for i in (mi.mesh.get_surface_count() if mi and mi.mesh else 0):
				var m := mi.get_surface_override_material(i) as BaseMaterial3D
				if m:
					m.albedo_texture = null
					m.emission_texture = null
	Game.mark("shader warm-up: %d materials in %.1f s" % [kept.size(), (Time.get_ticks_msec() - _t0) / 1000.0])
	set_process(false)
	queue_free()


static func _keep_materials(n: Node) -> void:
	if n is GeometryInstance3D:
		var g := n as GeometryInstance3D
		for m: Material in [g.material_override, g.material_overlay]:
			if m and not kept.has(m):
				kept.append(m)
		if n is MeshInstance3D and (n as MeshInstance3D).mesh:
			var mi := n as MeshInstance3D
			for i in mi.mesh.get_surface_count():
				for m: Material in [mi.get_surface_override_material(i), mi.mesh.surface_get_material(i)]:
					if m and not kept.has(m):
						kept.append(m)
	for c in n.get_children():
		_keep_materials(c)
