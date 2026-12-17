class_name Lobby
extends Node3D
## Lobby: our character large on a lit hexagonal podium in a container yard at sunset (cheap
## 3D: a few boxes and props, fog, one shadowed light), in the middle; drag on it to turn it.
## UI in the reference lobby's layout (original art; COINS are bought on the COINS page, there is no store):
## the player card (profile picture, name + EDIT, level, XP line: a tap opens PROFILE) top-left, the
## two WALLETS right of it (WalletBar: COINS and DIAMONDS on the game's server, "--" while it cannot
## be reached; a tap opens the COINS page, scripts/lobby_coins.gd) with the server's one-line notice
## under them (LobbyNotice: an update needed, a maintenance, the owner's notice);
## the logo, the ping chip, FRIENDS and the settings gear top-right; the bar of main buttons
## bottom-left (WARDROBE, PROFILE; the players online are FRIENDS' PLAYERS tab, top-right and ADD);
## bottom-right the MODE CARD over the big START: the mode's name in yellow caps (LONE WOLF,
## TRAINING GROUND) over the arena's name in light grey (TRAINING GROUND with the bot's level:
## mode_line), and at its right end, behind a thin divider, the TEAM-TYPE icon (SizeBoxButton: one
## figure SOLO, two DUO, four SQUAD, two facing each other with VS DUEL). A tap on the card opens
## the mode page (SELECT MODE, LobbyDialogs.select_mode: the modes as picture cards, CUSTOM ROOM,
## PLAY WITHOUT INTERNET, TRAINING = the target dummy at once, HOW TO PLAY); a tap on the icon opens
## the TEAM box just above the card (LobbyDialogs.open_size_box: LONE WOLF SOLO / DUO / SQUAD /
## DUEL with the group's rows: the group code, JOIN BY CODE, FILL EMPTY PLACES; TRAINING GROUND
## SOLO / DUO / SQUAD and the bot's level). START plays the card's mode and team type (start_route):
## TRAINING GROUND shows the match loading overlay (Loading.start_match) and enters the arena (DUO /
## SQUAD: the player and bot teammates against bots, TeamArena.offline_match); LONE WOLF SOLO
## searches for a random player (QUICK MATCH, scripts/net_match.gd; not from a group: START is
## dimmed, SOLO PLAYS WITHOUT A GROUP), DUEL plays the friend in a group of two (start_duel; with no
## friend in the group START is dimmed with INVITE A FRIEND TO DUEL and a tap opens the social
## panel's friends), DUO / SQUAD the group's match or search (Cloud.group_start, real players only,
## design/GROUPS.txt). A dimmed START (start_gate) says why on it and a tap shows the way on. A
## search has no popup: the search tab
## (SearchTab, scripts/lobby_search.gd) drops from the top centre with the time searched and a
## cancel X, START turns into the greyed MATCHING... plate, and the lobby stays usable (a tap on the
## mode card says CANCEL THE SEARCH FIRST; the match found closes whatever window is open). In
## LONE WOLF the right-hand social panel (LobbySocial) invites online friends into a group of up to
## 4; in a group the TEAM bar under the player card (LobbyTeam, scripts/lobby_team.gd) opens the
## TEAM panel, and the group stands in the LINE-UP (show_group_members): everyone in one row facing
## the camera, the hero in front a little left of the middle, the others beside him, each on his own
## round platform with a ring in his colour and his name plate under his feet (the leader's crown,
## a ready tick, the mic), ADD on the right while a place is free; only the leader's START works (a member
## sees GroupWaitLeader "WAITING FOR <LEADER> TO START" in its place). WARDROBE opens the outfit picker
## (every outfit free: item cards, preview on the podium, EQUIP / BACK). CUSTOM HUD and HOW TO PLAY
## are in SETTINGS (the gear).
## This file has the 3D stage, the top bar, the bottom bar, the mode card, START, the settings
## panel and input. Four parts have their own files: helpers the lobby makes, which build under
## `ui` and reach back through their `lobby`: LobbyDialogs (`dialogs`: the popup frame, SELECT
## MODE, the TEAM box, the name editor, the quit dialog), LobbyFriends (`friends`: FRIENDS and its
## PLAYERS, custom rooms, the net signals), LobbyWardrobe (`wardrobe_ui`: WARDROBE),
## LobbyProfile (`profile_ui`: PROFILE and another player's card) and LobbyTeam (`team`: the TEAM
## bar and its invites).
## Node names used by the screenshot walkthrough and the tests: StartButton (StartReason: the
## dimmed START's why), ModeCard (ModeName, ModeFormat: the second line, SizeBoxButton), BottomBar,
## BundlesButton (WARDROBE), ProfileButton, FriendsButton (FRIENDS: the unread
## badge), SettingsButton, Bundle_<id>, EquipButton, GroupWaitLeader, MatchingPlate, SearchLayer
## with SearchTab (SearchLine, SearchTimer, SearchPlayers, SearchCancel), AddFriendButton (ADD); 3D:
## HexPodium (Podium, PodiumEdge, PodiumPool), YardEmblem, LineUp with Platform_<0..3> (each: Disc,
## Ring, TopRing, Pool), GroupMembers with MemberLight_<1..3> and GroupModel_<1..3> (CharacterModel),
## each with NamePlate and, on the leader, LeaderMark (data: the 2D plates HeroPlate and
## MemberPlate_<1..3>, scripts/lobby_plate.gd, show them under the feet).

const PODIUM_TOP := 0.24
## The hexagonal podium stands this far behind the hero (he is near its front, as in the owner's
## concept): the solo view's low camera then sees its glowing front edge under his feet.
const PODIUM_BACK := 0.4
## The podium's edge (amber like the UI accent, kept within 0..1: the Compatibility renderer clamps
## brighter colours per channel, which turned an "HDR" amber into yellow-lime) and its light pool.
const PODIUM_EDGE := Color(1.0, 0.68, 0.05)
const PODIUM_POOL := Color(1.0, 0.55, 0.25, 0.55)
## The warm rim light behind the hero's left side (RimLight2; the other, RimLight, is cyan): with an
## aura it turns cyan too (LobbyAura.RIM_COLOR: the fire lights both his sides).
const RIM2_COLOR := Color(1.0, 0.55, 0.25)
## Camera: distance and heights of the main and wardrobe views; the x offset is worked out per
## screen aspect so the character stands at HERO_X (main) / WARD_X (wardrobe) of the width. The main
## view (since 1.14, the owner's concept): the hero fills about 85% of the screen's height (his hair
## at about 7% from the top, under the top bar's middle; his soles at about 91%, on the podium above
## the bottom bar), the camera a little below his chest, about 0.7 m over his soles, looking
## slightly up at him.
const CAM_DIST := 3.18
const CAM_Y := 0.95
const CAM_LOOK_Y := 1.1
const CAM_WARD_DIST := 3.75
const CAM_WARD_Y := 1.0
const CAM_WARD_LOOK_Y := 1.13
const CAM_FOV := 38.0
const HERO_X := 0.5
const WARD_X := 0.78
const MODEL_YAW := PI - 0.12          # nearly square to the camera, as in the concept
## The group's LINE-UP (GROUPS.txt 1, the reference's team lobby and the owner's concept of it): with
## members in the group everyone stands in ONE ROW facing the camera, each on his own round platform
## with a glowing ring in a member colour (node LineUp: Platform_0 the hero's in HERO_RING blue,
## Platform_<n> member spot n's in MEMBER_COLORS[n - 1]), the name plates under the feet. The hero
## stays where he stands alone (x = 0), on the front platform: the largest on screen; the camera
## (CAM_GROUP_*) puts him at HERO_X_GROUP of the width, a little left of the middle, and frames the
## row clear of the bars, the mode card and START at 16:9 and wider. The hexagonal podium gives way
## to the round platforms while the row stands (it is back for the wardrobe's view and alone); the
## platforms are low discs (LINEUP_TOP: everyone's feet, the hero's too while the row stands).
## MEMBER_SPOTS in the order they fill: the first member beside the hero on his right, the second
## on his left, the third further right; a little behind the hero (the outer one a bit further),
## a touch smaller, each turned a little toward the middle (MEMBER_YAWS). A free place stays empty
## (no "+" plate on the stage); ADD on the right edge fills it.
const LINEUP_TOP := 0.1
const MEMBER_SCALE := 0.97
const MEMBER_SPOTS := [Vector3(1.05, LINEUP_TOP, -0.75), Vector3(-1.17, LINEUP_TOP, -0.75), Vector3(2.27, LINEUP_TOP, -1.2)]
const MEMBER_YAWS := [PI - 0.14, PI + 0.3, PI - 0.36]
## The member spots' ring colours: purple, orange, yellow (a full row reads orange, blue, purple,
## yellow from the left); the hero's ring is blue. Kept within 0..1 (the renderer clamps brighter).
const MEMBER_COLORS := [Color(0.7, 0.32, 1.0), Color(1.0, 0.45, 0.08), Color(1.0, 0.8, 0.1)]
const HERO_RING := Color(0.16, 0.58, 1.0)
const PLATFORM_R := 0.54              # the hero's round platform (radius, m)
const PLATFORM_R_MEMBER := 0.5        # a member's
const HERO_X_GROUP := 0.42
const CAM_GROUP_DIST := 3.9
const CAM_GROUP_Y := 0.96
const CAM_GROUP_LOOK_Y := 0.84
## The narrowest screen (width / height) that sees the row from CAM_GROUP_DIST: a narrower one sees
## less to the sides, so the camera steps back in proportion (a 16:9 phone a little, so the row
## stands clear above the mode card; a 4:3 tablet more, the far member still in frame).
const CAM_GROUP_ASPECT := 2.0
## The key light's cone and the fill light: [alone, in the line-up]. The row widens the key's cone so
## its outer members stand in it too, and moves the fill in front of the row's middle, reaching the
## far one (the same lights, set on a change: _sync_lineup).
const KEY_ANGLE := [28.0, 38.0]
const FILL_POS := [Vector3(-1.6, 1.5, 2.6), Vector3(0.5, 1.6, 2.9)]
const FILL_RANGE := [6.0, 7.5]
## The hero's face (1.14): a soft warm light from in front, a little over his eyes, on his head and
## shoulders only (a narrow cone, no shadow): his face reads in the lobby and the key, high on his
## right, leaves no dark eye sockets. The line-up's members stand outside it (face_light).
const FACE_LIGHT_POS := Vector3(0.45, 2.25, 2.7)
const FACE_LIGHT_AT := Vector3(0.0, PODIUM_TOP + 1.63, 0.0)
const FACE_LIGHT_ANGLE := 9.0
const FACE_LIGHT_ENERGY := 0.9
## Each member stands in a light of his ring colour (the owner's concept: an orange, a purple, a
## yellow edge down each one's side): MemberLight_<n> (GroupMembers), a spot at chest height behind
## him on his outer side (MEMBER_LIGHT: its offset from his spot, x outward, then energy, cone,
## range), aimed at his middle: a coloured edge along his shoulder, arm and side. It lights him
## alone: his meshes carry the layer bit MEMBER_LIGHT_BIT << (n - 1) besides their own and the
## light's cull mask is that bit, so the floor, the hero and the others never take it and his
## surfaces stay within the renderer's 4 spot lights (the key, the two rims, his own). Built once,
## unshadowed, shown while his place is taken (with GroupMembers: not under the wardrobe), off on
## LOW (_sync_member_lights).
const MEMBER_LIGHT_BIT := 1 << 16
const MEMBER_LIGHT := [Vector3(1.1, 1.35, -0.75), 12.0, 40.0, 4.0]
const SKYLINE := "res://assets/ui/lobby_skyline.png"
## The art each mode shows (mode card, SELECT MODE): [texture, the part of it to show]. LONE
## WOLF is the two fighters facing off, TRAINING GROUND our hero aiming at a far-off target.
const MODE_ART := {
	"training": ["keyart_clean.jpg", Rect2(380, 150, 1320, 660)],
	"lonewolf": ["mode_lonewolf.jpg", Rect2(0, 30, 640, 320)],
}

var model: CharacterModel
var camera: Camera3D
## The podium's glowing edge and its light pool on the floor: amber, or the blue of an outfit with
## an aura while the hero wears it (wear).
var podium_edge: MeshInstance3D
var podium_pool: MeshInstance3D
## The aura of the outfit the hero wears (LobbyAura, on his model; made the first time one is worn).
var aura: LobbyAura
var ui: CanvasLayer
var start_btn: Button
## The mode card above START (node ModeCard: opens SELECT MODE) and what follows the mode.
var mode_card: Button
var _mode_label: Label
var _mode_sub: Label
## The lobby's parts in their own files (see above).
var dialogs := LobbyDialogs.new(self)
var friends := LobbyFriends.new(self)
var wardrobe_ui := LobbyWardrobe.new(self)
var profile_ui := LobbyProfile.new(self)
var team := LobbyTeam.new(self)
var social := LobbySocial.new(self)       # the right-hand social panel and its arrow tab (scripts/lobby_social.gd)
## The open popup, the wardrobe layer while it is open and the outfit it previews: the parts keep
## them, the screenshot tours read them here.
var _modal: Control:
	get:
		return dialogs.modal
var wardrobe: Control:
	get:
		return wardrobe_ui.layer
@warning_ignore("unused_private_class_variable")
var _preview_bundle: String:
	get:
		return wardrobe_ui.preview_bundle
var _main_ui: Control
var _drag_index := -1
var _idle_t := 0.0
## The hero's turn by a drag, kept while the game runs (the reference keeps the view's angle when
## you come back from a match); it does not swing back by itself.
static var hero_yaw := MODEL_YAW
var _name_label: Label
var _avatar_view: Control
var _time := 0.0
var _cam_t := 1.0
var _cam_from_pos := Vector3(0, CAM_Y, CAM_DIST)
var _cam_from_look := Vector3(0, CAM_LOOK_Y, 0)
var _cam_to_pos := Vector3(0, CAM_Y, CAM_DIST)
var _cam_to_look := Vector3(0, CAM_LOOK_Y, 0)
## [3D scale, MSAA] for LOW, MEDIUM, HIGH, EXTREME. MEDIUM (what AUTO picks on most phones) keeps
## 2x MSAA: the stage is static and light (~150 draw calls) and without it the hero's outline
## shows jagged steps on a phone; LOW has no MSAA but gets FXAA (_apply_quality).
const STAGE_QUALITY := [[0.85, Viewport.MSAA_DISABLED], [1.0, Viewport.MSAA_2X], [1.0, Viewport.MSAA_2X],
	[1.0, Viewport.MSAA_4X]]

var _vp_msaa := Viewport.MSAA_DISABLED
var _vp_scale := 1.0
var _vp_ssaa := Viewport.SCREEN_SPACE_AA_DISABLED
## The group's other members in the line-up: the node GroupMembers, id -> CharacterModel, id -> spot.
var group_view: Node3D
var _member_models := {}
var _member_slot := {}
## The hexagonal podium (HexPodium: its top, edge and light pool) and the line-up's round platforms
## (LineUp: Platform_0 the hero's, Platform_<n> member spot n's); _lineup_on: the row stands now.
var _hex: Node3D
var _lineup: Node3D
var _emblem: Sprite3D                # our emblem on the long container behind (hidden in the line-up)
var _lineup_on := false
var _plat_shown := {}               # Platform_<n> → shown (what _sync_lineup last made it)
var _plat_tweens := {}              # Platform_<n> → its running scale tween
## The 2D name plates (scripts/lobby_plate.gd): the hero's and, by member id, the members'.
var _hero_plate: LobbyPlate
var _member_plates := {}
## ADD (AddFriendButton): hidden while the TEAM box covers its place.
var _add_btn: Button
var _group_gid := ""
## In START's place for a member: WAITING FOR <LEADER> TO START (or the group's search).
var _wait_leader: PanelContainer
var _wait_label: Label
var _gate_t := 0.0
var _gate_member := false
var _gate_leader_name := ""
## The search tab (SearchTab, scripts/lobby_search.gd) on its own layer over the lobby's windows,
## and the plate that stands in START's place while a search runs.
var search_tab: SearchTab
var _search_layer: CanvasLayer
## While this phone hosts or sits in a CUSTOM ROOM (in_room_now): a small tab at the top centre
## ("IN ROOM n/m") that leads back to the room's page whenever the lobby shows with nothing open
## over it (_follow_room).
var room_tab: Button
var _matching: Button
var _search_was := ""
## The member the leader's DUEL challenge went to (start_duel), "" when none waits: MATCHING...
## stands in START's place until the match loads, or a notice says why not.
var _duel_with := ""


func _ready() -> void:
	Game.team_match = {}             # a team match is set up by START or a team invite, never left over
	Game.practice = false            # the target dummy is the TRAINING button's match only (start_practice)
	_build_stage()
	_build_ui()
	if not bool(Game.profile.get("name_set", false)):
		_edit_name.call_deferred(true)
	Audio.play_music("lobby_music", -4.0)
	Game.mark("lobby ready")
	# Where START is on screen, for the emulator test, once the layout has settled (a method
	# connection is dropped automatically if the lobby is left first).
	get_tree().process_frame.connect(_mark_start, CONNECT_ONE_SHOT | CONNECT_DEFERRED)
	get_viewport().size_changed.connect(_on_viewport_resized)
	Game.settings_changed.connect(_apply_quality)
	# The net services' signals; online presence starts with the lobby.
	friends.on_lobby_ready()


## The graphics setting on the stage, at build and again on every change (settings_changed): 3D
## resolution and anti-aliasing (the stage, about 150-170 draw calls, is a little lighter than the
## arena, so each level gets a bit more than in a match), and from MEDIUM up the glow, the key
## light's shadow and the dust motes (CPU-simulated: LOW and VISUAL EFFECTS off drop them). The
## stage's PerfGovernor only measures the phone for AUTO graphics (no dynamic resolution here).
func _apply_quality() -> void:
	var g := clampi(int(Game.settings.graphics), 0, STAGE_QUALITY.size() - 1)
	var q: Array = STAGE_QUALITY[g]
	var vp := get_viewport()
	vp.scaling_3d_scale = float(q[0])
	vp.msaa_3d = int(q[1]) as Viewport.MSAA
	vp.screen_space_aa = Viewport.SCREEN_SPACE_AA_FXAA if g == 0 else Viewport.SCREEN_SPACE_AA_DISABLED
	var stage_env := get_node_or_null(^"StageEnv") as WorldEnvironment
	if stage_env:
		stage_env.environment.glow_enabled = g >= 1
	var key_light := get_node_or_null(^"KeyLight") as Light3D
	if key_light:
		key_light.shadow_enabled = g >= 1
	var motes := get_node_or_null(^"Motes") as CPUParticles3D
	if motes:
		motes.visible = g >= 1 and bool(Game.settings.visual_effects)
		motes.emitting = motes.visible
	if aura:
		aura.set_quality(g, bool(Game.settings.visual_effects))
	# an outfit's emission (CharacterModel.glow_wanted): off on LOW, on every model on the stage
	for cm: Variant in [model] + _member_models.values():
		if is_instance_valid(cm):
			(cm as CharacterModel).set_glow(g >= 1)
	_sync_member_lights()
	PerfGovernor.attach(self, float(q[0]), false)


## Puts an outfit on the hero (the saved one, or the WARDROBE's preview) with what goes with it on
## the stage: an outfit with an aura (CharacterModel.BUNDLE_INFO) gets it behind the hero and the
## podium's edge and light in its blue; any other outfit, the stage's own amber.
func wear(bundle_id: String) -> void:
	if model == null:
		return
	model.apply_bundle(bundle_id)
	_dress_stage()


func _dress_stage() -> void:
	var on := model != null and bool(CharacterModel.bundle_info(model.bundle).get("aura", false))
	if on and aura == null:
		aura = LobbyAura.new()
		model.add_child(aura)
		var g := clampi(int(Game.settings.graphics), 0, STAGE_QUALITY.size() - 1)
		aura.set_quality(g, bool(Game.settings.visual_effects))
		aura.set_lineup(_lineup_on)
	if aura:
		aura.set_shown(on)
	if podium_edge:
		(podium_edge.material_override as StandardMaterial3D).albedo_color = LobbyAura.EDGE_COLOR if on else PODIUM_EDGE
	if podium_pool:
		(podium_pool.material_override as StandardMaterial3D).albedo_color = LobbyAura.POOL_COLOR if on else PODIUM_POOL
	var rim2 := get_node_or_null(^"RimLight2") as SpotLight3D
	if rim2:
		rim2.light_color = LobbyAura.RIM_COLOR if on else RIM2_COLOR


func _mark_start() -> void:
	Game.mark_ui("start", start_btn, start_btn.size / 2.0)


func _exit_tree() -> void:
	friends.on_lobby_exit()
	profile_ui.on_lobby_exit()
	# the arena sets its own anti-aliasing and 3D scale; hand the viewport back as it was
	var vp := get_viewport()
	if vp:
		vp.msaa_3d = _vp_msaa
		vp.scaling_3d_scale = _vp_scale
		vp.screen_space_aa = _vp_ssaa


## Camera x that puts the character (at x = 0) at `frac` of the screen width on this aspect
## (the camera keeps its vertical field of view, so wider screens see more to the sides).
func _cam_x(frac: float, dist: float) -> float:
	var vs := get_viewport().get_visible_rect().size
	var aspect := vs.x / maxf(vs.y, 1.0)
	return -(frac - 0.5) * 2.0 * tan(deg_to_rad(CAM_FOV * 0.5)) * aspect * dist


## Where the hero stands on the screen: HERO_X alone, HERO_X_GROUP in the line-up.
func hero_x() -> float:
	return HERO_X_GROUP if not _member_models.is_empty() else HERO_X


## The main view: the hero alone (CAM_*), or the line-up's frame (CAM_GROUP_*: further back, a
## little higher, looking a little down, so the whole row and its plates stand clear of the bars).
func _main_view() -> Array:
	if not _member_models.is_empty():
		# (a screen narrower than CAM_GROUP_ASPECT sees less to the sides: the camera steps back)
		var vs := get_viewport().get_visible_rect().size
		var d := CAM_GROUP_DIST * maxf(1.0, CAM_GROUP_ASPECT / (vs.x / maxf(vs.y, 1.0)))
		var gx := _cam_x(HERO_X_GROUP, d)
		return [Vector3(gx, CAM_GROUP_Y, d), Vector3(gx, CAM_GROUP_LOOK_Y, 0.0)]
	var x := _cam_x(HERO_X, CAM_DIST)
	return [Vector3(x, CAM_Y, CAM_DIST), Vector3(x, CAM_LOOK_Y, 0.0)]


## The light on the hero's face (FACE_LIGHT_*): aimed at his face on the podium (a few cm lower on
## the line-up's platform, still well inside the cone).
static func face_light() -> SpotLight3D:
	var l := SpotLight3D.new()
	l.name = "FaceLight"
	l.light_energy = FACE_LIGHT_ENERGY
	l.light_color = Color(1.0, 0.93, 0.85)
	l.light_specular = 0.3
	l.spot_range = 5.0
	l.spot_angle = FACE_LIGHT_ANGLE
	l.spot_angle_attenuation = 1.6
	l.shadow_enabled = false
	l.transform = Transform3D(Basis.looking_at(FACE_LIGHT_AT - FACE_LIGHT_POS), FACE_LIGHT_POS)
	return l


func _ward_view() -> Array:
	var x := _cam_x(WARD_X, CAM_WARD_DIST)
	return [Vector3(x, CAM_WARD_Y, CAM_WARD_DIST), Vector3(x, CAM_WARD_LOOK_Y, 0.0)]


func _on_viewport_resized() -> void:
	if camera == null:
		return
	var v := _ward_view() if wardrobe else _main_view()
	_cam_to_pos = v[0]
	_cam_to_look = v[1]
	if _cam_t >= 1.0:
		camera.position = _cam_to_pos
		camera.look_at(_cam_to_look)


# ---------------------------------------------------------------- 3D stage

func _build_stage() -> void:
	var vp := get_viewport()
	_vp_msaa = vp.msaa_3d
	_vp_ssaa = vp.screen_space_aa
	_vp_scale = vp.scaling_3d_scale
	var env := WorldEnvironment.new()
	env.name = "StageEnv"
	var e := Environment.new()
	e.background_mode = Environment.BG_SKY
	var sky := Sky.new()
	var sm := ProceduralSkyMaterial.new()
	sm.sky_top_color = Color(0.12, 0.04, 0.32)          # a warm purple dusk over an orange-pink horizon
	sm.sky_horizon_color = Color(1.0, 0.46, 0.32)
	sm.sky_curve = 0.11
	sm.sky_energy_multiplier = 1.0
	sm.ground_horizon_color = Color(0.40, 0.24, 0.24)
	sm.ground_bottom_color = Color(0.05, 0.04, 0.05)
	sm.sun_angle_max = 30.0
	sm.sun_curve = 0.1
	sky.sky_material = sm
	e.sky = sky
	e.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	e.ambient_light_color = Color(0.58, 0.5, 0.62)
	e.ambient_light_energy = 0.34          # low, so white fabric keeps its folds and shading
	e.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	e.tonemap_exposure = 0.95
	e.tonemap_white = 4.0                 # roll off highlights (white outfits) instead of clipping
	e.glow_intensity = 0.55               # glow on from MEDIUM (_apply_quality)
	e.glow_bloom = 0.06
	e.glow_hdr_threshold = 1.0
	e.fog_enabled = true
	e.fog_light_color = Color(0.86, 0.58, 0.5)
	e.fog_density = 0.0045
	e.adjustment_enabled = true
	e.adjustment_contrast = 1.1
	e.adjustment_saturation = 1.18
	e.fog_sky_affect = 0.0
	env.environment = e
	add_child(env)
	var sun := DirectionalLight3D.new()
	sun.light_color = Color(1.0, 0.62, 0.38)
	sun.light_energy = 1.1
	sun.shadow_enabled = false
	add_child(sun)
	# low sun behind the yard, to the right: backlight + the sky's sun disc
	sun.look_at(Vector3(-0.85, -0.17, 1.0))
	# Ground: polished concrete.
	var floor_m := StandardMaterial3D.new()
	floor_m.albedo_color = Color(0.30, 0.28, 0.29)
	floor_m.roughness = 0.62
	floor_m.metallic = 0.15
	var ft := UI.texture("res://assets/textures/floor_concrete.png")
	if ft:
		floor_m.albedo_texture = ft
		floor_m.uv1_scale = Vector3(42, 42, 1)      # about 5.7 m per tile on the 240 m plane
		var fn := UI.texture("res://assets/textures/floor_concrete_n.png")
		if fn:
			floor_m.normal_enabled = true
			floor_m.normal_texture = fn
			floor_m.normal_scale = 0.35        # polished concrete, not rippled sand
	var floor_mi := MeshInstance3D.new()
	var pm := PlaneMesh.new()
	pm.size = Vector2(240, 240)            # reaches under the skyline card on the horizon
	floor_mi.mesh = pm
	floor_mi.material_override = floor_m
	add_child(floor_mi)
	_build_podium()
	_build_lineup()
	_build_backdrop()
	_build_motes()
	# Character.
	model = CharacterModel.new()
	add_child(model)
	model.position = Vector3(0, PODIUM_TOP, 0)
	model.rotation.y = hero_yaw
	model.setup(String(Game.profile.bundle), false)
	model.pose_choice = Game.lobby_pose_clip(String(Game.profile.lobby_pose))    # WARDROBE > LOBBY POSE ("" = STAND TALL)
	model.play_lobby(true)          # the hero also cheers now and then (not under an aura: has_aura)
	_dress_stage()
	group_view = Node3D.new()
	group_view.name = "GroupMembers"
	add_child(group_view)
	_build_member_lights()
	# Lights: warm key from the side with the only shadow (a gradient across the body), cool +
	# warm rims, soft fill.
	var key := SpotLight3D.new()
	key.name = "KeyLight"                 # its shadow from MEDIUM (_apply_quality)
	key.position = Vector3(3.1, 4.0, 2.7)
	key.light_energy = 2.5
	key.spot_range = 12.0
	key.spot_angle = KEY_ANGLE[0]
	key.spot_attenuation = 0.8
	key.light_color = Color(1.0, 0.9, 0.8)
	add_child(key)
	key.look_at(Vector3(0, 1.0, 0))
	var rim := SpotLight3D.new()
	rim.name = "RimLight"                 # cyan; with an aura both rims are (_dress_stage)
	rim.position = Vector3(-2.6, 3.0, -2.6)
	rim.light_energy = 6.0
	rim.spot_range = 10.0
	rim.spot_angle = 30.0
	rim.light_color = Color(0.3, 0.72, 1.0)
	add_child(rim)
	rim.look_at(Vector3(0, 1.25, 0))
	var rim2 := SpotLight3D.new()
	rim2.name = "RimLight2"
	rim2.position = Vector3(2.8, 2.6, -2.4)
	rim2.light_energy = 5.0
	rim2.spot_range = 10.0
	rim2.spot_angle = 30.0
	rim2.light_color = LobbyAura.RIM_COLOR if aura and aura.visible else RIM2_COLOR
	add_child(rim2)
	rim2.look_at(Vector3(0, 1.2, 0))
	var fill := OmniLight3D.new()
	fill.name = "FillLight"
	fill.position = FILL_POS[0]
	fill.light_energy = 0.42
	fill.omni_range = FILL_RANGE[0]
	fill.light_color = Color(0.75, 0.8, 1.0)
	add_child(fill)
	add_child(face_light())
	camera = Camera3D.new()
	camera.fov = CAM_FOV
	add_child(camera)
	var view := _main_view()
	_cam_from_pos = view[0]
	_cam_to_pos = view[0]
	_cam_from_look = view[1]
	_cam_to_look = view[1]
	camera.position = view[0]
	camera.look_at(view[1])
	camera.current = true
	_apply_quality()


func _unshaded(c: Color, additive := false, tex: Texture2D = null) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_color = c
	if tex:
		m.albedo_texture = tex
	if additive:
		m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		m.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
		m.cull_mode = BaseMaterial3D.CULL_DISABLED
		m.disable_fog = true
	return m


## Hexagonal podium (HexPodium): diamond-plate top, dark steel side, glowing yellow edge, a warm
## light pool. Its metal (_plate_mat) also tops the line-up's round platforms.
var _plate_mat: StandardMaterial3D


func _build_podium() -> void:
	_hex = Node3D.new()
	_hex.name = "HexPodium"
	_hex.position.z = -PODIUM_BACK
	add_child(_hex)
	var top_m := StandardMaterial3D.new()
	_plate_mat = top_m
	top_m.albedo_color = Color(0.42, 0.42, 0.44)
	top_m.metallic = 0.75
	top_m.roughness = 0.38
	var dp := UI.texture("res://assets/textures/diamond_plate.png")
	if dp:
		# projected along each axis, so the 0.24 m side faces get the same plate size as the top
		top_m.albedo_texture = dp
		top_m.uv1_triplanar = true
		top_m.uv1_scale = Vector3(1.3, 1.3, 1.3)
		var dn := UI.texture("res://assets/textures/diamond_plate_n.png")
		if dn:
			top_m.normal_enabled = true
			top_m.normal_texture = dn
	var hex := CylinderMesh.new()
	hex.top_radius = 1.0
	hex.bottom_radius = 1.1
	hex.height = PODIUM_TOP
	hex.radial_segments = 6
	hex.rings = 1
	var pod := MeshInstance3D.new()
	pod.name = "Podium"
	pod.mesh = hex
	pod.material_override = top_m
	pod.position = Vector3(0, PODIUM_TOP * 0.5, 0)
	pod.rotation.y = PI / 6.0
	_hex.add_child(pod)
	# glowing edge: a thin, slightly larger hex just under the top
	var edge := CylinderMesh.new()
	edge.top_radius = 1.035
	edge.bottom_radius = 1.035
	edge.height = 0.04
	edge.cap_top = false
	edge.cap_bottom = false
	edge.radial_segments = 6
	edge.rings = 1
	var em := MeshInstance3D.new()
	em.mesh = edge
	# amber like the UI accent (PODIUM_EDGE); an outfit with an aura turns it blue (wear)
	em.name = "PodiumEdge"
	em.material_override = _unshaded(PODIUM_EDGE)
	em.position = Vector3(0, PODIUM_TOP - 0.03, 0)
	em.rotation.y = PI / 6.0
	_hex.add_child(em)
	podium_edge = em
	# light pool on the floor around the podium
	var glow := UI.texture("res://assets/textures/glow.png")
	if glow:
		var q := MeshInstance3D.new()
		var qm := PlaneMesh.new()
		qm.size = Vector2(5.5, 5.5)
		q.mesh = qm
		q.name = "PodiumPool"
		q.material_override = _unshaded(PODIUM_POOL, true, glow)
		q.position = Vector3(0, 0.01, 0)
		_hex.add_child(q)
		podium_pool = q


## The line-up's round platforms (LineUp, hidden until the row stands): Platform_0 under the hero
## (PLATFORM_R), Platform_<n> on member spot n (PLATFORM_R_MEMBER). Each one: a low disc of the
## podium's diamond plate (LINEUP_TOP high: everyone's feet), one band round its side with a bright
## ring at the top and a dimmer one at the foot, a thin ring of light on its top and a pool of light
## on the floor, in its ring colour; 4 draw calls, all built here once (the ring art: two gradients
## made in memory, no texture file), nothing runs per frame.
func _build_lineup() -> void:
	_lineup = Node3D.new()
	_lineup.name = "LineUp"
	_lineup.visible = false
	add_child(_lineup)
	var band := GradientTexture2D.new()
	band.width = 4
	band.height = 64
	band.fill_from = Vector2(0, 0)
	band.fill_to = Vector2(0, 1)
	band.gradient = _gradient([0.0, 0.16, 0.3, 0.72, 0.84, 1.0], [Color.WHITE, Color(1, 1, 1, 0.95), Color(0, 0, 0, 0),
		Color(0, 0, 0, 0), Color(0.5, 0.5, 0.5, 0.5), Color(0.6, 0.6, 0.6, 0.6)])
	var ring := GradientTexture2D.new()
	ring.width = 128
	ring.height = 128
	ring.fill = GradientTexture2D.FILL_RADIAL
	ring.fill_from = Vector2(0.5, 0.5)
	ring.fill_to = Vector2(1.0, 0.5)
	ring.gradient = _gradient([0.0, 0.6, 0.7, 0.75, 0.8, 0.9, 0.95, 1.0], [Color(0, 0, 0, 0), Color(0, 0, 0, 0), Color(0.35, 0.35, 0.35, 0.35),
		Color.WHITE, Color(0.35, 0.35, 0.35, 0.35), Color(0, 0, 0, 0), Color(0.4, 0.4, 0.4, 0.4), Color(0, 0, 0, 0)])
	var glow := UI.texture("res://assets/textures/glow.png")
	for i in MEMBER_SPOTS.size() + 1:
		var hero := i == 0
		var r := PLATFORM_R if hero else PLATFORM_R_MEMBER
		var col: Color = HERO_RING if hero else MEMBER_COLORS[i - 1]
		var p := Node3D.new()
		p.name = "Platform_%d" % i
		var spot: Vector3 = Vector3.ZERO if hero else MEMBER_SPOTS[i - 1]
		p.position = Vector3(spot.x, 0.0, spot.z)
		_lineup.add_child(p)
		var disc := CylinderMesh.new()
		disc.top_radius = r
		disc.bottom_radius = r * 1.06
		disc.height = LINEUP_TOP
		disc.radial_segments = 40
		disc.rings = 1
		var base := MeshInstance3D.new()
		base.name = "Disc"
		base.mesh = disc
		base.material_override = _plate_mat
		base.position.y = LINEUP_TOP * 0.5
		base.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF     # (a low disc: no shadow worth a pass)
		p.add_child(base)
		var side := CylinderMesh.new()
		side.top_radius = r + 0.012
		side.bottom_radius = r * 1.06 + 0.012
		side.height = LINEUP_TOP
		side.radial_segments = 40
		side.rings = 1
		side.cap_top = false
		side.cap_bottom = false
		var rim := MeshInstance3D.new()
		rim.name = "Ring"
		rim.mesh = side
		var rim_m := _unshaded(col, true, band)
		rim_m.uv1_scale = Vector3(1, 2, 1)        # (a cylinder's side spans v 0..0.5: the band top to foot)
		rim.material_override = rim_m
		rim.position.y = LINEUP_TOP * 0.5
		rim.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		p.add_child(rim)
		var top := MeshInstance3D.new()
		top.name = "TopRing"
		var tq := PlaneMesh.new()
		tq.size = Vector2(r * 2.0, r * 2.0)
		top.mesh = tq
		top.material_override = _unshaded(Color(col, 0.9), true, ring)
		top.position.y = LINEUP_TOP + 0.004
		top.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		p.add_child(top)
		if glow:
			var pool := MeshInstance3D.new()
			pool.name = "Pool"
			var pq := PlaneMesh.new()
			pq.size = Vector2(r * 3.4, r * 3.4)
			pool.mesh = pq
			pool.material_override = _unshaded(Color(col, 0.75), true, glow)
			pool.position.y = 0.012
			pool.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
			p.add_child(pool)


static func _gradient(offsets: Array, colors: Array) -> Gradient:
	var g := Gradient.new()
	g.offsets = PackedFloat32Array(offsets)
	g.colors = PackedColorArray(colors)
	return g


## The members' lights (MemberLight_<n> under GroupMembers, MEMBER_LIGHT), built once and hidden
## until their places are taken (_sync_member_lights).
func _build_member_lights() -> void:
	var o: Vector3 = MEMBER_LIGHT[0]
	for i in MEMBER_SPOTS.size():
		var sp: Vector3 = MEMBER_SPOTS[i]
		var side := -1.0 if sp.x < 0.0 else 1.0
		var at := Vector3(sp.x + o.x * side, o.y, sp.z + o.z)
		var l := SpotLight3D.new()
		l.name = "MemberLight_%d" % (i + 1)
		l.transform = Transform3D(Basis.looking_at(Vector3(sp.x, 1.0, sp.z) - at, Vector3.UP), at)
		l.light_color = MEMBER_COLORS[i]
		l.light_energy = MEMBER_LIGHT[1]
		l.spot_angle = MEMBER_LIGHT[2]
		l.spot_range = MEMBER_LIGHT[3]
		l.light_cull_mask = MEMBER_LIGHT_BIT << i
		l.visible = false
		group_view.add_child(l)


## Each member's light on while his place is taken, from MEDIUM up (on LOW the row keeps its
## platforms' colours only). Called on a group change and a graphics change, never per frame.
func _sync_member_lights() -> void:
	if group_view == null:
		return
	var lit := int(Game.settings.graphics) >= 1
	var taken := {}
	for id: String in _member_models:
		taken[int(_member_slot.get(id, -1))] = true
	for i in MEMBER_SPOTS.size():
		var l := group_view.get_node_or_null("MemberLight_%d" % (i + 1)) as SpotLight3D
		if l:
			l.visible = lit and taken.has(i)


## The yard: container stacks either side, a long container behind with our emblem, a gantry
## crane and warehouse blocks on the skyline and two floodlight masts.
func _build_backdrop() -> void:
	var c20: PackedScene = load("res://assets/props/container.glb") if ResourceLoader.exists("res://assets/props/container.glb") else null
	var c40: PackedScene = load("res://assets/props/container_40.glb") if ResourceLoader.exists("res://assets/props/container_40.glb") else null
	var paint_tex := UI.texture("res://assets/textures/container_paint.png")
	var corr_n := UI.texture("res://assets/textures/corrugated_n.png")
	var stacks := [
		# [scene, position, yaw, colour]: two-high stacks either side, singles further out,
		# a long one far behind carrying our emblem.
		[c20, Vector3(-9.6, 0, -17.0), 10.0, Color(0.10, 0.34, 0.62)],
		[c20, Vector3(-9.6, 2.59, -17.0), 6.0, Color(0.72, 0.18, 0.12)],
		[c20, Vector3(-16.5, 0, -24.0), -4.0, Color(0.85, 0.50, 0.10)],
		[c20, Vector3(10.6, 0, -18.0), -8.0, Color(0.88, 0.48, 0.10)],
		[c20, Vector3(10.6, 2.59, -18.0), -12.0, Color(0.10, 0.45, 0.50)],
		[c20, Vector3(17.0, 0, -26.0), 4.0, Color(0.60, 0.14, 0.12)],
		[c40, Vector3(2.0, 0, -33.0), 0.0, Color(0.86, 0.80, 0.68)],
	]
	for s in stacks:
		var ps: PackedScene = s[0]
		var pos: Vector3 = s[1]
		var col: Color = s[3]
		var node: Node3D
		if ps:
			node = ps.instantiate()
			for mi in node.find_children("*", "MeshInstance3D", true, false):
				var m := mi as MeshInstance3D
				for i in m.mesh.get_surface_count():
					var mat := m.mesh.surface_get_material(i)
					if mat and mat.resource_name.to_lower().contains("paint"):
						var pmat := StandardMaterial3D.new()
						pmat.albedo_color = col
						# Rougher, softer ribs than in the match: far away, sharp rib highlights
						# turn into sparkling lines.
						pmat.roughness = 0.78
						pmat.metallic = 0.2
						if paint_tex:
							pmat.albedo_texture = paint_tex
						if corr_n:
							pmat.normal_enabled = true
							pmat.normal_texture = corr_n
							pmat.normal_scale = 0.55
						m.set_surface_override_material(i, pmat)
		else:
			var box := MeshInstance3D.new()
			var bm := BoxMesh.new()
			bm.size = Vector3(6.06, 2.59, 2.44)
			box.mesh = bm
			box.position.y = 1.295
			var mat := StandardMaterial3D.new()
			mat.albedo_color = col
			box.material_override = mat
			node = Node3D.new()
			node.add_child(box)
		add_child(node)
		node.position = pos
		node.rotation.y = deg_to_rad(float(s[2]))
	# our emblem painted on the long container behind (YardEmblem; the line-up hides it: from the
	# row's camera it stood between the hero and the member on his right like a badge in the air)
	var emb := UI.texture("emblem.png")
	if emb:
		var spr := Sprite3D.new()
		spr.name = "YardEmblem"
		_emblem = spr
		spr.texture = emb
		spr.pixel_size = 2.4 / 256.0
		spr.position = Vector3(2.0, 1.32, -31.76)
		spr.shaded = false
		spr.modulate = Color(1, 0.92, 0.85, 0.95)
		add_child(spr)
	# skyline: the painted card (port cranes, warehouses with lit windows, the city), hazy in
	# the fog; plain blocks only if the card is missing
	var dark := StandardMaterial3D.new()
	dark.albedo_color = Color(0.10, 0.07, 0.11)
	dark.roughness = 0.9
	if not _build_skyline():
		for b in [[Vector3(8, 12, -66), Vector3(1.6, 24, 1.6)], [Vector3(44, 12, -66), Vector3(1.6, 24, 1.6)],
				[Vector3(26, 24.6, -66), Vector3(46, 2.2, 2.4)], [Vector3(-46, 4, -80), Vector3(34, 8, 12)],
				[Vector3(34, 5, -82), Vector3(30, 10, 12)]]:
			var bi := MeshInstance3D.new()
			var bm := BoxMesh.new()
			bm.size = b[1]
			bi.mesh = bm
			bi.material_override = dark
			bi.position = b[0]
			bi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
			add_child(bi)
	# floodlight masts with bright lamp heads (the glow does the rest)
	for side: float in [-1.0, 1.0]:
		var mast := MeshInstance3D.new()
		var mm := BoxMesh.new()
		mm.size = Vector3(0.3, 8.6, 0.3)       # lamp heads just inside the top of the view
		mast.mesh = mm
		mast.material_override = dark
		mast.position = Vector3(side * 13.5, 4.3, -21.0)
		add_child(mast)
		for k in 2:
			var head := MeshInstance3D.new()
			var hm := BoxMesh.new()
			hm.size = Vector3(0.9, 0.55, 0.25)
			head.mesh = hm
			head.material_override = _unshaded(Color(1.0, 0.93, 0.78) * 3.2)
			head.position = Vector3(side * 13.5 + (k - 0.5) * 1.05, 8.7, -20.8)
			add_child(head)


## Warm dust motes drifting up through the light around the podium: one CPUParticles3D of 30
## additive quads (one draw call, a few microseconds of CPU a frame) so the yard is never still.
func _build_motes() -> void:
	var p := CPUParticles3D.new()
	p.name = "Motes"
	p.amount = 30
	p.lifetime = 9.0
	p.preprocess = 9.0
	p.emission_shape = CPUParticles3D.EMISSION_SHAPE_BOX
	p.emission_box_extents = Vector3(4.5, 1.3, 2.5)
	p.position = Vector3(0.4, 1.3, -1.6)
	p.direction = Vector3(0.3, 1.0, 0.0)
	p.spread = 35.0
	p.gravity = Vector3(0.03, 0.02, 0.0)
	p.initial_velocity_min = 0.05
	p.initial_velocity_max = 0.18
	p.scale_amount_min = 0.5
	p.scale_amount_max = 1.3
	var g := Gradient.new()
	g.offsets = PackedFloat32Array([0.0, 0.25, 0.75, 1.0])
	g.colors = PackedColorArray([Color(1.0, 0.72, 0.42, 0.0), Color(1.0, 0.74, 0.45, 0.85), Color(1.0, 0.66, 0.38, 0.6), Color(1.0, 0.66, 0.38, 0.0)])
	p.color_ramp = g
	var qm := QuadMesh.new()
	qm.size = Vector2(0.045, 0.045)
	var m := _unshaded(Color.WHITE, true, UI.texture("res://assets/textures/glow.png"))
	m.billboard_mode = BaseMaterial3D.BILLBOARD_PARTICLES
	m.vertex_color_use_as_albedo = true
	qm.material = m
	p.mesh = qm
	add_child(p)


## The skyline card: one big unshaded quad far behind the yard (one draw call), its texture
## painted by tools/media/make_keyart.py with transparency above the silhouettes, so the
## procedural sunset sky shows through. Its lower edge sits under the floor.
func _build_skyline() -> bool:
	var tex := UI.texture(SKYLINE)
	if tex == null:
		return false
	var w := 280.0
	var h := w * tex.get_height() / float(tex.get_width())
	var q := MeshInstance3D.new()
	var qm := QuadMesh.new()
	qm.size = Vector2(w, h)
	q.mesh = qm
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_texture = tex
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.texture_filter = BaseMaterial3D.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	m.disable_receive_shadows = true
	m.disable_fog = true                   # the card's haze is painted in (far layers paler)
	q.material_override = m
	q.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	q.position = Vector3(14.0, h * 0.5 - h * 0.08, -96.0)
	add_child(q)
	return true


# ---------------------------------------------------------------- UI

func _build_ui() -> void:
	ui = CanvasLayer.new()
	add_child(ui)
	_main_ui = Control.new()
	UI.full_rect(_main_ui)
	_main_ui.mouse_filter = Control.MOUSE_FILTER_IGNORE
	ui.add_child(_main_ui)
	UI.keep_clear_of_cutout(_main_ui)          # the menus, cards and START stay out of a camera cutout
	var root := _main_ui
	# soft vignette so text reads over the 3D; light at the bottom (since 1.14), where the podium's
	# glowing front edge shows under the hero's feet (the bottom bar and the cards have their own boxes)
	var top := UI.gradient_rect([[0.0, Color(0, 0, 0, 0.5)], [0.16, Color(0, 0, 0, 0.0)], [0.9, Color(0, 0, 0, 0.0)], [1.0, Color(0, 0, 0, 0.25)]])
	top.name = "Vignette"
	UI.full_rect(top)
	root.add_child(top)
	_build_top_bar(root)
	_build_right_column(root)
	_build_bottom_bar(root)
	_build_chat_strip(root)
	_build_add_button(root)
	team.build(root)
	social.build(root)
	_hero_plate = LobbyPlate.make(self, null, true)    # the anchor: the hero, set with the stage
	_hero_plate.name = "HeroPlate"
	root.add_child(_hero_plate)
	VoiceButtons.lobby_pill(self, root)        # [mic | speaker]: where pill_place says (scripts/voice_buttons.gd)
	# The search tab hangs over everything the lobby opens (WARDROBE, PROFILE, SETTINGS, popups),
	# so the search stays in sight and its X in reach while the player looks around.
	_search_layer = CanvasLayer.new()
	_search_layer.name = "SearchLayer"
	_search_layer.layer = ui.layer + 1
	add_child(_search_layer)
	var holder := Control.new()
	UI.full_rect(holder)
	holder.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_search_layer.add_child(holder)
	UI.keep_clear_of_cutout(holder)
	search_tab = SearchTab.new()
	holder.add_child(search_tab)
	room_tab = _build_room_tab()
	holder.add_child(room_tab)
	LobbyCoins.keep_tabs_clear(holder, [search_tab, room_tab], root.get_node_or_null(^"Logo") as Control,
		root.get_node_or_null(^"LobbyNotice") as Control)   # (clear of the wallets and the notice)


func _build_top_bar(root: Control) -> void:
	# Player card: profile picture with level badge, name + EDIT, level and a thin XP line. The
	# whole card is a button that opens PROFILE (a big touch target); the pencil opens the name
	# editor.
	var card := Button.new()
	card.name = "PlayerCard"
	card.position = Vector2(0, 0)
	card.size = Vector2(300, 62)
	card.custom_minimum_size = card.size
	card.focus_mode = Control.FOCUS_NONE
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		card.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	card.draw.connect(func() -> void:
		var pts := PackedVector2Array([Vector2(0, 0), Vector2(300, 0), Vector2(286, 62), Vector2(0, 62)])
		var a := 0.9 if card.is_pressed() else 0.78
		card.draw_polygon(pts, PackedColorArray([Color(0, 0, 0, a), Color(0.1, 0.1, 0.12, 0.55), Color(0.1, 0.1, 0.12, 0.55), Color(0, 0, 0, a)]))
		card.draw_rect(Rect2(0, 60, 286, 2), Color(UI.ACCENT, 0.9)))
	card.button_down.connect(card.queue_redraw)
	card.button_up.connect(card.queue_redraw)
	card.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		_open_profile())
	root.add_child(card)
	var av := Panel.new()
	av.position = Vector2(8, 5)
	av.size = Vector2(52, 52)
	av.mouse_filter = Control.MOUSE_FILTER_IGNORE
	av.add_theme_stylebox_override("panel", UI.box(Color(0.1, 0.1, 0.12), 0, 2, UI.ACCENT, 0.0))
	card.add_child(av)
	# the profile picture PROFILE's NAME CARD picks (the emblem by default)
	_avatar_view = Control.new()
	_avatar_view.name = "PlayerAvatar"
	_avatar_view.position = Vector2(3, 3)
	_avatar_view.size = Vector2(46, 46)
	_avatar_view.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	_avatar_view.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_avatar_view.draw.connect(func() -> void:
		LobbyProfile.draw_avatar(_avatar_view, String(Game.profile.avatar), Rect2(Vector2.ZERO, _avatar_view.size)))
	av.add_child(_avatar_view)
	var lvb := PanelContainer.new()
	lvb.mouse_filter = Control.MOUSE_FILTER_IGNORE
	lvb.add_theme_stylebox_override("panel", UI.box(UI.ACCENT, 0, 0, Color.TRANSPARENT, 3.0))
	var lvl := UI.label(str(Game.level()), 14, UI.INK, "heavy")
	lvl.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	lvb.add_child(lvl)
	lvb.position = Vector2(42, 40)
	lvb.custom_minimum_size = Vector2(22, 18)
	card.add_child(lvb)
	# ellipsis first, then the size: an unclipped label would keep its full text width
	_name_label = UI.ellipsis(UI.label(String(Game.profile.name), 24, UI.TEXT, "bold"))
	_name_label.name = "PlayerName"
	_name_label.position = Vector2(72, 4)
	_name_label.size = Vector2(166, 30)
	card.add_child(_name_label)
	# The pencil: a 56 px touch target (a near miss would open PROFILE instead) around a plate that
	# fits next to the name.
	var edit := _pencil_button(Vector2(44, 38))
	edit.name = "EditName"
	edit.position = Vector2(238, 0)
	edit.pressed.connect(_edit_name)
	card.add_child(edit)
	var lv_txt := UI.label("LV %d" % Game.level(), 14, UI.ACCENT, "bold")
	lv_txt.position = Vector2(72, 34)
	card.add_child(lv_txt)
	var xp := Control.new()
	# The XP line starts after the measured "LV n" label (LV 100 is wider than LV 1).
	var xp_x := maxf(110.0, 72.0 + lv_txt.get_combined_minimum_size().x + 8.0)
	xp.position = Vector2(xp_x, 42)
	xp.size = Vector2(234.0 - xp_x, 4)
	xp.mouse_filter = Control.MOUSE_FILTER_IGNORE
	xp.draw.connect(func() -> void:
		xp.draw_rect(Rect2(Vector2.ZERO, xp.size), Color(1, 1, 1, 0.15))
		xp.draw_rect(Rect2(Vector2.ZERO, Vector2(xp.size.x * Game.level_progress(), xp.size.y)), UI.ACCENT))
	card.add_child(xp)
	# The two wallets right of the card (LobbyCoins: COINS and DIAMONDS on the game's server; a tap:
	# the COINS page) and under them the server's one-line notice (hidden when there is none).
	var pill := LobbyCoins.pill(self)
	pill.position = Vector2(LobbyCoins.BAR_X, 3)
	root.add_child(pill)
	var notice := LobbyCoins.notice_line(self)
	notice.position = Vector2(LobbyCoins.BAR_X, 60)
	root.add_child(notice)
	# Logo wordmark centred at about 0.75 W (the reference's place), glyph buttons top-right.
	var lg := UI.texture("logo.png")
	if lg:
		var lr := TextureRect.new()
		lr.name = "Logo"
		lr.texture = lg
		lr.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		lr.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		lr.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
		var lw := 48.0 * lg.get_width() / lg.get_height()
		lr.anchor_left = 0.755
		lr.anchor_right = 0.755
		lr.offset_left = -lw * 0.5
		lr.offset_right = lw * 0.5
		lr.offset_top = 6
		lr.offset_bottom = 54
		lr.mouse_filter = Control.MOUSE_FILTER_IGNORE
		root.add_child(lr)
	var top_right := HBoxContainer.new()
	top_right.set_anchors_and_offsets_preset(Control.PRESET_TOP_RIGHT)
	top_right.offset_left = -220
	top_right.offset_right = -6
	top_right.offset_top = 6
	top_right.offset_bottom = 6 + UI.TOUCH_MIN
	top_right.alignment = BoxContainer.ALIGNMENT_END
	top_right.add_theme_constant_override("separation", 8)
	root.add_child(top_right)
	# FRIENDS (the FRIENDS tab of the ONLINE window; the unread badge sits on it) and the gear.
	var pals := UI.glyph_button("v_friends", UI.TOUCH_MIN, "FR")
	pals.name = "FriendsButton"
	pals.pressed.connect(_open_friends.bind("friends"))
	top_right.add_child(pals)
	var gear := UI.glyph_button("v_settings", UI.TOUCH_MIN, "SET")
	gear.name = "SettingsButton"
	gear.pressed.connect(_open_settings)
	top_right.add_child(gear)
	top_right.add_child(NetPing.lobby_chip())   # the round trip to the relay, rightmost (scripts/net_ping.gd)


## The pencil (EDIT) button: a 56 px touch target (the 720 px canvas) with its plate drawn in the
## middle, `plate` px (all of it by default; smaller where there is no room for a 56 px plate).
func _pencil_button(plate := Vector2(56, 56)) -> Button:
	var b := Button.new()
	b.custom_minimum_size = Vector2(56, 56)
	b.size = Vector2(56, 56)
	b.focus_mode = Control.FOCUS_NONE
	var looks := {
		"normal": UI.chamfer(Color(1, 1, 1, 0.08), 4, 1, Color(1, 1, 1, 0.25), 0.0, ["br"]),
		"hover": UI.chamfer(Color(1, 1, 1, 0.16), 4, 1, Color(1, 1, 1, 0.4), 0.0, ["br"]),
		"pressed": UI.chamfer(Color(UI.ACCENT, 0.4), 4, 1, UI.ACCENT, 0.0, ["br"]),
	}
	for st: String in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var mode := b.get_draw_mode()
		var look: StyleBox = looks.normal
		if mode == BaseButton.DRAW_PRESSED or mode == BaseButton.DRAW_HOVER_PRESSED:
			look = looks.pressed
		elif mode == BaseButton.DRAW_HOVER:
			look = looks.hover
		var ps := plate.min(b.size)
		look.draw(b.get_canvas_item(), Rect2(((b.size - ps) * 0.5).round(), ps))
		var c := b.size * 0.5
		var d := Vector2(1, -1).normalized()
		var n := Vector2(1, 1).normalized()
		var k := 1.25
		var a := c - d * 7.0 * k
		var e := c + d * 6.0 * k
		b.draw_colored_polygon(PackedVector2Array([a + n * 2.2 * k, e + n * 2.2 * k, e - n * 2.2 * k, a - n * 2.2 * k]), UI.TEXT)
		b.draw_colored_polygon(PackedVector2Array([a + n * 2.2 * k, a - n * 2.2 * k, a - d * 4.0 * k]), UI.ACCENT))
	b.pressed.connect(func() -> void: Audio.play("ui_click", -4.0))
	return b


## The bar of main buttons bottom-left, as the reference lobby's: WARDROBE and PROFILE, a glyph and
## a caption each with a thin divider between, on a dark translucent strip. (No ONLINE 1 VS 1: LONE
## WOLF's team types are on the mode card; the players online are FRIENDS' PLAYERS tab.)
func _build_bottom_bar(root: Control) -> void:
	var bar := PanelContainer.new()
	bar.name = "BottomBar"
	var st := UI.chamfer(Color(0.02, 0.02, 0.025, 0.62), 12, 1, Color(1, 1, 1, 0.14), 0.0, ["tr"])
	st.content_margin_left = 6
	st.content_margin_right = 16
	bar.add_theme_stylebox_override("panel", st)
	bar.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_LEFT, Control.PRESET_MODE_MINSIZE)
	bar.offset_left = 12
	bar.offset_bottom = -12
	bar.grow_vertical = Control.GROW_DIRECTION_BEGIN
	root.add_child(bar)
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 4)
	bar.add_child(row)
	var items := [
		["WARDROBE", "v_wardrobe", "BundlesButton", _open_wardrobe],
		["PROFILE", "v_profile", "ProfileButton", _open_profile],
	]
	for i in items.size():
		if i > 0:
			var line := ColorRect.new()
			line.color = Color(1, 1, 1, 0.22)
			line.custom_minimum_size = Vector2(1, 26)
			line.size_flags_vertical = Control.SIZE_SHRINK_CENTER
			line.mouse_filter = Control.MOUSE_FILTER_IGNORE
			row.add_child(line)
		var it: Array = items[i]
		row.add_child(_bar_button(String(it[0]), String(it[1]), String(it[2]), it[3]))


## The chat strip's full width, and the room it leaves in the line-up for the voice's mic / speaker
## pill beside the hero's plate under his feet (half the pill's width and a gap, VOICE_PLACE_LEFT;
## alone the pill stands over the strip, _solo_pill_spot).
const CHAT_W := 470.0
const VOICE_PLACE_LEFT := 66.0


## The chat strip above the bottom bar (the reference's chat icons and one-line ticker): a speech
## bubble button (ChatButton) and the newest friend message as "[FRIEND] NAME: text" (ChatTicker,
## "[FRIENDS] TAP TO CHAT WITH A FRIEND" when there is none); a tap opens the chat panel with that
## friend, or FRIENDS when there is nobody to chat with yet. Its width: chat_strip_width().
func _build_chat_strip(root: Control) -> void:
	var strip := Button.new()
	strip.name = "ChatStrip"
	strip.focus_mode = Control.FOCUS_NONE
	strip.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_LEFT)
	strip.offset_left = 12
	strip.offset_right = 12 + CHAT_W
	strip.offset_top = -12 - UI.TOUCH_MIN - 8 - UI.TOUCH_MIN      # a full 56 px touch target
	strip.offset_bottom = -12 - UI.TOUCH_MIN - 8
	for st: String in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		strip.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	var ticker := UI.ellipsis(UI.label("", 17, UI.TEXT, "semi"))
	ticker.name = "ChatTicker"
	UI.outlined(ticker, 3, Color(0, 0, 0, 0.6))
	ticker.position = Vector2(62, 0)
	ticker.size = Vector2(CHAT_W - 66.0, UI.TOUCH_MIN)
	ticker.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	strip.add_child(ticker)
	strip.draw.connect(func() -> void:
		var hot := strip.is_pressed()
		var r := Rect2(0, (strip.size.y - 44.0) * 0.5, 52, 44)     # the icon square, centred
		strip.draw_rect(r, Color(0, 0, 0, 0.62) if not hot else Color(UI.ACCENT, 0.35))
		strip.draw_rect(r, Color(1, 1, 1, 0.22), false, 1.0)
		# our speech bubble: a rounded box with a tail and three dots
		var b := Rect2(r.position + Vector2(11, 9), Vector2(30, 21))
		strip.draw_rect(b, UI.TEXT)
		strip.draw_colored_polygon(PackedVector2Array([b.position + Vector2(6, b.size.y), b.position + Vector2(15, b.size.y),
			b.position + Vector2(5, b.size.y + 8)]), UI.TEXT)
		for i in 3:
			strip.draw_circle(b.position + Vector2(8 + i * 7, b.size.y * 0.5), 2.2, UI.INK)
		strip.draw_rect(Rect2(58, strip.size.y * 0.5 - 12, 2, 24), Color(1, 1, 1, 0.5))
		var n := NetChat.unread_total() + _group_unread()
		if n > 0:
			strip.draw_circle(r.position + Vector2(48, 4), 9.0, UI.BAD)
			strip.draw_string(UI.font("bold"), r.position + Vector2(39, 9), str(mini(n, 9)), HORIZONTAL_ALIGNMENT_CENTER, 18, 13, Color.WHITE))
	strip.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		var who := chat_ticker_friend()
		if Game.cloud and Game.cloud.in_group():
			LobbyNet.open_group(self)          # in a team (or a room): its chat first, as the reference's
		elif who == "":
			_open_friends("friends")
		else:
			LobbyNet.open(self, who, String(Game.profile.friends[who].name), ""))
	root.add_child(strip)
	_refresh_chat_strip()


## The friend the chat strip opens: the newest message's (unread first), else the first friend
## online, else the first friend; "" with no friends (not blocked).
func chat_ticker_friend() -> String:
	var best := ""
	var best_ts := -1
	for f: String in Game.profile.friends:
		if Game.is_blocked(f):
			continue
		var msgs := NetChat.messages(f)
		var ts := int((msgs.back() as Array)[0]) if not msgs.is_empty() else -1
		if NetChat.unread(f) > 0:
			ts += 1 << 40
		if ts > best_ts or best == "":
			best = f
			best_ts = ts
	return best


var _chat_shown := ""
var _chat_t := 0.0


## The chat strip's width: CHAT_W, but in the line-up the hero stands further left (HERO_X_GROUP)
## with his plate and the voice pill side by side under his feet, so the strip ends short of that
## pair (half the plate as wide as its name, the gap, half the pill: VOICE_PLACE_LEFT at least; the
## hero is 3D: a left camera cutout moves the strip right, not the hero).
func chat_strip_width() -> float:
	if _member_models.is_empty():
		return CHAT_W
	var vp := get_viewport()
	var plate_w := _hero_plate.fit_size(true).x if _hero_plate else LobbyPlate.ROW_HERO.x
	var half := maxf(VOICE_PLACE_LEFT, (plate_w + LobbyPlate.PILL_GAP + VoiceButtons.PILL.x) * 0.5 + 6.0)
	var free := hero_x() * vp.get_visible_rect().size.x - half - UI.safe_margins(vp).x - 12.0
	return clampf(floorf(free), 180.0, CHAT_W)


## The ticker follows the newest friend message (checked twice a second from _process), the
## strip's width follows chat_strip_width().
func _refresh_chat_strip() -> void:
	var strip := _main_ui.get_node_or_null("ChatStrip") as Button if _main_ui else null
	if strip == null:
		return
	var w := chat_strip_width()
	if not is_equal_approx(strip.size.x, w):
		strip.offset_right = 12 + w
		(strip.get_node("ChatTicker") as Label).size.x = w - 66.0
	var who := chat_ticker_friend()
	var text := "[FRIENDS] TAP TO CHAT WITH A FRIEND"
	if who != "":
		var msgs := NetChat.messages(who)
		if not msgs.is_empty():
			var m: Array = msgs.back()
			text = "[FRIEND] %s: %s" % [String(Game.profile.name) if bool(m[1]) else String(Game.profile.friends[who].name),
				NetChat.first_words(String(m[2]), 40)]
	if Game.cloud and Game.cloud.in_group():
		# In a team (or a custom room): its newest line, or how to start one.
		var gm := NetChat.group_messages(String(Game.cloud.group.get("gid", "")))
		var tag := LobbyNet.group_title()
		text = "[%s] TAP TO CHAT WITH YOUR %s" % [tag, tag]
		if not gm.is_empty():
			var g: Array = gm.back()
			text = "[%s] %s: %s" % [tag, String(g[2]), NetChat.first_words(String(g[3]), 40)]
	var key := text + "|" + str(NetChat.unread_total() + _group_unread())
	if key == _chat_shown:
		return
	_chat_shown = key
	(strip.get_node("ChatTicker") as Label).text = text
	strip.queue_redraw()


## The TEAM / ROOM chat's unread lines (0 out of a group).
func _group_unread() -> int:
	if Game.cloud == null or not Game.cloud.in_group():
		return 0
	return NetChat.group_unread(String(Game.cloud.group.get("gid", "")))


## ADD (right side, as the reference's add button): a person with a plus over its caption. Alone it
## opens FRIENDS on PLAYERS, where every player can be added; in a group it fills the line-up's free
## place (add_route: the leader's invite list, a member's TEAM panel with the code to share), and it
## shows only while a place is free (add_shown).
func _build_add_button(root: Control) -> void:
	var b := Button.new()
	b.name = "AddFriendButton"
	b.focus_mode = Control.FOCUS_NONE
	b.set_anchors_and_offsets_preset(Control.PRESET_CENTER_RIGHT)
	b.offset_left = -84
	b.offset_right = -14
	b.offset_top = -10
	b.offset_bottom = 60
	for st: String in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var col := UI.ACCENT if b.is_pressed() else UI.TEXT
		HudDraw.icon(b, HudDraw.tex("v_friend_add"), Vector2(b.size.x * 0.5, 22), Vector2(36, 36), col)
		var f := UI.font("heavy")
		b.draw_string_outline(f, Vector2(0, 60), "ADD", HORIZONTAL_ALIGNMENT_CENTER, b.size.x, 18, 4, Color(0, 0, 0, 0.6))
		b.draw_string(f, Vector2(0, 60), "ADD", HORIZONTAL_ALIGNMENT_CENTER, b.size.x, 18, col))
	b.button_down.connect(b.queue_redraw)
	b.button_up.connect(b.queue_redraw)
	b.pressed.connect(_on_add)
	root.add_child(b)
	_add_btn = b


## ADD's tap: where add_route leads.
func _on_add() -> void:
	Audio.play("ui_click", -4.0)
	match add_route():
		"invite":
			social.open("friends")
		"team":
			team.open_panel()
		_:
			_open_friends("online")


## Where ADD leads. In a group that is not a room (with the social panel's arrow there: online teams
## on): "invite" for its leader (the social panel's FRIENDS, where a friend's "+" invites into the
## free place), "team" for a member, who cannot invite (GROUPS.txt: only the leader does; the
## social panel would show him every "+" greyed): the TEAM panel, with the GROUP CODE and COPY to
## share while the leader's JOIN BY CODE is on, else THE LEADER SHARES THE GROUP CODE. Else
## "players": FRIENDS on PLAYERS, as alone.
func add_route() -> String:
	var c := Game.cloud_service()
	if not c.in_group() or c.in_room() or social.arrow == null or not social.arrow.visible:
		return "players"
	return "invite" if LobbyTeam.is_leader() else "team"


## Whether ADD invites into the group (add_route "invite": this player leads it).
func add_invites() -> bool:
	return add_route() == "invite"


## ADD shows with no TEAM box over its place, and in a group (not a room) only while one of its
## places is free: `players` in a group of at most `max_n`.
static func add_shown(size_box_open: bool, grouped: bool, in_room: bool, players: int, max_n := Cloud.GROUP_MAX) -> bool:
	if size_box_open:
		return false
	return not grouped or in_room or players < max_n


## One button of the bottom bar: the glyph and the caption, white, accent while pressed.
func _bar_button(text: String, icon_name: String, node_name: String, action: Callable) -> Button:
	var b := Button.new()
	b.name = node_name
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(0, UI.TOUCH_MIN)
	b.text = text
	b.icon = UI.icon_texture(icon_name)
	b.add_theme_constant_override("icon_max_width", 28)      # (not expanded: its width counts in the button's)
	b.add_theme_constant_override("h_separation", 10)
	b.add_theme_font_override("font", UI.font("bold"))
	b.add_theme_font_size_override("font_size", 22)
	var flat := UI.box(Color(0, 0, 0, 0), 0, 0, Color.TRANSPARENT, 0.0)
	flat.content_margin_left = 16
	flat.content_margin_right = 16
	var lit := flat.duplicate() as StyleBoxFlat
	lit.bg_color = Color(1, 1, 1, 0.08)
	for state in ["normal", "focus"]:
		b.add_theme_stylebox_override(state, flat)
	for state in ["hover", "pressed", "hover_pressed"]:
		b.add_theme_stylebox_override(state, lit)
	b.add_theme_color_override("font_color", UI.TEXT)
	b.add_theme_color_override("font_hover_color", UI.TEXT)
	b.add_theme_color_override("font_pressed_color", UI.ACCENT)
	b.add_theme_color_override("font_hover_pressed_color", UI.ACCENT)
	b.add_theme_constant_override("outline_size", 3)
	b.add_theme_color_override("font_outline_color", Color(0, 0, 0, 0.5))
	b.add_theme_color_override("icon_normal_color", UI.TEXT)
	b.add_theme_color_override("icon_hover_color", UI.TEXT)
	b.add_theme_color_override("icon_pressed_color", UI.ACCENT)
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		action.call())
	return b


func _build_right_column(root: Control) -> void:
	# START (bottom-right): the hero button.
	start_btn = UI.hero_button("START", 52, Vector2(330, 78))
	start_btn.name = "StartButton"
	start_btn.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_RIGHT)
	start_btn.offset_left = -342
	start_btn.offset_top = -90
	start_btn.offset_right = -12
	start_btn.offset_bottom = -12
	start_btn.pressed.connect(_start)
	root.add_child(start_btn)
	# Why a dimmed START cannot play the team type picked (start_gate): a line on its lower part.
	var why := UI.label("", 15, UI.TEXT, "heavy")
	why.name = "StartReason"
	UI.outlined(why, 3, Color(0, 0, 0, 0.45))
	why.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	why.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_WIDE)
	why.offset_left = 18
	why.offset_right = -50
	why.offset_top = -28
	why.offset_bottom = -8
	why.mouse_filter = Control.MOUSE_FILTER_IGNORE
	why.visible = false
	start_btn.add_child(why)
	# A member's phone shows who starts in START's place (GROUPS.txt 1).
	_wait_leader = PanelContainer.new()
	_wait_leader.name = "GroupWaitLeader"
	_wait_leader.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_RIGHT)
	_wait_leader.offset_left = -342
	_wait_leader.offset_top = -90
	_wait_leader.offset_right = -12
	_wait_leader.offset_bottom = -12
	_wait_leader.add_theme_stylebox_override("panel", UI.chamfer(Color(0.02, 0.02, 0.025, 0.8), 12, 2, Color(UI.ACCENT, 0.7), 10.0, ["tl", "br"]))
	_wait_leader.mouse_filter = Control.MOUSE_FILTER_STOP
	_wait_leader.visible = false
	_wait_label = UI.label("", 21, UI.ACCENT, "heavy")
	_wait_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_wait_label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_wait_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_wait_leader.add_child(_wait_label)
	root.add_child(_wait_leader)
	# While a search runs, START is a greyed plate (the search tab at the top cancels it).
	_matching = UI.hero_button("MATCHING...", 40, Vector2(330, 78))
	_matching.name = "MatchingPlate"
	_matching.disabled = true
	_matching.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_RIGHT)
	_matching.offset_left = -342
	_matching.offset_top = -90
	_matching.offset_right = -12
	_matching.offset_bottom = -12
	_matching.visible = false
	root.add_child(_matching)
	# Mode card above it (as the reference's): the mode's name over the arena's, the team-type icon
	# at its right end; a tap opens SELECT MODE, the icon the TEAM box.
	mode_card = Button.new()
	mode_card.name = "ModeCard"
	mode_card.focus_mode = Control.FOCUS_NONE
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		mode_card.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	mode_card.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_RIGHT)
	mode_card.offset_left = -430
	mode_card.offset_right = -12
	mode_card.offset_top = -170
	mode_card.offset_bottom = -98
	mode_card.draw.connect(_draw_mode_card)
	for sig in ["mouse_entered", "mouse_exited", "button_down", "button_up"]:
		mode_card.connect(sig, mode_card.queue_redraw)
	mode_card.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		if in_room_now(Game.cloud_service()):
			open_room_page()            # (dimmed in a room: the room's page holds its mode)
			return
		if search_kind() != "":
			dialogs.notice("SELECT MODE", "CANCEL THE SEARCH FIRST")
			return
		_select_mode())
	root.add_child(mode_card)
	var text := VBoxContainer.new()
	text.position = Vector2(22, 5)
	text.size = Vector2(418 - CARD_ICON_W - 30, 62)
	text.add_theme_constant_override("separation", -2)
	text.mouse_filter = Control.MOUSE_FILTER_IGNORE
	mode_card.add_child(text)
	_mode_label = UI.shadowed(UI.label("", 30, UI.ACCENT, "heavy"))
	_mode_label.name = "ModeName"
	UI.ellipsis(_mode_label)
	text.add_child(_mode_label)
	_mode_sub = UI.label("", 19, Color(0.85, 0.84, 0.88), "semi")
	_mode_sub.name = "ModeFormat"
	UI.ellipsis(_mode_sub)
	text.add_child(_mode_sub)
	mode_card.add_child(_build_size_box_button())
	_refresh_mode()


## The mode card's right end: the team-type icon's width, behind a thin divider.
const CARD_ICON_W := 74.0


## The team-type icon at the mode card's right end (SizeBoxButton, behind a thin divider): the
## chosen type's figure (v_team_<type>), white, yellow while the TEAM box is open; a tap opens the
## TEAM box just above the card (LobbyDialogs.open_size_box) instead of SELECT MODE. Hidden during
## a search (update_start_gate).
func _build_size_box_button() -> Button:
	var b := Button.new()
	b.name = "SizeBoxButton"
	b.focus_mode = Control.FOCUS_NONE
	b.set_anchors_and_offsets_preset(Control.PRESET_RIGHT_WIDE)
	b.offset_left = -CARD_ICON_W
	b.offset_right = 0.0
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var c := b.size * 0.5 + Vector2(2, 0)
		var hot := b.is_hovered() or b.is_pressed() or dialogs.size_box != null
		if b.is_pressed():
			b.draw_rect(Rect2(Vector2(2, 4), b.size - Vector2(4, 8)), Color(1, 1, 1, 0.1))
		HudDraw.icon(b, HudDraw.tex("v_team_" + Game.team_type()), c, Vector2(46, 46), UI.ACCENT if hot else Color.WHITE))
	for sig in ["mouse_entered", "mouse_exited", "button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		if dialogs.size_box:
			dialogs.close_size_box()
		else:
			dialogs.open_size_box()
		b.queue_redraw())
	return b


## Draws a mode's art into `dest` of `ci`, cut from its MODE_ART part to dest's shape (centred).
static func draw_mode_art(ci: CanvasItem, m: String, dest: Rect2) -> void:
	var art: Array = MODE_ART.get(m, MODE_ART[Game.DEFAULT_MODE])
	var tex := UI.texture(String(art[0]))
	if tex == null:
		ci.draw_rect(dest, Color(0.12, 0.11, 0.1))
		return
	var src: Rect2 = art[1]
	var want := dest.size.x / maxf(dest.size.y, 1.0)
	if src.size.x / src.size.y > want:
		var w := src.size.y * want
		src = Rect2(src.position.x + (src.size.x - w) * 0.5, src.position.y, w, src.size.y)
	else:
		var h := src.size.x / want
		src = Rect2(src.position.x, src.position.y + (src.size.y - h) * 0.5, src.size.x, h)
	ci.draw_texture_rect_region(tex, dest, src)


## The mode card: the purple to blue ramp with its cut top-left corner, a 2 px yellow frame, the
## thin divider before the team-type icon.
func _draw_mode_card() -> void:
	var c := mode_card
	var s := c.size
	var a := 0.98 if c.is_pressed() else 0.92
	var pts := UI.chamfer_points(Rect2(Vector2.ZERO, s), 12.0, ["tl"])
	var purple := Color(0.37, 0.21, 0.58, a)        # (#5E3595)
	var blue := Color(0.23, 0.33, 0.77, a)          # (#3B55C4)
	c.draw_polygon(pts, PackedColorArray([purple, purple.lerp(blue, 0.6), blue, blue.lerp(purple, 0.3), purple]))
	var dx := s.x - CARD_ICON_W
	c.draw_line(Vector2(dx, 12), Vector2(dx, s.y - 12), Color(1, 1, 1, 0.42), 1.5)
	var hot := c.is_hovered() or c.is_pressed()
	var frame := pts.duplicate()
	frame.append(pts[0])
	c.draw_polyline(frame, UI.ACCENT if not hot else UI.ACCENT.lightened(0.3), 2.0, true)


## The mode card follows Game.mode, the team type and the bot's level (the TEAM box, SELECT MODE).
func _refresh_mode() -> void:
	_mode_label.text = Game.mode_name()
	_mode_sub.text = mode_line()
	mode_card.queue_redraw()
	var fig := mode_card.get_node_or_null(^"SizeBoxButton") as Control
	if fig:
		fig.queue_redraw()
	team.refresh()
	update_start_gate()


## The mode card's second line, the arena's name in light grey as the reference's map line:
## "Cargo Cage"; TRAINING GROUND with the bot's level, "Cargo Cage  ·  Bot: Normal". (The team
## type is the icon at the card's right end.)
static func mode_line(m := "") -> String:
	var md := m if m != "" else Game.mode
	var arena := LobbyDialogs.ARENA
	if md == "training":
		var level := String(Game.DIFFICULTY_NAMES[clampi(int(Game.settings.difficulty), 0, Game.DIFFICULTY_NAMES.size() - 1)])
		return "%s  ·  Bot: %s" % [arena, level.capitalize()]
	return arena


## The player card top-left follows the profile (PROFILE picks the picture, the editor the name).
func refresh_player_card() -> void:
	_name_label.text = String(Game.profile.name)
	if _avatar_view:
		_avatar_view.queue_redraw()


## START plays the mode on the card with its team type (start_route): TRAINING GROUND loads the
## match at once (SOLO: against the bot; DUO / SQUAD: the player and bot teammates against bots);
## LONE WOLF SOLO searches for a random player (QUICK MATCH, NetMatch), DUEL plays the friend in a
## group of two (start_duel), DUO / SQUAD the group's match or search (start_group). A type that
## cannot start now leaves START dimmed with the reason on it (start_gate); a tap on it shows the
## way on: DUEL with no friend in the group opens the social panel's friends (an invite makes the
## group of two), the rest explain in a notice. A friend joins a group through the social panel or
## the TEAM bar; custom rooms are on the mode page.
func _start() -> void:
	if start_btn.disabled:
		return
	if in_room_now(Game.cloud_service()):
		open_room_page()                # (in a room START reads IN ROOM: it never starts another match there)
		return
	if LobbyTeam.is_member():
		return                          # (a member's START is the leader's: GroupWaitLeader shows instead)
	var size := Game.team_size
	var group_n := LobbyTeam.players()
	var route := start_route(Game.mode, size, Game.TEAMS_ONLINE, group_n, Game.duel)
	if route in LobbyCoins.ONLINE_ROUTES and Server.update_needed():
		LobbyCoins.update_panel(self)   # (a version the server no longer takes: online play waits for the update)
		return
	match route:
		"quick":
			Game.team_match = {}
			NetMatch.open(self)
		"duel":
			start_duel()
		"duel_invite":
			invite_for_duel()
		"duel_group":
			dialogs.notice("DUEL", "A DUEL is 1 VS 1 between you and one friend, and your group has %d players. Pick DUO or SQUAD on the mode card's team icon to play together, or keep one friend in the group." % group_n)
		"solo_group":
			dialogs.notice("SOLO", "SOLO is 1 VS 1 against a random player online and is played without a group. Pick DUEL to play your friend, or DUO or SQUAD to play together (the team icon on the mode card), or EXIT GROUP to search alone.")
		"team_search":
			start_group(size)
		"team_later":
			dialogs.notice("ONLINE DUO / SQUAD", "Online DUO and SQUAD come in the next update. Play them now in TRAINING GROUND, you and bot teammates against bots.")
		"training_team":
			Game.team_match = TeamArena.offline_match(size, "training", int(Game.settings.difficulty))
			load_match()
		_:
			Game.team_match = {}
			load_match()


## DUEL picked and no friend in the group: the social panel's friends, whose "+" invites one into
## a group of two (online teams on, not in a room; else FRIENDS).
func invite_for_duel() -> void:
	if Game.TEAMS_ONLINE and not Game.cloud_service().in_room():
		social.open("friends")
	else:
		_open_friends("friends")


## The mode page's TRAINING button: the target dummy at once (Game.practice for this match only:
## endless HP, no zone, no clock, nothing counted), whatever the mode card holds; not while a
## search runs or for a group member (the leader's lobby).
func start_practice() -> void:
	if in_room_now(Game.cloud_service()):
		open_room_page()                # (a match here would close the room for everyone in it)
		return
	if search_kind() != "":
		dialogs.notice("TRAINING", "CANCEL THE SEARCH FIRST")
		return
	if duel_waiting() or Game.cloud_service().waiting_for_id() != "":
		dialogs.notice("TRAINING", "WAIT FOR THE DUEL'S ANSWER FIRST")     # (a challenge out: its match may start any moment)
		return
	if LobbyTeam.is_member():
		dialogs.notice("TRAINING", "EXIT GROUP to practise on the target dummy: your group's leader picks what it plays.")
		return
	if start_btn.disabled:
		return
	dialogs.close_modal()
	Game.practice = true
	Game.team_match = {}
	load_match()


## LONE WOLF DUO / SQUAD (GROUPS.txt 1): the leader (or a solo, who leads itself) starts the group's
## match or its search for real players (Cloud.group_start); a text back is a notice (a group of 3 in
## DUO...). Searching: the search tab with PLAYERS n/N (search_kind "group").
func start_group(size: int) -> void:
	Game.team_match = {}
	var word := LobbyDialogs.type_name(String(Game.SIZE_TYPES.get(size, "duo")))
	var n := LobbyTeam.members().size() if LobbyTeam.in_group() else 1
	if not bool(Game.settings.get("team_fill", true)) and fill_needed(size, n) and not Game.cloud_service().in_room():
		dialogs.notice("LONE WOLF %s" % word, "FILL EMPTY PLACES is off: no other players join your team, so only a whole team starts (%d players in %s). Invite more players, or tick FILL EMPTY PLACES in the TEAM box (the team icon on the mode card)." % [NetGroup.per_team(size), word])
		return
	var why := Game.cloud_service().group_start(size)
	if why != "":
		dialogs.notice("LONE WOLF %s" % word, why)


## Whether START in DUO / SQUAD (`size` a team) with a group of `group_n` players needs players
## from outside the group IN ITS OWN TEAM: when the group is smaller than one team (a solo, a SQUAD
## group of 2 or 3). A whole team (a DUO pair, a SQUAD of 4) only searches for opponents, a DUO
## group of 4 plays 2 VS 2 among itself, and a group too big for its team gets Cloud.group_start's
## own refusal (GROUPS.txt 1). With the TEAM panel's FILL EMPTY PLACES off (setting team_fill) a
## START that needs places filled does not search and says why.
static func fill_needed(size: int, group_n: int) -> bool:
	return not (size == 2 and group_n == 4) and group_n < NetGroup.per_team(size)


## A group of exactly two with SOLO: the leader's START plays the plain 1 vs 1 between the two
## (Cloud.group_duel: a duel challenge the member's phone takes at once from its leader); the match
## and its results are the usual 1 vs 1's, and both come back to the lobby still in the group.
## Meanwhile the greyed MATCHING... plate stands in START's place (duel_waiting) until the match
## loads; a duel the member's phone never takes (declined, not reached, timed out) gives the plate
## back to START with a notice.
func start_duel() -> void:
	Game.team_match = {}
	var cloud := Game.cloud_service()
	var why := cloud.group_duel()
	if why != "":
		dialogs.notice("DUEL", why)
		return
	_duel_with = cloud.waiting_for()
	update_start_gate()


## True while the leader's DUEL challenge waits for the member's phone or its match is starting;
## once it ended otherwise, false and a notice (unless another one, such as COULD NOT BE REACHED,
## is already up).
func duel_waiting() -> bool:
	if _duel_with == "":
		return false
	var c := Game.cloud_service()
	if c.in_session or c.waiting_for_id() != "":
		return true
	var who := _duel_with
	_duel_with = ""
	if not start_btn.disabled and dialogs.modal == null:
		dialogs.notice("DUEL", "%s did not take the duel: it did not start." % who)
	return false


## What the lobby is searching for now: "quick" (the 1 vs 1 QUICK MATCH, NetMatch), "group" (a DUO
## / SQUAD search: Cloud.search_needed > 0, on the leader's phone and every member's), "" nothing.
func search_kind() -> String:
	var nm := get_node_or_null(^"NetMatch") as NetMatch
	if nm and nm.searching:
		return "quick"
	if Game.cloud and Game.cloud.search_needed > 0 and not Game.cloud.in_session and not Game.cloud.session_multi:
		return "group"
	return ""


## The search tab's X and Android back: the search stops (a member's search is the leader's).
func cancel_search() -> void:
	match search_kind():
		"quick":
			(get_node(^"NetMatch") as NetMatch).cancel()
		"group":
			if not LobbyTeam.is_member():
				friends.cancel_search()


## Every frame: the search tab follows what searches (shown, its X, the time, PLAYERS n/N).
func _follow_search(delta: float) -> void:
	if search_tab == null:
		return
	var kind := search_kind()
	if kind == "":
		search_tab.end()
		_search_was = ""
		return
	if kind != _search_was:
		search_tab.end()             # (a new kind of search counts from 0:00)
		_search_was = kind
	var member := kind == "group" and LobbyTeam.is_member()
	search_tab.begin(Callable() if member else cancel_search)
	var c := Game.cloud_service()
	if kind == "quick":
		var nm := get_node(^"NetMatch") as NetMatch
		search_tab.elapsed = nm.elapsed
		search_tab.set_status(nm.status_line())
		search_tab.set_players(0, 0)
	else:
		search_tab.elapsed += delta
		search_tab.set_status("CONNECTING..." if c.status != "online" else "")
		search_tab.set_players(c.search_found, c.search_needed)
	search_tab.refresh()


## A match was found: every window on the lobby goes (a popup, SETTINGS, PROFILE, WARDROBE), so
## the match loads in their place. SETTINGS closes as its own X closes it (SettingsPanel.close_panel:
## saved, its `closed` emitted; nothing in the lobby waits on that signal, the ping chip and the
## lobby's back handling read the tree), except while it runs DELETE MY DATA (busy), which keeps
## its waiting screen until the scene changes.
func close_layers() -> void:
	dialogs.close_size_box()
	dialogs.close_modal()
	var sp := _find_settings()
	if sp:
		sp.close_panel()
	if profile_ui.layer:
		profile_ui.close()
	if wardrobe:
		_close_wardrobe()            # (what was not equipped goes back: LobbyWardrobe.close)


## The group changed (Cloud.group_changed): a member's mode card follows the leader's choice, the
## leader's choice goes to a new group, then the GROUP bar, the podium and START's place follow.
func on_group_changed() -> void:
	var g := LobbyTeam.group()
	var gid := String(g.get("gid", ""))
	if LobbyTeam.is_member():
		if _own_pick.is_empty():
			_own_pick = {"mode": Game.mode, "size": Game.team_size, "duel": Game.duel}   # (given back on leaving)
		var m := String(g.get("mode", Game.mode))
		var n := int(g.get("size", Game.team_size))
		var d := member_duel(g, Game.cloud_service().in_room(), LobbyTeam.players())
		if Game.MODE_NAMES.has(m) and n in Game.TEAM_SIZES and (m != Game.mode or n != Game.team_size or d != Game.duel):
			Game.mode = m
			Game.team_size = n
			Game.duel = d
			_refresh_mode()
	elif not _own_pick.is_empty():
		# Out of the group it followed: this player's own mode and team type again (a DUEL the leader
		# picked does not stay on the card of a player who has no group).
		Game.mode = String(_own_pick.mode)
		Game.team_size = int(_own_pick.size)
		Game.duel = bool(_own_pick.duel)
		_own_pick = {}
		Game.save_settings()
		_refresh_mode()
	if not LobbyTeam.is_member() and gid != "" and gid != _group_gid:
		# (set first: set_group_mode emits group_changed at once, which comes back here; with the
		# gid not yet remembered that recursed without end, the crash on the first INVITE)
		_group_gid = gid
		Game.cloud_service().set_group_mode(Game.mode, Game.team_size, Game.duel)
	_group_gid = gid
	var list := LobbyTeam.members()
	_gate_member = LobbyTeam.is_member()
	_gate_leader_name = LobbyTeam.leader_name(list)
	team.on_group_changed()
	show_group_members(list)
	update_start_gate()


## A member's own mode and team type from before it followed its group's leader ({} when it
## follows nobody): given back when it leaves the group (on_group_changed). Kept across the lobby
## built again after a match (static).
static var _own_pick := {}


## Whether a member's card shows DUEL: the leader's flag in the group's roster ("dl": 1.12, Cloud.
## set_group_mode); a leader up to 1.11.0 sends none, and LONE WOLF with size 1 in a group of two is
## its DUEL (what its START plays there). A room has no DUEL (its page says the room's mode).
static func member_duel(g: Dictionary, in_room: bool, players: int) -> bool:
	if in_room:
		return false
	if g.has("duel"):
		return bool(g.duel)
	return String(g.get("mode", "")) == "lonewolf" and int(g.get("size", 0)) == 1 and players == 2


## START or, for a member, who starts in its place; while a search runs (search_kind) the greyed
## MATCHING... plate (MatchingPlate) for everyone, the leader's and a member's phone alike (the
## search tab at the top shows the rest), and on the leader's phone while its DUEL waits
## (duel_waiting). Polled 4 times a second.
func update_start_gate() -> void:
	if _wait_leader == null:
		return
	var searching := search_kind() != ""
	var room := in_room_now(Game.cloud_service())
	var text := ""
	if _gate_member and not searching and not room:
		text = LobbyTeam.start_gate_text(true, false, _gate_leader_name)
	if _wait_label.text != text:
		_wait_label.text = text
	_wait_leader.visible = text != ""
	_matching.visible = (searching or duel_waiting()) and not start_btn.disabled and not room
	start_btn.visible = text == "" and not _matching.visible
	_show_gate("" if _gate_member or start_btn.disabled or room else start_gate(Game.mode, Game.team_size, LobbyTeam.players(), Game.duel))
	# In a room (host or player) START is IN ROOM, back to the room's page, and the mode card is dimmed.
	var cap := start_btn.get_node_or_null(^"Caption") as Label
	if cap and not start_btn.disabled and cap.text != ("IN ROOM" if room else "START"):
		UI.set_caption(start_btn, "IN ROOM" if room else "START")
	if mode_card and mode_card.modulate.a != (MODE_CARD_DIM if room else 1.0):
		mode_card.modulate = Color(1, 1, 1, MODE_CARD_DIM if room else 1.0)
	var box_ok := LobbyDialogs.size_box_allowed(_gate_member, searching) and not room
	var fig := mode_card.get_node_or_null(^"SizeBoxButton") as Control if mode_card else null
	if fig:
		fig.visible = box_ok
	if not box_ok:
		dialogs.close_size_box()


## START dimmed with `why` on its lower part (StartReason), as the reference's START that cannot
## start (the same yellow at about 45 %); "" gives the bright START back. Still tappable: _start
## shows the way on.
func _show_gate(why: String) -> void:
	var lbl := start_btn.get_node_or_null(^"StartReason") as Label
	if lbl == null or lbl.text == why and lbl.visible == (why != ""):
		return
	lbl.text = why
	lbl.visible = why != ""
	start_btn.self_modulate = Color(0.47, 0.47, 0.47) if why != "" else Color.WHITE
	var cap := start_btn.get_node_or_null(^"Caption") as Label
	if cap:
		cap.offset_bottom = -22.0 if why != "" else 0.0
		cap.add_theme_font_size_override("font_size", 40 if why != "" else 52)
		cap.modulate = Color(0.55, 0.5, 0.4) if why != "" else Color.WHITE


## Which of the 3 spots each other member takes: a member keeps theirs while in the group, a new one
## takes the first free spot; at most MEMBER_SPOTS.size(). `ids`: the other members, join order.
static func member_slots(old: Dictionary, ids: Array) -> Dictionary:
	var out := {}
	for id: String in ids:
		if old.has(id) and int(old[id]) < MEMBER_SPOTS.size():
			out[id] = int(old[id])
	for id: String in ids:
		if out.has(id):
			continue
		for i in MEMBER_SPOTS.size():
			if not out.values().has(i):
				out[id] = i
				break
	return out


## The other members in the line-up (group_members, without this player): added with a short
## scale-in on their spot's platform, dropped with a scale-out, their outfit changed in place; the
## name plate (crown for the leader, a tick for the others: in the group, ready for the leader's
## START; the mic: speaking, muted here) and the LEADER mark follow. They share the hero's
## materials and cast no shadow (the phone's budget). The row stands from the first member on
## (_sync_lineup: the round platforms, the camera's frame).
func show_group_members(list: Array) -> void:
	if group_view == null:
		return
	var others: Array = []
	var info := {}
	for m: Dictionary in list:
		var id := String(m.get("id", ""))
		if bool(m.get("me", false)) or id == "" or others.size() >= MEMBER_SPOTS.size():
			continue
		others.append(id)
		info[id] = m
	_member_slot = member_slots(_member_slot, others)
	for id: String in _member_models.keys():
		if not info.has(id):
			_drop_member(id)
	for id: String in others:
		var m: Dictionary = info[id]
		var bundle := String(m.get("bundle", "default"))
		var slot := int(_member_slot[id])
		var cm := _member_models.get(id) as CharacterModel
		if cm == null or not is_instance_valid(cm):
			cm = _add_member(id, slot, bundle)
		elif cm.bundle != bundle:
			cm.apply_bundle(bundle)
		var plate := cm.get_node_or_null(^"NamePlate") as Label3D
		if plate:
			plate.text = String(m.get("name", "PLAYER"))
		var mark := cm.get_node_or_null(^"LeaderMark") as Label3D
		if mark:
			mark.visible = bool(m.get("leader", false))
		var p2 := _member_plates.get(id) as LobbyPlate
		if p2 and is_instance_valid(p2):
			p2.name = "MemberPlate_%d" % (slot + 1)
			p2.member_id = id
			p2.ring = MEMBER_COLORS[slot]
			p2.platform_r = PLATFORM_R_MEMBER
			p2.show_member(String(m.get("name", "PLAYER")), LobbyTeam.member_level(m), bool(m.get("leader", false)), false)
	_sync_lineup(true)
	_sync_member_lights()
	_refresh_hero_plate()
	# the camera frames the row while members stand in it (back on the hero alone when alone again)
	var view := _main_view()
	if camera != null and wardrobe == null and not (view[0] as Vector3).is_equal_approx(_cam_to_pos):
		_move_camera(view[0], view[1])
	_refresh_chat_strip()            # (its width: the hero's plate and voice pill stay free)


func _add_member(id: String, slot: int, bundle: String) -> CharacterModel:
	var cm := CharacterModel.new()
	cm.name = "GroupModel_%d" % (slot + 1)
	group_view.add_child(cm)
	cm.position = MEMBER_SPOTS[slot]
	cm.rotation.y = MEMBER_YAWS[slot]
	cm.setup(bundle, false)
	cm.play_lobby()
	# (from a place of its own in the idle: members who join together never sway in step)
	if cm.anim and cm.anim.current_animation != "":
		cm.anim.seek(randf() * cm.anim.current_animation_length, true)
	_share_looks(cm)
	for mi: MeshInstance3D in cm.meshes.values():
		mi.layers |= MEMBER_LIGHT_BIT << slot          # (his own light: MemberLight_<slot + 1>)
	# the member's name and leader mark as data on the model (NamePlate, LeaderMark: never drawn,
	# render layers 0); the 2D LobbyPlate under the feet shows them
	var plate := _plate("PLAYER")
	plate.name = "NamePlate"
	cm.add_child(plate)
	var mark := _plate("LEADER")
	mark.name = "LeaderMark"
	cm.add_child(mark)
	var p2 := LobbyPlate.make(self, cm, false)
	p2.name = "MemberPlate_%d" % (slot + 1)
	_main_ui.add_child(p2)
	_main_ui.move_child(p2, _hero_plate.get_index())
	_member_plates[id] = p2
	cm.scale = Vector3.ONE * 0.01
	cm.create_tween().tween_property(cm, "scale", Vector3.ONE * MEMBER_SCALE, 0.3).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	_member_models[id] = cm
	return cm


func _drop_member(id: String) -> void:
	var cm := _member_models.get(id) as CharacterModel
	_member_models.erase(id)
	var p2 := _member_plates.get(id) as LobbyPlate
	_member_plates.erase(id)
	if p2 and is_instance_valid(p2):
		p2.queue_free()
	if cm == null or not is_instance_valid(cm):
		return
	cm.name = "GroupModelGone"
	var tw := cm.create_tween()
	tw.tween_property(cm, "scale", Vector3.ONE * 0.01, 0.2).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_IN)
	tw.tween_callback(cm.queue_free)


## Whether the line-up stands now: members in the group and no wardrobe open (the wardrobe's view
## is the hero's alone, on the hexagonal podium).
func lineup_on() -> bool:
	return _lineup_on


## The stage follows the group: with members (and no wardrobe) the hexagonal podium gives way to
## the round platforms (the hero steps down onto his, LINEUP_TOP; each taken spot's scales in, a
## spot left scales out), the aura's wolf draws in beside the hero (LobbyAura.set_lineup), the key
## and fill lights take the whole row (KEY_ANGLE, FILL_POS) and the yard's emblem steps out of the
## gap beside the hero (YardEmblem); alone, the podium and the emblem are back. Cheap to
## call every frame: it only acts on a change (or `force`, when the spots may have changed), and then
## only on the platforms whose state changed.
func _sync_lineup(force := false) -> void:
	var on := not _member_models.is_empty() and wardrobe == null
	if on == _lineup_on and not force:
		return
	_lineup_on = on
	if _hex:
		_hex.visible = not on
	if _emblem:
		_emblem.visible = not on
	if model:
		model.position.y = LINEUP_TOP if on else PODIUM_TOP
	if aura:
		aura.set_lineup(on)
	var i := 1 if on else 0
	var key := get_node_or_null(^"KeyLight") as SpotLight3D
	if key:
		key.spot_angle = KEY_ANGLE[i]
	var fill := get_node_or_null(^"FillLight") as OmniLight3D
	if fill:
		fill.position = FILL_POS[i]
		fill.omni_range = FILL_RANGE[i]
	if _lineup == null:
		return
	_lineup.visible = on
	var taken := {0: true}
	for id: String in _member_slot:
		if _member_models.has(id):
			taken[int(_member_slot[id]) + 1] = true
	for p: Node in _lineup.get_children():
		var p3 := p as Node3D
		var want := on and taken.has(int(String(p.name).trim_prefix("Platform_")))
		if want == bool(_plat_shown.get(p.name, false)):
			continue
		_plat_shown[p.name] = want
		var old := _plat_tweens.get(p.name) as Tween
		if old and old.is_valid():
			old.kill()
		_plat_tweens.erase(p.name)
		if want:
			p3.visible = true
			p3.scale = Vector3(0.01, 1.0, 0.01)
			var tw := p3.create_tween()
			tw.tween_property(p3, "scale", Vector3.ONE, 0.28).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
			_plat_tweens[p.name] = tw
		elif on:
			# its member left (the model scales out the same way, _drop_member)
			var tw2 := p3.create_tween()
			tw2.tween_property(p3, "scale", Vector3(0.01, 1.0, 0.01), 0.2).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_IN)
			tw2.tween_callback(p3.hide)
			_plat_tweens[p.name] = tw2
		else:
			p3.visible = false


## A member's meshes take the hero's materials where both wear the same look (the same GLB meshes:
## one set of materials for every model on the stage) and cast no shadow. A mesh that either one's
## outfit wears with a skin of its own (CharacterModel.bundle_def "skins": NIGHT ALPHA wears NEON
## STRIKER's mask and SHADOW OPS' gloves with its own textures) is never shared: a NEON STRIKER
## beside a NIGHT ALPHA hero keeps his own mask, a NIGHT ALPHA member his own skins. (What is shared
## stays right when either one changes outfit later: a skin is always a copy made for its model,
## CharacterModel._apply_skins, and the shared base materials are never changed.)
func _share_looks(cm: CharacterModel) -> void:
	var skinned := {}
	for b: String in [cm.bundle, model.bundle if model else ""]:
		for n: String in (CharacterModel.bundle_def(b).get("skins", {}) as Dictionary):
			skinned[n] = true
	for n: String in cm.meshes:
		var mine := cm.meshes[n] as MeshInstance3D
		mine.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		if skinned.has(n):
			continue
		var hero := model.meshes.get(n) as MeshInstance3D if model else null
		if hero == null or hero.mesh != mine.mesh:
			continue
		for s in mine.mesh.get_surface_count():
			var mat := hero.get_surface_override_material(s)
			if mat:
				mine.set_surface_override_material(s, mat)


## A member's name or leader mark kept on its model as data (a Label3D on render layer 0: never
## drawn; the 2D LobbyPlate shows them).
static func _plate(text: String) -> Label3D:
	var l := Label3D.new()
	l.text = text
	l.layers = 0
	return l


## The name plates' places this frame: each under its character's feet (LobbyPlate.place; in the
## line-up on its platform's front rim), then, nearest the camera first (lowest on screen), a plate
## that would overlap one already placed or the mode card moves up just clear of it. In the line-up
## the voice pill stands beside the hero's plate (pill_place), not under it, with TALK beside it
## under PUSH TO TALK: a member's plate keeps clear of the two as well (on a 16:9 phone TALK reaches
## under the plate of the member on the hero's right).
func _place_plates() -> void:
	var shown: Array = []
	for p2: Variant in [_hero_plate] + _member_plates.values():
		if p2 is LobbyPlate and is_instance_valid(p2):
			(p2 as LobbyPlate).lineup = _lineup_on
			if (p2 as LobbyPlate).place():
				shown.append(p2)
	shown.sort_custom(func(a: LobbyPlate, b: LobbyPlate) -> bool: return a.global_position.y > b.global_position.y)
	var taken: Array = []
	if mode_card and mode_card.is_visible_in_tree():
		taken.append(mode_card.get_global_rect().grow(4.0))
	var pill := _main_ui.get_node_or_null(^"VoicePill") as VoiceButtons
	if pill and pill.visible and not _lineup_on:
		taken.append(pill.get_global_rect())
	for p2: LobbyPlate in shown:
		var r := Rect2(p2.global_position, p2.size)
		for _i in 4:
			var hit := false
			for t: Rect2 in taken:
				if t.intersects(r):
					r.position.y = t.position.y - r.size.y - 4.0
					hit = true
			if not hit:
				break
		p2.global_position = r.position
		taken.append(r)
		if _lineup_on and p2 == _hero_plate and pill and pill.visible:
			var w := VoiceButtons.PILL.x + (6.0 + VoiceButtons.TALK.x if pill.talk and pill.talk.visible else 0.0)
			taken.append(Rect2(r.end.x + LobbyPlate.PILL_GAP, r.position.y + (r.size.y - VoiceButtons.PILL.y) * 0.5, w, VoiceButtons.PILL.y).grow(2.0))
	if _lineup_on and _hero_plate and _hero_plate.visible:
		_pill_at = Vector2(_hero_plate.global_position.x + _hero_plate.size.x + LobbyPlate.PILL_GAP,
			_hero_plate.global_position.y + (_hero_plate.size.y - VoiceButtons.PILL.y) * 0.5).round()
	elif not _lineup_on:
		_pill_at = _solo_pill_spot()


## The voice pill's top-left on screen: in the line-up beside the hero's plate (worked out with the
## plates each frame); alone over the chat strip (_solo_pill_spot); Vector2.INF when the pill keeps
## its own place under the hero's feet (no chat strip).
var _pill_at := Vector2.INF
## Alone, the gap between the voice pill and the chat strip under it (room for the pill's note).
const SOLO_PILL_GAP := 24.0


## Alone nothing sits on the hero (since 1.14; the plate and the pill belong to the line-up): the
## voice pill stands at the left over the chat strip, flush with its left edge (a phone's cutout
## moves both).
func _solo_pill_spot() -> Vector2:
	var strip := _main_ui.get_node_or_null(^"ChatStrip") as Control if _main_ui else null
	if strip == null:
		return Vector2.INF
	return (strip.global_position - Vector2(0.0, SOLO_PILL_GAP + VoiceButtons.PILL.y)).round()


func pill_place() -> Vector2:
	return _pill_at


## This player's own plate: the name, the level, the flag when leading a group, the leave glyph in
## a group (polled with START's gate and on every group change). A CUSTOM ROOM is a group too,
## but it is left on its own page (LEAVE / CLOSE ROOM): no leave glyph there.
func _refresh_hero_plate() -> void:
	if _hero_plate == null:
		return
	if _hero_plate.anchor == null and model != null:
		_hero_plate.anchor = model
	_hero_plate.ring = HERO_RING
	_hero_plate.platform_r = PLATFORM_R
	var grouped := LobbyTeam.in_group()
	_hero_plate.show_member(String(Game.profile.name), Game.level(), grouped and LobbyTeam.is_leader(),
		grouped and not Game.cloud_service().in_room())


## What START does for a mode, a team size and LONE WOLF's DUEL (`group_n`: the group's players,
## 0 or 1 for a solo): TRAINING GROUND "training" (the 1 vs 1 against the bot) or "training_team"
## (DUO / SQUAD against bots on this phone); LONE WOLF SOLO "quick" (QUICK MATCH) alone, in a group
## "solo_group" (dimmed: SOLO is played without a group, the QUICK MATCH search is one player's);
## DUEL "duel" in a group of exactly two (start_duel), "duel_invite" with no friend in the group
## (dimmed: INVITE A FRIEND TO DUEL), "duel_group" in a group of 3 or 4 (dimmed); DUO / SQUAD
## "team_search" (the group's DUO / SQUAD: Cloud.group_start) or "team_later" (online teams off).
static func start_route(m: String, size: int, teams_online := Game.TEAMS_ONLINE, group_n := 0, duel := false) -> String:
	if m == "lonewolf":
		if size <= 1 and duel:
			if group_n == 2:
				return "duel"
			return "duel_invite" if group_n < 2 else "duel_group"
		if size <= 1:
			return "quick" if group_n < 2 else "solo_group"
		return "team_search" if teams_online else "team_later"
	return "training_team" if size > 1 else "training"


## The routes START cannot play now, with the reason the dimmed START shows (start_gate).
const GATE_REASONS := {"duel_invite": "INVITE A FRIEND TO DUEL", "duel_group": "A DUEL IS FOR A GROUP OF TWO",
	"solo_group": "SOLO PLAYS WITHOUT A GROUP"}


## Why START cannot play the mode card's choice now ("" when it can): GATE_REASONS of its route.
static func start_gate(m: String, size: int, group_n: int, duel: bool) -> String:
	return String(GATE_REASONS.get(start_route(m, size, Game.TEAMS_ONLINE, group_n, duel), ""))


## The mode card's opacity while this phone is in a CUSTOM ROOM (dimmed: the room holds the mode).
const MODE_CARD_DIM := 0.45


## Whether this phone hosts a CUSTOM ROOM or sits in one (Cloud.in_room; a host's room open before
## its group exists too). Then the lobby never leaves the room by itself: START reads IN ROOM and
## opens the room's page again, as do the dimmed mode card and SELECT MODE's TRAINING, and the top
## tab RoomTab ("IN ROOM n/m") leads back to it (1.11.0's START played a TRAINING match there and
## closed the room for everyone in it). The room is left only on its page (X: CLOSE THIS ROOM? /
## LEAVE THIS ROOM?).
static func in_room_now(cloud: Cloud) -> bool:
	return cloud != null and (cloud.in_room() or cloud.room_code != "")


## The top tab's text in a room: "IN ROOM n/m" (the players in it and its places, as the room's
## page counts them: RoomCount), "IN ROOM" before the room's group exists, "" out of a room.
static func room_tab_text(cloud: Cloud) -> String:
	if not in_room_now(cloud):
		return ""
	if not cloud.in_room():
		return "IN ROOM"
	return "IN ROOM %d/%d" % [cloud.group_members().size(), NetGroup.cap(int(cloud.group.get("size", 1)), true)]


## Back to the room's page (START's IN ROOM, the dimmed mode card, the top tab): what is open over
## the lobby closes first.
func open_room_page() -> void:
	close_layers()
	friends.open("room")


## The top tab RoomTab: a small yellow plate hanging from the top centre (as the search tab), with
## the room's count; a tap opens the room's page (open_room_page).
func _build_room_tab() -> Button:
	var b := Button.new()
	b.name = "RoomTab"
	b.visible = false
	b.focus_mode = Control.FOCUS_NONE
	b.set_anchors_preset(Control.PRESET_CENTER_TOP)
	b.offset_left = -130.0
	b.offset_right = 130.0
	b.offset_top = 0.0
	b.offset_bottom = UI.TOUCH_MIN
	b.add_theme_font_override("font", UI.font("heavy"))
	b.add_theme_font_size_override("font_size", 22)
	for st in ["font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color"]:
		b.add_theme_color_override(st, SearchTab.INK_DARK)
	var plate := UI.chamfer(UI.ACCENT, 14, 2, UI.ACCENT_EDGE, 10.0, ["bl", "br"])
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, plate)
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		open_room_page())
	return b


## Every frame: the top tab shows in a room while the lobby is in view (no popup, page, panel or
## window over it; no search tab, no match loading) and follows the room's count.
func _follow_room() -> void:
	if room_tab == null:
		return
	var t := room_tab_text(Game.cloud_service())
	var shown := t != "" and dialogs.modal == null and dialogs.size_box == null and _find_settings() == null \
		and profile_ui.layer == null and wardrobe == null and not search_tab.is_shown() and not start_btn.disabled
	if room_tab.visible != shown:
		room_tab.visible = shown
	if shown and room_tab.text != t:
		room_tab.text = t


## The match on this phone loads now (Game.team_match set by the caller: {} for the 1 vs 1). Not
## while a paid challenge holds this phone (G1, ServerApi.local_match_why): its notice instead, and
## the caller's choices for it (the target dummy, a team against bots) go.
func load_match() -> void:
	var why := Server.local_match_why()
	if why != "":
		Game.practice = false
		Game.team_match = {}
		dialogs.notice(ServerApi.PAID_MATCH_TITLE, why)
		return
	Game.online = false
	start_btn.disabled = true
	UI.set_caption(start_btn, "LOADING")
	Loading.start_match(self)


func _select_mode() -> void:
	dialogs.select_mode()


func _open_settings() -> void:
	if _find_settings():
		return
	var sp := SettingsPanel.new()
	ui.add_child(sp)


func _find_settings() -> SettingsPanel:
	for c in ui.get_children():
		if c is SettingsPanel:
			return c
	return null


# ---------------------------------------------------------------- the parts in their own files

func _edit_name(first := false) -> void:
	dialogs.edit_name(first)


func _open_friends(kind := "online") -> void:
	friends.open(kind)


func _open_wardrobe() -> void:
	wardrobe_ui.open()


func _open_profile() -> void:
	profile_ui.open()


func _close_wardrobe() -> void:
	wardrobe_ui.close()


## Moves the camera to a view (the wardrobe's or the main one) over the next 0.45 s.
func _move_camera(pos: Vector3, look: Vector3) -> void:
	# start from where the camera looks now (also mid-transition)
	_cam_from_pos = camera.position
	_cam_from_look = camera.position + (-camera.global_basis.z) * camera.position.distance_to(_cam_to_look)
	_cam_to_pos = pos
	_cam_to_look = look
	_cam_t = 0.0


# ---------------------------------------------------------------- input / anim

func _modal_open() -> bool:
	return _modal != null or dialogs.size_box != null or _find_settings() != null or profile_ui.layer != null


func _input(event: InputEvent) -> void:
	if event is InputEventScreenTouch:
		var t := event as InputEventScreenTouch
		if t.pressed and _drag_index == -1 and not _modal_open() and _in_drag_zone(t.position):
			_drag_index = t.index
		elif not t.pressed and t.index == _drag_index:
			_drag_index = -1
	elif event is InputEventScreenDrag:
		var d := event as InputEventScreenDrag
		if d.index == _drag_index:
			var vs := get_viewport().get_visible_rect().size
			# a full turn in about one screen width of drag, any way round (360 degrees)
			model.rotation.y = wrapf(model.rotation.y + d.relative.x / maxf(vs.x, 1.0) * 6.0, -PI, PI)
			hero_yaw = model.rotation.y
			_idle_t = 0.0


## Where a drag turns the character: around it, clear of the bars and the mode card (in the
## line-up only round the hero, not over the members beside him).
func _in_drag_zone(p: Vector2) -> bool:
	var vs := get_viewport().get_visible_rect().size
	var x := p.x / vs.x
	var y := p.y / vs.y
	if wardrobe:
		return x > 0.62 and y > 0.1 and y < 0.68
	if _lineup_on:
		return x > hero_x() - 0.1 and x < hero_x() + 0.09 and y > 0.1 and y < 0.8
	return x > hero_x() - 0.22 and x < hero_x() + 0.16 and y > 0.1 and y < 0.86


func _process(delta: float) -> void:
	_time += delta
	_idle_t += delta
	friends.process(delta)
	_chat_t -= delta
	if _chat_t <= 0.0:
		_chat_t = 0.5
		_refresh_chat_strip()
	if _cam_t < 1.0:
		_cam_t = minf(1.0, _cam_t + delta / 0.45)
		var k := 1.0 - pow(1.0 - _cam_t, 3.0)
		camera.position = _cam_from_pos.lerp(_cam_to_pos, k)
		camera.look_at(_cam_from_look.lerp(_cam_to_look, k))
	if start_btn and not start_btn.disabled:
		var s := 1.0 + sin(_time * 3.2) * 0.012
		start_btn.pivot_offset = start_btn.size * 0.5
		start_btn.scale = Vector2(s, s)
	if start_btn:
		start_btn.queue_redraw()
	wardrobe_ui.process()
	profile_ui.process(delta)
	team.process(delta)
	social.process()
	_follow_search(delta)
	_follow_room()
	if group_view:
		group_view.visible = wardrobe == null      # the wardrobe's view is the hero's alone
	_sync_lineup()
	_place_plates()
	if _add_btn:
		var c := Game.cloud_service()
		_add_btn.visible = add_shown(dialogs.size_box != null, c.in_group(), c.in_room(), LobbyTeam.players())
	_gate_t -= delta
	if _gate_t <= 0.0:
		_gate_t = 0.25
		update_start_gate()
		_refresh_hero_plate()


## Android back: closes the top-most layer (settings, the TEAM box, a popup: its own way
## back, PROFILE, the wardrobe); with nothing open it cancels a running search (the search tab's X), else asks before
## quitting; while START's match loading runs it does nothing.
func _notification(what: int) -> void:
	if what != NOTIFICATION_WM_GO_BACK_REQUEST:
		return
	if start_btn and start_btn.disabled:
		return                      # the match is loading
	var sp := _find_settings()
	if sp and not sp.covered():
		return                      # the panel closes itself
	if _modal:                      # (also a popup that came in over the settings panel or the size box)
		dialogs.back()
	elif dialogs.size_box:
		dialogs.close_size_box()
	elif profile_ui.layer:
		profile_ui.close()
	elif wardrobe:
		_close_wardrobe()
	elif search_kind() != "" and search_tab.on_cancel.is_valid():
		cancel_search()             # with no window open, back cancels the search (not a member's)
	else:
		dialogs.confirm_quit()
