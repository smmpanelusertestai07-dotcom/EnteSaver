extends Node
## The hero's body, face and hair on every outfit, for visual QA of the character pipeline
## (tools/character): no poke-through in the rest pose, while turning round and in the clips.
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_hero.gd
## h_face_*   the face and hair close up (the hero's own outfit: ROOKIE), front / three-quarter /
##            side / back, in a lobby-like light (a warm key in front, a cool rim and a warm rim
##            behind, a soft fill, the lobby's light on his face)
## h_turn_*   every outfit (three a picture) turned like the wardrobe's turntable: 0, 90, 180, 270
## h_pose_*   every outfit (three a picture) in a frame of each clip that bends the body most
##            (seen from the front-left and from the back-right)
## h_waist_*  every outfit's waist close up (where the top's hem meets the trousers) in the lobby's
##            idle (LW_HERO_WAIST_CLIP=<clip> or "rest" for another frame), from the front, the side
##            and the back
## LW_HERO_PARTS=face,turn,pose,waist picks the parts (default: all). Returns 0 (pictures only).

const POSES := [["lobby_idle", 1.0], ["idle", 0.0], ["run_fwd", 0.2], ["crouch_idle", 0.0],
	["crouch_fwd", 0.3], ["prone_idle", 0.0], ["death", 1.2], ["victory", 0.5], ["throw", 0.43],
	["reload", 0.45], ["sprint_fwd", 0.4], ["jump_air", 0.3]]
const NO_GUN := ["lobby_idle", "victory", "throw", "death"]
const FOLLOW := ["reload", "sprint_fwd"]

var _world: Node3D
var _cam: Camera3D


func run(at: Node) -> int:
	var parts := OS.get_environment("LW_HERO_PARTS")
	if parts == "":
		parts = "face,turn,pose,waist"
	get_tree().current_scene.queue_free()
	await at.wait(0.2)
	_build_world()
	var ids: Array[String] = []
	for b: Dictionary in CharacterModel.manifest().get("bundles", []):
		ids.append(String(b.get("id", "")))
	if "face" in parts:
		await _faces(at)
	if "waist" in parts:
		for id in ids:
			await _waist(at, id)
	for g in range(0, ids.size(), 3):
		var group := ids.slice(g, g + 3)
		var models := _row(group)
		await at.wait(0.6)
		if "turn" in parts:
			for k in 4:
				for m in models:
					_freeze(m, "lobby_idle", 1.0)
					m.rotation.y = PI + PI * 0.5 * k      # (the model faces -Z: PI shows its front)
				_frame(1.0, 0.95, 4.3)
				await at.wait(0.35)
				await at.shot("h_turn_%s_%03d" % ["_".join(group), 90 * k])
		if "pose" in parts:
			for p: Array in POSES:
				for view in 2:
					for m in models:
						m.rotation.y = PI - 0.55 if view == 0 else 0.55
						_freeze(m, String(p[0]), float(p[1]))
					var low := String(p[0]) in ["prone_idle", "death"]
					_frame(0.45 if low else 1.0, 0.3 if low else 0.9, 4.6 if low else 4.3)
					await at.wait(0.3)
					await at.shot("h_pose_%s_%s_%s" % ["_".join(group), p[0], "front" if view == 0 else "back"])
		for m in models:
			m.queue_free()
		await at.wait(0.2)
	return 0


## A stage with the lobby's kind of light: a warm key in front (from the right), a cool rim from
## behind on the left and a warm one on the right, a soft fill, a sunset-grey background.
func _build_world() -> void:
	_world = Node3D.new()
	add_child(_world)
	var env := WorldEnvironment.new()
	var e := Environment.new()
	e.background_mode = Environment.BG_COLOR
	e.background_color = Color(0.22, 0.2, 0.28)
	e.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	e.ambient_light_color = Color(0.58, 0.5, 0.62)
	e.ambient_light_energy = 0.4
	e.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	e.tonemap_white = 4.0
	env.environment = e
	_world.add_child(env)
	for l: Array in [[Vector3(3.1, 4.0, 2.7), 2.5, Color(1.0, 0.9, 0.8), Vector3(0, 1.0, 0)],
			[Vector3(-2.6, 3.0, -2.6), 6.0, Color(0.3, 0.72, 1.0), Vector3(0, 1.25, 0)],
			[Vector3(2.8, 2.6, -2.4), 5.0, Color(1.0, 0.55, 0.25), Vector3(0, 1.2, 0)]]:
		var s := SpotLight3D.new()
		s.position = l[0]
		s.light_energy = float(l[1])
		s.light_color = l[2]
		s.spot_range = 14.0
		s.spot_angle = 40.0
		_world.add_child(s)
		s.look_at(l[3])
	var fill := OmniLight3D.new()
	fill.position = Vector3(-1.5, 1.6, 3.0)
	fill.light_energy = 0.5
	fill.omni_range = 8.0
	fill.light_color = Color(0.75, 0.8, 1.0)
	_world.add_child(fill)
	# the lobby's light on the hero's face (Lobby.face_light), for a hero standing on the floor here
	var face := Lobby.face_light()
	face.position.y -= Lobby.PODIUM_TOP
	_world.add_child(face)
	var floor_mi := MeshInstance3D.new()
	var pm := PlaneMesh.new()
	pm.size = Vector2(12, 12)
	floor_mi.mesh = pm
	var fm := StandardMaterial3D.new()
	fm.albedo_color = Color(0.3, 0.28, 0.3)
	floor_mi.material_override = fm
	_world.add_child(floor_mi)
	_cam = Camera3D.new()
	_cam.fov = 30.0
	_world.add_child(_cam)
	_cam.current = true


func _row(group: Array) -> Array[CharacterModel]:
	var out: Array[CharacterModel] = []
	for i in group.size():
		var m := CharacterModel.new()
		_world.add_child(m)
		m.setup(String(group[i]), true)
		m.equip_weapon("weapon_ar")
		m.position = Vector3((i - (group.size() - 1) * 0.5) * 1.25, 0, 0)
		out.append(m)
	return out


func _frame(look_y: float, cam_y: float, dist: float) -> void:
	_cam.position = Vector3(0, cam_y + 0.25, dist)
	_cam.look_at(Vector3(0, look_y, 0))


## The clip's frame at t, held (the animation tree off), the gun where the game puts it.
func _freeze(m: CharacterModel, clip: String, t: float) -> void:
	if not m.anim.has_animation(clip):
		clip = "idle"
	m.set_aim(0.0, -m.global_basis.z)
	m.tree.active = false
	m.anim.play(clip)
	m.anim.seek(t, true)
	m.anim.pause()
	m._hand_follow = 1.0 if clip in FOLLOW else 0.0
	if m.weapon_node:
		m.weapon_node.visible = not clip in NO_GUN


func _faces(at: Node) -> void:
	var m := CharacterModel.new()
	_world.add_child(m)
	m.setup("default", false)
	await at.wait(0.5)
	_freeze(m, "lobby_idle", 1.0)
	var head := m.bone_position("head") + Vector3.UP * 0.06
	_cam.fov = 22.0
	for v: Array in [["front", PI], ["three_quarter", PI - 0.6], ["side", PI * 0.5], ["back", 0.3]]:
		m.rotation.y = float(v[1])
		await at.wait(0.25)
		head = m.bone_position("head") + Vector3.UP * 0.06
		_cam.position = head + Vector3(0, 0.03, 1.05)
		_cam.look_at(head)
		await at.wait(0.25)
		await at.shot("h_face_" + String(v[0]))
	_cam.fov = 30.0
	m.queue_free()
	await at.wait(0.2)


func _waist(at: Node, id: String) -> void:
	var m := CharacterModel.new()
	_world.add_child(m)
	m.setup(id, false)
	await at.wait(0.4)
	var clip := OS.get_environment("LW_HERO_WAIST_CLIP")
	if clip == "rest":
		_freeze(m, "idle", 0.0)
		m.anim.stop()
		m.skeleton.reset_bone_poses()
	else:
		_freeze(m, clip if clip != "" else "lobby_idle", 1.0)
	_cam.fov = 22.0
	for v: Array in [["front", PI - 0.3], ["side", PI * 0.5], ["back", 0.3]]:
		m.rotation.y = float(v[1])
		await at.wait(0.2)
		var waist := m.bone_position("pelvis") + Vector3.UP * 0.08
		_cam.position = waist + Vector3(0, 0.1, 1.2)
		_cam.look_at(waist)
		await at.wait(0.2)
		await at.shot("h_waist_%s_%s" % [id, v[0]])
	_cam.fov = 30.0
	m.queue_free()
	await at.wait(0.2)
