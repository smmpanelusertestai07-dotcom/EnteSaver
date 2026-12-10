extends Node
## NIGHT ALPHA's aura draws its bright outline round the hero's own STAND TALL as the lobby's camera
## sees it (scripts/lobby_aura.gd, tools/media/make_aura.py). This bakes that silhouette from the
## model: the hero in the outfit where the lobby stands him (on the podium, turned Lobby.MODEL_YAW)
## under the solo view's camera (Lobby.CAM_*), STAND TALL at FRAMES through its loop (it breathes and
## shifts his weight), every triangle he wears projected onto the fire's quad as the aura's shader
## places it (LobbyAura.LAYERS.AuraFlames: in the camera's frame at his distance) and filled into a
## mask SS times the fire's texture (make_aura.FIRE_W x FIRE_H, white inside). Run it again when
## STAND TALL, the outfit or the lobby's camera change (tests/bundle_unit.gd measures the fire's
## outline against the model and fails until then), then make the aura's textures:
##   godot --headless --path . -- --autotest=script:res://tests/aura_silhouette.gd
##   python3 tools/media/make_aura.py
## It writes tools/media/aura_stance.png (kept in git; tools/ is not imported or exported).
## The static functions are the tests' too (bundle_unit._aura_outline).

const OUT := "res://tools/media/aura_stance.png"
const SS := 4
const TEX := Vector2i(256, 512)             # make_aura.FIRE_W, FIRE_H
const FRAMES := [0.0, 1.0, 2.0, 3.0, 4.0, 5.0]


func run(_at: Node) -> int:
	var m := hero(self)
	var cam := camera()
	var size := TEX * SS
	var mask := PackedByteArray()
	mask.resize(size.x * size.y)
	var tris := 0
	for f: float in FRAMES:
		pose(m, f)
		var frame := quad_frame(m, cam)
		for mi in worn(m):
			for s in mi.mesh.get_surface_count():
				var pts := posed(m, mi, s)
				var uv := PackedVector2Array()
				uv.resize(pts.size())
				for v in pts.size():
					uv[v] = to_quad(frame, pts[v]) * Vector2(size)
				var idx: PackedInt32Array = mi.mesh.surface_get_arrays(s)[Mesh.ARRAY_INDEX]
				for i in range(0, idx.size(), 3):
					_fill(mask, size, uv[idx[i]], uv[idx[i + 1]], uv[idx[i + 2]])
					tris += 1
	var img := Image.create_from_data(size.x, size.y, false, Image.FORMAT_L8, mask)
	var err := img.save_png(ProjectSettings.globalize_path(OUT))
	print("aura_silhouette: %d triangles over %d frames -> %s (%d x %d): %s"
		% [tris, FRAMES.size(), OUT, size.x, size.y, error_string(err)])
	m.free()
	return 0 if err == OK else 1


## A model wearing NIGHT ALPHA where the lobby stands its hero (Lobby: on the podium, turned
## MODEL_YAW), STAND TALL playing (pose() sets the time), its animation tree off.
static func hero(parent: Node) -> CharacterModel:
	var m := CharacterModel.new()
	parent.add_child(m)
	m.setup(CharacterModel.LEGENDARY_ID, false)
	m.position = Vector3(0.0, Lobby.PODIUM_TOP, 0.0)
	m.rotation.y = Lobby.MODEL_YAW
	if m.tree:
		m.tree.active = false
	m.anim.play(CharacterModel.STANCE)
	return m


## STAND TALL at t seconds.
static func pose(m: CharacterModel, t: float) -> void:
	m.anim.seek(t, true)


## The solo lobby view's camera (Lobby._main_view with the hero alone, in the middle of the screen).
static func camera() -> Transform3D:
	return Transform3D(Basis(), Vector3(0.0, Lobby.CAM_Y, Lobby.CAM_DIST)).looking_at(Vector3(0.0, Lobby.CAM_LOOK_Y, 0.0))


## The meshes he wears (shown).
static func worn(m: CharacterModel) -> Array[MeshInstance3D]:
	var out: Array[MeshInstance3D] = []
	for n: String in m.meshes:
		var mi := m.meshes[n] as MeshInstance3D
		if mi and mi.visible and mi.skin:
			out.append(mi)
	return out


## The fire's quad as the aura's shader places it for this camera: [the camera's view transform, the
## quad's centre in view space, its size in view space (m: LAYERS' size times the model's scale,
## drawn in by `squash` as he turns side-on)].
static func quad_frame(m: CharacterModel, cam: Transform3D) -> Array:
	var l: Array = LobbyAura.LAYERS.AuraFlames
	var size: Vector2 = l[1]
	var centre: Vector2 = l[2]
	var mt := m.global_transform
	var sc := mt.basis.x.length()
	var right := cam.basis.x.normalized()
	var c := mt.origin + (right * centre.x + Vector3(0.0, centre.y, 0.0)) * sc
	var view := cam.affine_inverse()
	# how square he stands to the camera (level): his front (-Z) against the way to the camera
	var front := Vector2(-mt.basis.z.x, -mt.basis.z.z).normalized()
	var to_cam := Vector2(cam.origin.x - mt.origin.x, cam.origin.z - mt.origin.z).normalized()
	var kx := lerpf(1.0, lerpf(0.62, 1.0, absf(front.dot(to_cam))), float(l[8]))
	return [view, view * c, Vector2(size.x * sc * kx, size.y * sc)]


## Where a point (world) shows on the fire's quad: its UV (0..1 to the right and down).
static func to_quad(frame: Array, p: Vector3) -> Vector2:
	var vp: Vector3 = (frame[0] as Transform3D) * p
	var vc: Vector3 = frame[1]
	var span: Vector2 = frame[2]
	var q := Vector2(vp.x, vp.y) * (vc.z / vp.z) - Vector2(vc.x, vc.y)
	return Vector2(q.x / span.x + 0.5, 0.5 - q.y / span.y)


## The surface's vertices where the skeleton holds them now (world).
static func posed(m: CharacterModel, mi: MeshInstance3D, s: int) -> PackedVector3Array:
	var arr := mi.mesh.surface_get_arrays(s)
	var verts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
	var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
	var weights: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
	var per := bones.size() / maxi(verts.size(), 1)
	var sk := m.skeleton
	var world := sk.global_transform
	var binds: Array[Transform3D] = []
	for b in mi.skin.get_bind_count():
		var bone := mi.skin.get_bind_bone(b)
		if bone < 0:
			bone = sk.find_bone(mi.skin.get_bind_name(b))
		binds.append(world * sk.get_bone_global_pose(bone) * mi.skin.get_bind_pose(b))
	var out := PackedVector3Array()
	out.resize(verts.size())
	for v in verts.size():
		var p := Vector3.ZERO
		var ws := 0.0
		for k in per:
			var w := weights[v * per + k]
			if w > 0.0:
				p += (binds[bones[v * per + k]] * verts[v]) * w
				ws += w
		out[v] = p / ws if ws > 0.0 else world * verts[v]
	return out


## Fills the pixels whose centres the triangle covers (pixel units, either winding).
static func _fill(mask: PackedByteArray, size: Vector2i, a: Vector2, b: Vector2, c: Vector2) -> void:
	var y0 := maxi(int(ceil(minf(a.y, minf(b.y, c.y)) - 0.5)), 0)
	var y1 := mini(int(floor(maxf(a.y, maxf(b.y, c.y)) - 0.5)), size.y - 1)
	for y in range(y0, y1 + 1):
		var span := row_span(a, b, c, y + 0.5)
		var x0 := maxi(int(ceil(span.x - 0.5)), 0)
		var x1 := mini(int(floor(span.y - 0.5)), size.x - 1)
		var row := y * size.x
		for x in range(x0, x1 + 1):
			mask[row + x] = 255


## Where the triangle crosses the line at height py: (from x, to x), or (INF, -INF) if it does not.
static func row_span(a: Vector2, b: Vector2, c: Vector2, py: float) -> Vector2:
	var lo := INF
	var hi := -INF
	for e in 3:
		var p: Vector2 = a if e == 0 else (b if e == 1 else c)
		var q: Vector2 = b if e == 0 else (c if e == 1 else a)
		if (p.y <= py and q.y >= py) or (q.y <= py and p.y >= py):
			if is_equal_approx(p.y, q.y):
				lo = minf(lo, minf(p.x, q.x))
				hi = maxf(hi, maxf(p.x, q.x))
			else:
				var x := p.x + (q.x - p.x) * (py - p.y) / (q.y - p.y)
				lo = minf(lo, x)
				hi = maxf(hi, x)
	return Vector2(lo, hi)
