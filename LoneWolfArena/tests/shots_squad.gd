extends Node
## Screenshot tour of the group's LINE-UP (Lobby.show_group_members, the owner's squad concept):
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_squad.gd   (and 1280x720)
## Made-up members; the online service is held still and pointed at a closed local port. The hero
## wears NIGHT ALPHA. s01 a group of 4 this player leads (the hero in front a little left of the
## middle, the members beside him on their platforms: orange, purple, yellow), s02 a group of 3
## (ADD on the right), s03 a group of 2, s04 this player a member of 4 (the leader's crown on
## another plate, a tick on the own; WAITING FOR ... in START's place), s05 a member speaking and
## another one muted here, s05b PUSH TO TALK (TALK beside the pill), s06 the wardrobe opened from
## the group (the hero alone on the hexagonal podium), s07 the line-up again, s08 alone again (the
## hexagonal podium back).
## The checks of every line-up picture (_frame): everyone in frame (no head under the top bar's
## band, feet on screen), the hero in front the largest, the row's order from the left, the plates
## under the feet, apart, clear of the bottom bar, the chat strip, the mode card, START (or the
## member's WAITING plate) and ADD; the voice pill beside the hero's plate; each member's light on, a
## free place's off, the yard's emblem out of the row; ADD only while a place is free. Headless (no
## pictures) the checks run all the same. Returns the failed checks.

## The members wear the three new outfits as the line-up's design stands them (the row's places fill
## right of the hero, left of him, far right: VOID PHANTOM, BLAZE RUNNER, GOLD STRIKE).
const PEOPLE := [["tour-s-fox", "NIGHTFOX21", "phantom"], ["tour-s-kite", "KITE", "blaze"], ["tour-s-ember", "EMBER_7", "strike"]]
const HEIGHT := 1.8                     # the model's height (m), for its head on screen

var _fails := 0
var _ids: Array = []


func run(at: Node) -> int:
	OS.set_environment("LW_MQTT_URL", "ws://127.0.0.1:9")
	if DisplayServer.get_name() == "headless":
		get_tree().root.size = Vector2i(1560, 720)
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	var saved_settings: Dictionary = Game.settings.duplicate(true)
	await at.wait(1.5)
	var lobby := get_tree().current_scene as Lobby
	_check(lobby != null, "the lobby is up")
	if lobby == null:
		return _fails
	if lobby.dialogs.modal:
		lobby.dialogs.close_modal()
	var cloud := Game.cloud_service()
	cloud.set_process(false)                 # (held still: the made-up members never time out)
	cloud.status = "online"
	var my_was := cloud.my_id
	if cloud.my_id == "":
		cloud.my_id = "tour-s-me".sha256_text().left(32)
	Game.settings.graphics = 2
	Game.settings_changed.emit()
	Game.profile.name = "NIGHT_HOWL"
	Game.profile.bundle = CharacterModel.LEGENDARY_ID
	lobby.wear(CharacterModel.LEGENDARY_ID)
	lobby.refresh_player_card()              # (the player card's name: the tour's player, not the profile's)
	Game.mode = "lonewolf"
	Game.set_team_type("squad")
	lobby._refresh_mode()
	_ids = PEOPLE.map(func(p: Array) -> String: return String(p[0]).sha256_text().left(32))
	# A group of 4, this player leading: the full row.
	_set_group(cloud, cloud.my_id, 3)
	await at.wait(1.6)
	await _settle(at, lobby)
	_check(lobby.lineup_on() and not (lobby.find_child("HexPodium", true, false) as Node3D).visible
		and (lobby.find_child("LineUp", true, false) as Node3D).visible, "4: the row stands on round platforms, no hexagonal podium")
	_frame(lobby, 4, "4")
	_check(not _add(lobby).visible, "4: a full group, no ADD")
	var hero_plate := lobby.find_child("HeroPlate", true, false) as LobbyPlate
	_check(hero_plate != null and hero_plate.leader and hero_plate.can_leave and hero_plate.lineup, "4: the hero's plate: the crown, the leave glyph")
	await at.shot("s01_squad_4")
	# 3: the last one leaves (the others keep their places); ADD comes back on the right.
	_set_group(cloud, cloud.my_id, 2)
	await at.wait(1.2)
	await _settle(at, lobby)
	_frame(lobby, 3, "3")
	_check(_add(lobby).visible and _add(lobby).get_global_rect().position.x > lobby.get_viewport().get_visible_rect().size.x * 0.9,
		"3: a place is free, ADD on the right")
	_check(lobby.add_invites(), "3: ADD invites into the group")
	await at.shot("s02_squad_3")
	_set_group(cloud, cloud.my_id, 1)
	await at.wait(1.2)
	await _settle(at, lobby)
	_frame(lobby, 2, "2")
	_check(_add(lobby).visible, "2: ADD on the right")
	await at.shot("s03_squad_2")
	# This player a member of 4: the leader's crown on its plate, the own tick; WAITING FOR ...
	_set_group(cloud, _ids[0], 3)
	await at.wait(1.4)
	await _settle(at, lobby)
	_frame(lobby, 4, "member of 4")
	var crowned := 0
	for p2: LobbyPlate in lobby.find_children("MemberPlate_*", "LobbyPlate", true, false):
		if p2.leader:
			crowned += 1
			_check(p2.player_name == "NIGHTFOX21", "the crown on the leader's plate")
	_check(crowned == 1 and hero_plate != null and not hero_plate.leader, "a member: one crown (the leader's), the own plate ticked")
	var wait := lobby.find_child("GroupWaitLeader", true, false) as Control
	_check(wait != null and wait.is_visible_in_tree(), "a member: WAITING FOR NIGHTFOX21 TO START in START's place")
	await at.shot("s04_squad_member")
	# A member speaking, another muted here: their plates' mics.
	var hub := NetVoice.hub()
	NetVoice.set_muted(_ids[2], true)
	# (heard "in a minute": NetVoice.speaking counts the clock's milliseconds, and software rendering's
	# slow frames outlast its window between two of the tour's own)
	hub._heard[_ids[1]] = Time.get_ticks_msec() + 60000
	await at.wait(0.6)
	await _frames(3)
	var talking := _plate_of(lobby, "KITE")
	var muted := _plate_of(lobby, "EMBER_7")
	_check(talking != null and talking._speaking and muted != null and muted._muted, "a plate's mic: lit while the member speaks, slashed while muted")
	await at.shot("s05_squad_voice")
	NetVoice.set_muted(_ids[2], false)
	hub._heard.erase(_ids[1])
	# PUSH TO TALK with the mic on (the group's voice "connected" for the picture): TALK beside the
	# pill, clear of the members' plates and the lobby's controls.
	var voice_was := [Game.settings.get("mic_mode", NetVoice.OFF), Game.settings.get("push_to_talk", false), cloud._connected]
	Game.settings.mic_mode = NetVoice.ALL
	Game.settings.push_to_talk = true
	cloud._connected = true
	await at.wait(0.4)
	var talk := lobby.find_child("LobbyTalk", true, false) as Control
	for _i in 30:
		if talk == null or talk.is_visible_in_tree():
			break
		await _frames(1)
	await _frames(3)                         # (the plates' places follow TALK a frame later)
	_check(talk != null and talk.is_visible_in_tree(), "PUSH TO TALK: TALK beside the voice pill")
	if talk != null and talk.is_visible_in_tree():
		var talk_r := talk.get_global_rect()
		_check(lobby.get_viewport().get_visible_rect().encloses(talk_r), "TALK on the screen (%s)" % str(talk_r))
		for p2: LobbyPlate in lobby.find_children("MemberPlate_*", "LobbyPlate", true, false):
			var pr := p2.get_global_rect()
			var feet := lobby.camera.unproject_position(p2.anchor.global_position)
			_check(not talk_r.intersects(pr), "TALK clear of %s's plate" % p2.player_name)
			_check(pr.end.y >= feet.y - 4.0 and pr.position.y >= feet.y - 40.0,
				"%s's plate still at the feet beside TALK (%s, feet %.0f)" % [p2.player_name, str(pr), feet.y])
		for nm: String in ["BottomBar", "ChatStrip", "ModeCard", "StartButton", "GroupWaitLeader", "AddFriendButton"]:
			var c := lobby.find_child(nm, true, false) as Control
			_check(c == null or not c.is_visible_in_tree() or not talk_r.intersects(c.get_global_rect()), "TALK clear of %s" % nm)
	await at.shot("s05b_squad_talk")
	Game.settings.mic_mode = voice_was[0]
	Game.settings.push_to_talk = voice_was[1]
	cloud._connected = voice_was[2]
	await at.wait(0.2)
	# The wardrobe from the group: the hero alone on the hexagonal podium; closed, the row again.
	_set_group(cloud, cloud.my_id, 3)
	await at.wait(1.0)
	lobby._open_wardrobe()
	await at.wait(1.2)
	var gv := lobby.find_child("GroupMembers", true, false) as Node3D
	_check(not lobby.lineup_on() and (lobby.find_child("HexPodium", true, false) as Node3D).visible
		and not (lobby.find_child("LineUp", true, false) as Node3D).visible and gv != null and not gv.visible,
		"the wardrobe: the hero alone on the hexagonal podium")
	_check(is_equal_approx(lobby.model.position.y, Lobby.PODIUM_TOP) and _wolf(lobby) == LobbyAura.LAYERS.AuraWolf[2],
		"the wardrobe: the hero on the podium's top, the wolf as alone")
	await at.shot("s06_squad_wardrobe")
	lobby._close_wardrobe()
	await at.wait(1.4)
	await _settle(at, lobby)
	_check(lobby.lineup_on() and gv.visible, "the wardrobe closed: the row again")
	_frame(lobby, 4, "after the wardrobe")
	await at.shot("s07_squad_back")
	# Alone again: the hexagonal podium back, the camera on the hero alone.
	cloud.group = {}
	cloud._grp = {}
	cloud.group_changed.emit()
	await at.wait(1.4)
	await _settle(at, lobby)
	_check(not lobby.lineup_on() and (lobby.find_child("HexPodium", true, false) as Node3D).visible
		and not (lobby.find_child("LineUp", true, false) as Node3D).visible and is_equal_approx(lobby.hero_x(), Lobby.HERO_X),
		"alone again: the hexagonal podium, the hero in the middle")
	var px := lobby.camera.unproject_position(lobby.model.global_position).x / lobby.get_viewport().get_visible_rect().size.x
	_check(absf(px - Lobby.HERO_X) < 0.02, "alone: the hero stands in the middle (%.3f)" % px)
	_check(is_equal_approx(lobby.model.position.y, Lobby.PODIUM_TOP) and _wolf(lobby) == LobbyAura.LAYERS.AuraWolf[2],
		"alone: the hero back on the podium's top, the wolf as before")
	_check((lobby.get_node(^"KeyLight") as SpotLight3D).spot_angle == Lobby.KEY_ANGLE[0]
		and (lobby.get_node(^"FillLight") as OmniLight3D).position == Lobby.FILL_POS[0], "alone: the key and fill lights on the hero again")
	_check(_add(lobby).visible, "alone: ADD on the right")
	var lit := 0
	for k in Lobby.MEMBER_SPOTS.size():
		var l := lobby.find_child("MemberLight_%d" % (k + 1), true, false) as Light3D
		lit += 1 if l == null or l.is_visible_in_tree() else 0
	_check(lit == 0 and (lobby.find_child("YardEmblem", true, false) as Node3D).visible, "alone: the members' lights off, the yard's emblem back")
	await at.shot("s08_alone_again")
	cloud.my_id = my_was
	Game.profile = saved_profile
	Game.settings = saved_settings
	Game.settings_changed.emit()
	print("SHOTS_SQUAD fails=%d" % _fails)
	return _fails


## A made-up group: this player and the first `others` of PEOPLE, led by this player or by the
## first of them (`leader`); the leader first, as Cloud keeps it.
func _set_group(cloud: Cloud, leader: String, others: int) -> void:
	var me := {"id": cloud.my_id, "name": String(Game.profile.name), "bundle": String(Game.profile.bundle)}
	var mem: Array = []
	for i in others:
		var p: Array = PEOPLE[i]
		mem.append({"id": _ids[i], "name": p[1], "bundle": p[2]})
	mem.insert(0 if leader == cloud.my_id else 1, me)
	var key := Crypto.new().generate_random_bytes(32)
	cloud._grp = {"gid": "d4".repeat(16), "aes": key, "mac": key, "seq": 0, "their": {}, "seen": {}, "invited": {}, "beat_t": 3.0,
		"join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "joining": false, "manual": false}
	NetGroup.arrange(mem, 4, false)
	cloud.group = {"gid": "d4".repeat(16), "leader": leader, "status": "idle", "mode": "lonewolf", "size": 4, "members": mem}
	cloud.group_changed.emit()


## Waits (4 s at most) for the row to settle: the members who left gone, the platforms' scale-ins
## and scale-outs and the camera's move over (software rendering's slow frames stretch them past a
## fixed wait).
func _settle(at: Node, lobby: Lobby) -> void:
	for _i in 20:
		var busy := lobby.find_child("GroupModelGone*", true, false) != null or lobby._cam_t < 1.0
		for p: Node in (lobby.find_child("LineUp", true, false) as Node3D).get_children():
			if (p as Node3D).visible and not (p as Node3D).scale.is_equal_approx(Vector3.ONE):
				busy = true
		if not busy:
			return
		await at.wait(0.2)


## Waits `n` drawn frames (under software rendering a timer's seconds can pass within one frame).
func _frames(n: int) -> void:
	for _i in n:
		await get_tree().process_frame


func _add(lobby: Lobby) -> Control:
	return lobby.find_child("AddFriendButton", true, false) as Control


## The aura's wolf's centre now (Vector2.ZERO without the aura). (changed on purpose in 1.14: the
## shader's "offset" became "centre", a Vector2: right as seen and up from the hero's soles)
func _wolf(lobby: Lobby) -> Vector2:
	var w := lobby.aura.find_child("AuraWolf", false, false) as MeshInstance3D if lobby.aura else null
	return (w.material_override as ShaderMaterial).get_shader_parameter("centre") if w else Vector2.ZERO


func _plate_of(lobby: Lobby, who: String) -> LobbyPlate:
	for p2: LobbyPlate in lobby.find_children("MemberPlate_*", "LobbyPlate", true, false):
		if p2.player_name == who:
			return p2
	return null


## The line-up as a player sees it: `n` players in one row in frame, the hero in front the largest,
## the plates under the feet clear of the lobby's controls and of each other, the pill beside the
## hero's plate.
func _frame(lobby: Lobby, n: int, what: String) -> void:
	var vs := lobby.get_viewport().get_visible_rect().size
	var cam := lobby.camera
	var blocks := {}
	for nm: String in ["BottomBar", "ChatStrip", "ModeCard", "StartButton", "GroupWaitLeader", "MatchingPlate", "AddFriendButton", "TeamBar", "PlayerCard"]:
		var c := lobby.find_child(nm, true, false) as Control
		if c and c.is_visible_in_tree():
			blocks[nm] = c.get_global_rect()
	var models: Array = [lobby.model]
	var gv := lobby.find_child("GroupMembers", true, false)
	for c: Node in gv.get_children():
		if c is CharacterModel and not String(c.name).begins_with("GroupModelGone") and not c.is_queued_for_deletion():
			models.append(c)
	_check(models.size() == n, "%s: %d players in the row (%d)" % [what, n, models.size()])
	var hero_h := 0.0
	var xs: Array = []
	for cm: CharacterModel in models:
		var feet := cam.unproject_position(cm.global_position)
		var head := cam.unproject_position(cm.global_position + Vector3(0, HEIGHT * cm.scale.y, 0))
		var h := feet.y - head.y
		var who := "the hero" if cm == lobby.model else String(cm.name)
		_check(head.y >= 56.0 and feet.y < vs.y - 60.0 and feet.x > vs.x * 0.06 and feet.x < vs.x * 0.94,
			"%s: %s in frame (head %.0f, feet %.0f at x %.0f)" % [what, who, head.y, feet.y, feet.x])
		for b: String in blocks:
			_check(not (blocks[b] as Rect2).grow(4.0).has_point(feet), "%s: %s's feet clear of %s" % [what, who, b])
		if cm == lobby.model:
			hero_h = h
		else:
			_check(h < hero_h - 8.0, "%s: the hero is the largest (%s %.0f px, the hero %.0f)" % [what, who, h, hero_h])
			_check(cam.unproject_position(lobby.model.global_position).y > feet.y + 8.0, "%s: the hero stands in front of %s" % [what, who])
		xs.append([feet.x, who])
	xs.sort_custom(func(a: Array, b: Array) -> bool: return float(a[0]) < float(b[0]))
	var order: Array = xs.map(func(e: Array) -> String: return String(e[1]))
	var want := {2: ["the hero", "GroupModel_1"], 3: ["GroupModel_2", "the hero", "GroupModel_1"],
		4: ["GroupModel_2", "the hero", "GroupModel_1", "GroupModel_3"]}
	_check(order == want[n], "%s: the row from the left %s" % [what, str(order)])
	var hx := cam.unproject_position(lobby.model.global_position).x / vs.x
	_check(absf(hx - Lobby.HERO_X_GROUP) < 0.02, "%s: the hero a little left of the middle (%.3f)" % [what, hx])
	# the round platforms: the hero's and each taken spot's, grown; the free spots' gone
	var row := lobby.find_child("LineUp", true, false) as Node3D
	var taken := ["Platform_0"]
	for cm: CharacterModel in models:
		if cm != lobby.model:
			taken.append("Platform_%s" % String(cm.name).trim_prefix("GroupModel_"))
	for k in 4:
		var plat := row.get_node_or_null("Platform_%d" % k) as Node3D
		var want_on := taken.has("Platform_%d" % k)
		_check(plat != null and plat.visible == want_on and (not want_on or plat.scale.is_equal_approx(Vector3.ONE)),
			"%s: Platform_%d %s" % [what, k, "under its player" if want_on else "gone (a free place)"])
	_check(is_equal_approx(lobby.model.position.y, Lobby.LINEUP_TOP), "%s: the hero on his platform" % what)
	# each member in a light of his ring colour (HIGH here), a free place's light off; the yard's
	# emblem out of the gap beside the hero
	for k in Lobby.MEMBER_SPOTS.size():
		var l := lobby.find_child("MemberLight_%d" % (k + 1), true, false) as Light3D
		var on := taken.has("Platform_%d" % (k + 1))
		_check(l != null and l.is_visible_in_tree() == on, "%s: MemberLight_%d %s" % [what, k + 1, "on its member" if on else "off (a free place)"])
	_check(not (lobby.find_child("YardEmblem", true, false) as Node3D).visible, "%s: the yard's emblem out of the row" % what)
	_check(_wolf(lobby) == LobbyAura.LINEUP_WOLF[1], "%s: the aura's wolf drawn in beside the hero" % what)
	var key := lobby.get_node(^"KeyLight") as SpotLight3D
	_check(key.spot_angle == Lobby.KEY_ANGLE[1] and (lobby.get_node(^"FillLight") as OmniLight3D).position == Lobby.FILL_POS[1],
		"%s: the key and fill lights take the row" % what)
	for cm: CharacterModel in models:
		var to := (cm.global_position + Vector3(0, 1.0, 0) - key.global_position).normalized()
		var deg := rad_to_deg(acos(to.dot(-key.global_transform.basis.z)))
		_check(deg < key.spot_angle - 4.0, "%s: %s inside the key light's cone (%.0f deg)" % [what, "the hero" if cm == lobby.model else String(cm.name), deg])
	# the plates: one under each player's feet, apart, clear of the controls
	var plates: Array = [lobby.find_child("HeroPlate", true, false)] + lobby.find_children("MemberPlate_*", "LobbyPlate", true, false)
	plates = plates.filter(func(p: Variant) -> bool: return p is LobbyPlate and not (p as Node).is_queued_for_deletion())
	_check(plates.size() == n, "%s: %d name plates" % [what, plates.size()])
	var rects: Array = []
	for p2: LobbyPlate in plates:
		var r := p2.get_global_rect()
		_check(p2.visible and p2.lineup and r.position.y >= vs.y * 0.6, "%s: %s's plate shows low, in the line-up's look (%s)" % [what, p2.player_name, str(r)])
		var feet := cam.unproject_position(p2.anchor.global_position)
		_check(r.position.y >= feet.y - 12.0 and r.position.y <= feet.y + 30.0, "%s: %s's plate under the feet (top %.0f, feet %.0f)" % [what, p2.player_name, r.position.y, feet.y])
		for b: String in blocks:
			_check(not r.intersects(blocks[b]), "%s: %s's plate clear of %s" % [what, p2.player_name, b])
		for o: Rect2 in rects:
			_check(not r.intersects(o.grow(2.0)), "%s: %s's plate apart from the others" % [what, p2.player_name])
		rects.append(r)
	var pill := lobby.find_child("VoicePill", true, false) as Control
	var hp := lobby.find_child("HeroPlate", true, false) as LobbyPlate
	if pill and hp:
		var pr := pill.get_global_rect()
		var hr := hp.get_global_rect()
		_check(pill.visible and pr.position.x >= hr.end.x and pr.position.x <= hr.end.x + 12.0
			and absf(pr.get_center().y - hr.get_center().y) <= 3.0, "%s: the voice pill beside the hero's plate (%s, %s)" % [what, str(pr), str(hr)])
		for b: String in blocks:
			_check(not pr.intersects(blocks[b]), "%s: the voice pill clear of %s" % [what, b])
		for o: Rect2 in rects:
			_check(o == hr or not pr.intersects(o), "%s: the voice pill clear of the members' plates" % what)


func _check(cond: bool, what: String) -> void:
	if not cond:
		_fails += 1
		print("FAIL ", what)
	else:
		print("ok   ", what)
