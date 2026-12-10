class_name BundleBody
extends RefCounted
## A bundle's own body (1.14): one of the characters in assets/character/meshy/, made in Meshy and
## fitted onto OUR skeleton by tools/character/meshy_fit.py: the mesh re-posed and re-proportioned
## onto the bones of character.glb as they are (names, parents, rest rotations AND offsets: our rest
## pose exactly; one skinned mesh, one material). While a bundle with a body is on
## (CharacterModel.BUNDLE_INFO "body": the body's key in the folder's manifest.json), CharacterModel
## wears that mesh on its own skeleton instead of the body and outfit meshes of character.glb (wear).
## The skeleton itself is never changed: every clip poses it as it poses ROOKIE's, so the hit zones,
## the muzzle, the eyes and the capsule are ROOKIE's in every outfit (gameplay does not depend on
## what a fighter wears; tests/body_parity_unit.gd), and the drawn body is where ROOKIE's is:
## - the body's mesh, a MeshInstance3D named as in its GLB (Char_<key>), joins CharacterModel.meshes
##   (the others are hidden): it takes their render layers and shadow setting, the enemy outline goes
##   on it (CharacterModel.outline_mesh_ok) and the lobby's line-up shares its material;
## - a BodyFitModifier on the skeleton fits what the body wears to the clips, drawn only: its bigger
##   shoes on the floor, the gun carried clear of its cargo pockets;
## - another bundle frees the body's mesh and the modifier (take_off).
## Nothing of it runs per frame but that modifier (a few bones' math, no allocation). A body's mesh,
## skin and material (with its maps) load once and are shared by every model wearing it; they go,
## textures and all, once the last model wearing it lets it go (a weak cache: the wardrobe's previews
## and a match's bots keep nothing loaded for the session).
## A body that cannot load leaves the bundle on its outfit in character.glb (ROOKIE when it has none).
## Detail (FAR_LOD_BIAS): in a match on LOW and MEDIUM another fighter's body steps down its levels of
## detail sooner than the player's own.
## Glow (set_glow): a body with a glow map (its manifest entry's "glow", tools/character/meshy_glow.py:
## NIGHT ALPHA's cyan lines) lights it as the outfits light theirs (CharacterModel.glow_wanted: MEDIUM
## and up), in the same one material; on LOW its map is not even loaded.

const DIR := "res://assets/character/meshy/"
const MANIFEST := DIR + "manifest.json"
## The name of a body's mesh: this and its key, as in its GLB.
const PREFIX := "Char_"
## The LOD bias (GeometryInstance3D.lod_bias) of a body worn by a fighter other than the player's own
## in a match on LOW and MEDIUM (lod_bias_for). Each of a body's levels of detail (made at import)
## halves one dense mesh, so its error is bigger than that of the old outfits' many small pieces,
## which step down a few metres away: at the engine's 1.0 a SQUAD's bodies stayed at full detail and
## its frame drew more primitives than today's outfits (tests/perf_bodies.gd: LOW 226k against 171k,
## MEDIUM 499k against 373k). At 0.4 a body steps down at 0.4 times the distance (its outline at most
## about 2.5 px off): LOW 135k, MEDIUM 290k, and still less than half today's draw calls. The
## player's own body, the lobby's and the wardrobe's, and every body on HIGH and up keep full detail.
const FAR_LOD_BIAS := 0.4
## The graphics level from which bots wear the outfits with a body too (HIGH; bot_bundles). On LOW
## and MEDIUM they wear the five old outfits only: their maps are character.glb's, which every model
## holds anyway, while each body brings maps of its own (a SQUAD of bots in bodies held 8 MiB of
## textures more than 1.13's on the phones with the least memory; tests/perf_bodies.gd).
const BOT_BODIES_FROM := 2

## False: every bundle wears its outfit in character.glb (tests of those outfits, tests/bundle_unit.gd:
## NIGHT ALPHA's pieces there are what it wears when its body is off).
static var enabled := true
static var _manifest := {}
static var _manifest_loaded := false
static var _cache := {}             # key -> WeakRef of Data


## What a body brings, shared by every model wearing it.
class Data extends RefCounted:
	var key := ""
	var mesh: Mesh
	var skin: Skin
	var material: Material
	var glow_path := ""             # its glow map (manifest "glow"), "" when it has none
	var glow_energy := 1.0


var model: CharacterModel
## The body worn now ("" = none: the model wears character.glb's meshes).
var key := ""
var data: Data
var _fit: BodyFitModifier           # what the body wears fitted to the clips (scripts/body_fit_modifier.gd)


func _init(on_model: CharacterModel) -> void:
	model = on_model


## The folder's manifest ({} when it is missing or unreadable).
static func manifest() -> Dictionary:
	if not _manifest_loaded:
		_manifest_loaded = true
		if FileAccess.file_exists(MANIFEST):
			var d: Variant = JSON.parse_string(FileAccess.get_file_as_string(MANIFEST))
			if d is Dictionary:
				_manifest = d
	return _manifest


## A body's entry in the manifest ({} for a key it does not list).
static func entry(body_key: String) -> Dictionary:
	if body_key == "":
		return {}
	for e: Variant in manifest().get("characters", []):
		if e is Dictionary and String((e as Dictionary).get("key", "")) == body_key:
			return e
	return {}


## The body a bundle wears ("" = none: its outfit in character.glb; also while bodies are off).
static func key_of(bundle_id: String) -> String:
	if not enabled:
		return ""
	return String(CharacterModel.bundle_info(bundle_id).get("body", ""))


## The outfits a bot may wear on a graphics level (Game.settings.graphics): CharacterModel.BOT_BUNDLES
## from BOT_BODIES_FROM up, those without a body of their own below it (in their order). Arena's
## 1 vs 1 bot and TeamArena's offline bots; a linked match's bots wear TeamArena.BOT_OUTFITS (the same
## list on both phones, whatever their level).
static func bot_bundles(graphics: int) -> Array:
	if graphics >= BOT_BODIES_FROM:
		return CharacterModel.BOT_BUNDLES
	return CharacterModel.BOT_BUNDLES.filter(func(id: String) -> bool:
		return String(CharacterModel.bundle_info(id).get("body", "")) == "")


## A bot's outfit, drawn with `rng` from bot_bundles on that level (one randi, as before 1.14).
static func pick_bot_bundle(rng: RandomNumberGenerator, graphics: int) -> String:
	var ids := bot_bundles(graphics)
	return String(ids[rng.randi() % ids.size()])


## A body's GLB ("" for a key the manifest does not list).
static func glb_path(body_key: String) -> String:
	var e := entry(body_key)
	return DIR + String(e.file) if e.has("file") else ""


## A body's shared data: loaded at its first use, then kept while some model wears it (null when it
## cannot load).
static func load_data(body_key: String) -> Data:
	var wr: WeakRef = _cache.get(body_key)
	var d: Data = (wr.get_ref() as Data) if wr != null else null
	if d != null:
		return d
	var path := glb_path(body_key)
	if path == "" or not ResourceLoader.exists(path):
		return null
	var ps := load(path) as PackedScene
	if ps == null:
		return null
	var inst := ps.instantiate()
	var sks := inst.find_children("*", "Skeleton3D", true, false)
	var mis := inst.find_children("*", "MeshInstance3D", true, false)
	if sks.size() == 1 and mis.size() == 1 and (mis[0] as MeshInstance3D).mesh != null:
		var mi := mis[0] as MeshInstance3D
		d = Data.new()
		d.key = body_key
		d.mesh = mi.mesh
		d.skin = mi.skin
		d.material = mi.get_active_material(0)
		var g: Variant = entry(body_key).get("glow")
		if g is Dictionary and String(g.get("file", "")) != "":
			d.glow_path = DIR + String(g.file)
			d.glow_energy = clampf(float(g.get("energy", 1.0)), 0.0, 8.0)
		_cache[body_key] = weakref(d)
	inst.free()
	return d


## Puts the body on the model (true), or, for "" or a body that cannot load, takes any body off
## (false: the caller dresses it in character.glb's meshes).
func wear(body_key: String) -> bool:
	if body_key == key and key != "":
		return true
	var d := load_data(body_key) if body_key != "" else null
	take_off()
	var sk := model.skeleton
	if d == null or sk == null:
		return false
	_fit = BodyFitModifier.new()
	_fit.setup(model, d)
	sk.add_child(_fit)                  # (after the aim's: the hands and feet go where the aim left them)
	# the body's mesh on our skeleton, with the render layers and shadow the model's meshes have
	var like: MeshInstance3D = null
	for n: String in model.meshes:
		like = model.meshes[n] as MeshInstance3D
		break
	var mi := MeshInstance3D.new()
	mi.name = PREFIX + body_key
	mi.mesh = d.mesh
	mi.skin = d.skin
	sk.add_child(mi)
	mi.skeleton = mi.get_path_to(sk)
	mi.layers = like.layers if like else CharacterModel.LAYER_ACTORS
	mi.cast_shadow = like.cast_shadow if like else GeometryInstance3D.SHADOW_CASTING_SETTING_ON
	mi.lod_bias = lod_bias_for(model)
	var mat := d.material.duplicate() if d.material else StandardMaterial3D.new()
	for n: String in model.meshes:
		(model.meshes[n] as MeshInstance3D).visible = false
	model.meshes[String(mi.name)] = mi
	model._set_surface_mats(mi, [mat])          # (its own copy: the enemy outline changes it per fighter)
	key = body_key
	data = d
	set_glow(CharacterModel.glow_wanted())
	return true


## Frees the body's mesh and its modifier (nothing to do when no body is on).
func take_off() -> void:
	if key == "":
		return
	if _fit != null:
		_fit.active = false
		_fit.queue_free()
		_fit = null
	var n := PREFIX + key
	var mi := model.meshes.get(n) as MeshInstance3D
	model.meshes.erase(n)
	if mi != null:
		mi.visible = false
		mi.queue_free()
	key = ""
	data = null


## The body's mesh on this model (null when none is worn).
func mesh_instance() -> MeshInstance3D:
	return model.meshes.get(PREFIX + key) as MeshInstance3D if key != "" else null


## The LOD bias of a body on this model: FAR_LOD_BIAS on a fighter other than the player's own
## (a bot, a teammate, an opponent, the target dummy) on LOW and MEDIUM; 1 (the engine's) on the
## player's own fighter, on a model that is no fighter's (the lobby, the wardrobe, the line-up, the
## boot's warm-up) and on HIGH and up.
static func lod_bias_for(m: CharacterModel) -> float:
	var f := m.get_parent() as Fighter if m != null else null
	if f == null or f is Player or int(Game.settings.get("graphics", 1)) >= 2:
		return 1.0
	return FAR_LOD_BIAS


## Sets the body's LOD bias again (the arena, when the graphics level changes).
func update_detail() -> void:
	var mi := mesh_instance()
	if mi != null:
		mi.lod_bias = lod_bias_for(model)


## Lights the body's glow map or puts it out (wear, CharacterModel.set_glow), the map loaded only
## while lit: its texels (the trim's own colour) times the entry's energy, added to the light the
## body reflects (on MEDIUM and up the arena's bloom spreads it a little). Nothing to do for a body
## without one.
func set_glow(on: bool) -> void:
	var mi := mesh_instance()
	var m := mi.get_surface_override_material(0) as BaseMaterial3D if mi else null
	if m == null or data == null or data.glow_path == "":
		return
	if not on:
		m.emission_texture = null
	elif m.emission_texture == null and ResourceLoader.exists(data.glow_path):
		m.emission_texture = load(data.glow_path) as Texture2D
	m.emission = Color.WHITE
	m.emission_energy_multiplier = data.glow_energy
	m.emission_operator = BaseMaterial3D.EMISSION_OP_MULTIPLY
	m.emission_enabled = on and m.emission_texture != null


## Lets the maps of the body's material on this model go (the boot's shader warm-up: a map is a
## material parameter, not part of its shader, so the compiled shader stays usable).
func drop_maps() -> void:
	var mi := mesh_instance()
	var m := mi.get_surface_override_material(0) as BaseMaterial3D if mi else null
	if m:
		m.albedo_texture = null
		m.normal_texture = null
		m.roughness_texture = null
		m.metallic_texture = null
		m.emission_texture = null
