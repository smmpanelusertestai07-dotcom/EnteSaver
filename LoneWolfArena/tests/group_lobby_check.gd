extends Node
## GROUPS in the lobby (design/GROUPS.txt 1, UI), one copy of the game, run by tools/qa/run_checks.sh
## (step group_lobby) with a relay that is never there (LW_MQTT_URL=ws://127.0.0.1:9: nothing
## leaves the machine). Cloud's own group API, with no relay: the check puts a group in Cloud (its
## `group` and keys, as a roster or an invite brings them) and emits group_changed as Cloud does.
## Real taps where a player taps:
## - the solo view (since 1.14, the owner's concept), at 1560 x 720 and 1280 x 720: the hero fills
##   about 85% of the screen's height, the camera under his chest looking slightly up, nothing on
##   him (no name plate; the voice pill at the left over the chat strip);
## - a solo in LONE WOLF: no TEAM bar, no "+" plate by the hero; the mode card's TEAM panel (code,
##   COPY, the JOIN BY CODE and FILL EMPTY PLACES ticks, SOLO / DUO / SQUAD tiles that pick the
##   size); the social panel's "+" only on an online friend; an invite that cannot go out (no relay)
##   says so; its GROUP CODE keypad (JOIN BY CODE); a friend in a match (the announce's "im") reads
##   IN A MATCH there and in FRIENDS, "+" and DUEL 1 VS 1 greyed;
## - the leader of 4: the line-up (one row: one member left of the hero, two right, each on his
##   round platform, the hexagonal podium and the yard's emblem gone; each member in a light of his
##   ring colour that lights him alone, off on LOW; the voice pill beside the hero's plate, both clear
##   of the chat strip, with and without a camera cutout), name plates; the TEAM bar under the player card opens the TEAM panel: REMOVE on each other member (asked first)
##   drops them, DISBAND GROUP, + INVITE greyed (full), TEAMS, the 10-digit code with COPY unclipped,
##   all on the screen; a place free, the leader's ADD on the right opens the invite list;
## - START (leader, DUO): a group of 3 is told why it cannot start offline; a group of 2 searches:
##   the search tab with PLAYERS n/N and its X (no popup); TEAMS: the slot panel moves a member (Cloud.set_group_team);
## - a member: the TEAM panel's GROUP CODE with COPY only while the leader's JOIN BY CODE is on (else THE LEADER
##   SHARES THE GROUP CODE); WAITING FOR <LEADER> TO START in START's place, the LEADER mark on the leader's model,
##   the mode card follows the leader's mode and its TEAM panel is read-only; a place free, the
##   member's ADD opens the TEAM panel (only the leader invites); EXIT GROUP (asked first) leaves,
##   the models and their lights go, the hexagonal podium and the emblem come back;
## - GROUP INVITE: "<NAME> invites you to their group", waiting behind a question, ACCEPT;
## - the DUEL in a group of two: the leader's START shows MATCHING... until the member's phone
##   takes it; one never taken gives START back with a notice;
## - CUSTOM ROOM with slots: CREATE with SQUAD shows 8 places with the HOST tag; in a DUO room a
##   player who joined sits on ORANGE with the host's KICK, START goes once both teams have a
##   player, a tap on an empty place moves the host there, KICK removes the player (START waits
##   again); a player kicked out of a room is told so;
## - every touch target on the way is at least 56 px.
## Prints "GROUP LOBBY CHECK DONE bad=N".

var bad := 0
var at: Node
var cloud: Cloud
var ids := {}


func run(autotest: Node) -> int:
	at = autotest
	Game.profile.name_set = true         # (no first-start name prompt over the lobby)
	Game.practice = false
	Game.mode = "lonewolf"
	Game.team_size = 2
	if not await _until(func() -> bool: return get_tree().current_scene is Lobby, 30.0):
		return _done("the lobby never came up")
	cloud = Game.cloud_service()
	for n: String in ["ZORA", "ABEL", "KITE", "OFFLINE PAL", "VIPER"]:
		ids[n] = (n + " id").sha256_text().left(32)
	var first := get_tree().current_scene
	Game.goto_lobby()                    # a lobby built in LONE WOLF DUO
	var lobby := await _new_lobby(first)
	if lobby == null:
		return _done("the lobby did not open again")
	var saved_friends: Dictionary = Game.profile.friends
	await _solo_view(lobby)
	await _solo(lobby)
	await _leader(lobby)
	await _start_and_search(lobby)
	await _teams(lobby)
	await _member(lobby)
	await _group_invite(lobby)
	await _duel_plate(lobby)
	await _room(lobby)
	cloud.leave_group()
	Game.profile.friends = saved_friends
	Game.team_size = 1
	Game.mode = "training"
	return _done("")


## The solo view (since 1.14, the owner's concept of the lobby): the hero fills about 85% of the
## screen's height (his head under the top bar's middle, his soles on the podium above the bottom
## bar, the podium's glowing front edge in sight under them, not darkened by the screen's vignette),
## the camera under his chest (about 0.7 m over his soles) looking slightly up; nothing sits on him:
## no name plate, the voice pill at the left over the chat strip, clear of him. At 1560 x 720 and
## 1280 x 720 (the headless window is square).
func _solo_view(lobby: Lobby) -> void:
	var win := get_tree().root
	var win_was := win.size
	for sz: Vector2i in [Vector2i(1560, 720), Vector2i(1280, 720)]:
		win.size = sz
		await at.wait(1.2)
		var vs := lobby.get_viewport().get_visible_rect().size
		var cam := lobby.camera
		var feet := lobby.model.global_position
		var top := cam.unproject_position(feet + Vector3(0, 1.8, 0)).y / vs.y
		var soles := cam.unproject_position(feet).y / vs.y
		if top < 0.04 or top > 0.13 or soles < 0.85 or soles > 0.95:
			_fail("alone the hero does not fill about 85%% of the height at %s (head %.3f, soles %.3f)" % [str(sz), top, soles])
		# the podium's glowing front edge in sight under his feet, over the screen's bottom (the hexagon's
		# flat front side: its top radius 1 m times cos 30 in front of the podium's middle)
		var hex := lobby.find_child("HexPodium", true, false) as Node3D
		var edge := cam.unproject_position(hex.global_position + Vector3(0, Lobby.PODIUM_TOP, 0.866)).y / vs.y if hex else 2.0
		if edge <= soles or edge >= 1.0:
			_fail("alone the podium's front edge is not in sight under his feet at %s (%.3f)" % [str(sz), edge])
		# and it glows: the screen's vignette (full height, top to bottom) dims it by under a quarter
		var vig := lobby.find_child("Vignette", true, false) as TextureRect
		var shade := (vig.texture as GradientTexture2D).gradient.sample(clampf(edge, 0.0, 1.0)).a if vig else 1.0
		if shade > 0.25:
			_fail("alone the vignette darkens the podium's glowing edge at %s (%.2f)" % [str(sz), shade])
		var eye := cam.global_position.y - feet.y
		if eye < 0.4 or eye > 1.1 or -cam.global_transform.basis.z.y <= 0.0:
			_fail("alone the camera is not under his chest looking up at %s (%.2f m over his soles)" % [str(sz), eye])
		var plate := lobby.find_child("HeroPlate", true, false) as Control
		if plate == null or plate.visible:
			_fail("alone a name plate sits on the hero at %s" % str(sz))
		var pill := lobby.find_child("VoicePill", true, false) as Control
		var strip := lobby.find_child("ChatStrip", true, false) as Control
		var mid := cam.unproject_position(feet + Vector3(0, 0.9, 0))
		var half := absf(cam.unproject_position(feet + Vector3(0, 0.9, 0) + cam.global_transform.basis.x * 0.45).x - mid.x)
		var hero := Rect2(mid.x - half, top * vs.y, half * 2.0, (soles - top) * vs.y)
		if pill == null or not pill.is_visible_in_tree() or strip == null or not strip.is_visible_in_tree():
			_fail("alone no voice pill or no chat strip at %s" % str(sz))
		elif pill.get_global_rect().intersects(hero) or pill.get_global_rect().end.y > strip.global_position.y - 8.0 \
				or absf(pill.global_position.x - strip.global_position.x) > 1.5:
			_fail("alone the voice pill %s is not at the left over the chat strip %s, clear of the hero %s"
				% [str(pill.get_global_rect()), str(strip.get_global_rect()), str(hero)])
	win.size = win_was
	await at.wait(0.6)


## A solo in LONE WOLF (moved on purpose in round 7: the left GROUP column is gone): no TEAM bar
## and no "+" plate by the hero; the social panel's "+" invites (on the online friend only), an
## invite that cannot go out says so; a friend in a match reads IN A MATCH with "+" greyed; the
## social panel's GROUP CODE keypad joins by code; the mode card's TEAM panel has the code with
## COPY, the JOIN BY CODE and FILL EMPTY PLACES ticks and the SOLO / DUO / SQUAD tiles.
func _solo(lobby: Lobby) -> void:
	var team_bar := lobby.find_child("TeamBar", true, false) as Control
	if team_bar == null or team_bar.is_visible_in_tree():
		_fail("a solo sees the TEAM bar (only a group has one)")
	if lobby.find_child("GroupBar", true, false) != null or lobby.find_child("PodiumInvite", true, false) != null:
		_fail("the old GROUP column or the podium's + plate is still in the lobby")
	await _team_box_solo(lobby)
	Game.profile.friends = {ids.ZORA: {"name": "ZORA"}, ids["OFFLINE PAL"]: {"name": "ABBY"}}
	cloud.peers[ids.ZORA] = {"name": "ZORA", "bundle": "neon", "pk": "", "seen": Time.get_ticks_msec() + 600000}
	var arrow := lobby.find_child("SocialArrow", true, false) as Control
	await _tap(arrow)
	await at.wait(0.6)
	var popup := lobby.dialogs.modal
	var ask := popup.find_child("SocialInvite_" + Cloud.friend_code(ids.ZORA), true, false) as Button if popup else null
	var ask_off := popup.find_child("SocialInvite_" + Cloud.friend_code(ids["OFFLINE PAL"]), true, false) as Button if popup else null
	if ask == null or ask_off == null or ask.disabled or not ask_off.disabled:
		_fail("the social panel does not list the friends with \"+\" on the online one only")
		return
	_touch_ok(popup.find_child("SocialPanel", true, false))
	await at.shot("g01_group_invite_list")
	await _tap(ask)
	await at.wait(0.6)
	if not _find_text(lobby.get_node_or_null(^"NoticeLayer"), "ZORA COULD NOT BE REACHED") or not cloud.group.is_empty():
		_fail("an invite that cannot go out (no relay here) does not say so")
	lobby.dialogs.close_modal()
	cloud.peers.erase(ids.ZORA)
	# JOIN BY CODE: the social panel's keypad (the old GROUP column's JOIN BY CODE).
	await _tap(arrow)
	await at.wait(0.5)
	await _tap(lobby.dialogs.modal.find_child("SocialGroupCode", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.4)
	if lobby.dialogs.modal == null or lobby.dialogs.modal.find_child("CodeKeyGo", true, false) == null:
		_fail("JOIN BY CODE is not reachable from the social panel's GROUP CODE keypad")
	lobby.dialogs.close_modal()
	# A friend whose lobby announce says it plays a match: IN A MATCH, "+" and DUEL 1 VS 1 greyed.
	var friends_was: Dictionary = Game.profile.friends.duplicate(true)
	Game.profile.friends[ids.KITE] = {"name": "KITE"}
	cloud.peers[ids.KITE] = {"name": "KITE", "bundle": "default", "pk": "", "seen": Time.get_ticks_msec() + 600000, "im": true}
	await _tap(arrow)
	await at.wait(0.6)
	var row := lobby.dialogs.modal.find_child("SocialRow_" + Cloud.friend_code(ids.KITE), true, false) if lobby.dialogs.modal else null
	var ask_busy := lobby.dialogs.modal.find_child("SocialInvite_" + Cloud.friend_code(ids.KITE), true, false) as Button if lobby.dialogs.modal else null
	if ask_busy == null or not ask_busy.disabled or not _find_text(row, "IN A MATCH"):
		_fail("a friend in a match is not IN A MATCH with \"+\" greyed in the social panel")
	lobby.dialogs.close_modal()
	lobby.friends.open("friends")
	await at.wait(0.8)
	var duel := lobby.dialogs.modal.find_child("Duel_" + Cloud.friend_code(ids.KITE), true, false) as Button if lobby.dialogs.modal else null
	if duel == null or not duel.disabled or not _shows(lobby.dialogs.modal, "IN A MATCH"):
		_fail("a friend in a match is not IN A MATCH with DUEL 1 VS 1 greyed in FRIENDS")
	await at.shot("g01b_friend_in_match")
	cloud.peers[ids.KITE].erase("im")                     # back in the lobby (or an older build: no flag)
	cloud.peers_changed.emit()
	await at.wait(0.8)
	duel = lobby.dialogs.modal.find_child("Duel_" + Cloud.friend_code(ids.KITE), true, false) as Button if lobby.dialogs.modal else null
	if duel == null or duel.disabled or _shows(lobby.dialogs.modal, "IN A MATCH"):
		_fail("a friend back in the lobby does not read ONLINE with DUEL 1 VS 1 on again")
	lobby.dialogs.close_modal()
	cloud.peers.erase(ids.KITE)
	Game.profile.friends = friends_was
	await _social_live(lobby)


## The open social panel follows the players (round 8): a friend coming online through the relay's
## signals turns ONLINE with its picture and an enabled "+" without reopening the panel, nothing is
## rebuilt while nothing changed, and players online who are not friends show under PLAYERS ONLINE
## with ADD FRIEND (gone again when they leave).
func _social_live(lobby: Lobby) -> void:
	var friends_was: Dictionary = Game.profile.friends.duplicate(true)
	var pal := String(ids["OFFLINE PAL"])
	Game.profile.friends = {pal: {"name": "ABBY"}}
	cloud.peers.erase(pal)
	cloud.directory.erase(pal)
	await _tap(lobby.find_child("SocialArrow", true, false) as Control)
	await at.wait(0.6)
	var modal := lobby.dialogs.modal
	var code := Cloud.friend_code(pal)
	var plus := modal.find_child("SocialInvite_" + code, true, false) as Button if modal else null
	if plus == null or not plus.disabled or not _find_text(modal, "OFFLINE"):
		_fail("the social panel does not start with the friend OFFLINE (\"+\" greyed)")
		lobby.dialogs.close_modal()
		Game.profile.friends = friends_was
		return
	var built := lobby.social.rebuilds
	cloud.peers[pal] = {"name": "ABBY", "bundle": "default", "pk": "", "seen": Time.get_ticks_msec() + 600000}
	cloud.directory[pal] = {"id": pal, "name": "ABBY", "avatar": "neon", "level": 7}
	cloud.peers_changed.emit()
	cloud.directory_changed.emit()
	await at.wait(0.4)
	modal = lobby.dialogs.modal
	plus = modal.find_child("SocialInvite_" + code, true, false) as Button if modal else null
	var row := modal.find_child("SocialRow_" + code, true, false) if modal else null
	if plus == null or plus.disabled or not _find_text(row, "ONLINE") or row.find_child("RowAvatar", true, false) == null:
		_fail("a friend who came online does not turn ONLINE with a picture and an enabled \"+\" in the open panel")
	if lobby.social.rebuilds != built + 1:
		_fail("the two signals did not refill the rows exactly once (%d)" % (lobby.social.rebuilds - built))
	built = lobby.social.rebuilds
	cloud.peers_changed.emit()
	cloud.friends_changed.emit()
	await at.wait(0.3)
	if lobby.social.rebuilds != built:
		_fail("the social panel rebuilt its rows with nothing changed")
	# A reopen inside the panel (here RECENT and back to FRIENDS) keeps it following the players:
	# the old modal going away must not cut the new panel's signals.
	await _tap(lobby.dialogs.modal.find_child("SocialTab_recent", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.3)
	await _tap(lobby.dialogs.modal.find_child("SocialTab_friends", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.3)
	# PLAYERS ONLINE: a stranger online shows with ADD FRIEND; the panel follows it leaving.
	var vip := String(ids.VIPER)
	cloud.peers[vip] = {"name": "VIPER", "bundle": "default", "pk": "", "seen": Time.get_ticks_msec() + 600000}
	cloud.peers_changed.emit()
	await at.wait(0.4)
	modal = lobby.dialogs.modal
	var orow := modal.find_child("SocialOnline_" + Cloud.friend_code(vip), true, false) if modal else null
	if modal == null or modal.find_child("SocialOnlineHead", true, false) == null or orow == null \
			or orow.find_child("SocialAdd_" + Cloud.friend_code(vip), true, false) == null:
		_fail("a player online who is not a friend is not under PLAYERS ONLINE with ADD FRIEND")
	await at.shot("g01c_social_live")
	cloud.peers.erase(vip)
	cloud.peers_changed.emit()
	await at.wait(0.4)
	modal = lobby.dialogs.modal
	if modal != null and modal.find_child("SocialOnlineHead", true, false) != null:
		_fail("PLAYERS ONLINE stays with nobody in it")
	lobby.dialogs.close_modal()
	cloud.peers.erase(pal)
	cloud.directory.erase(pal)
	Game.profile.friends = friends_was


## The mode card's TEAM panel for a solo leader: the 10-digit code with COPY, the JOIN BY CODE tick
## (Cloud.code_join), the FILL EMPTY PLACES tick (setting team_fill) and a tile per size that picks
## it; everything inside the panel, nothing overlapping, every target 56 px.
func _team_box_solo(lobby: Lobby) -> void:
	if not await _until(func() -> bool: return cloud.group_code() != "", 20.0):     # (made once the key is ready)
		_fail("a solo has no GROUP CODE")
	var fig := lobby.mode_card.find_child("SizeBoxButton", true, false) as Control
	await _tap(fig)
	await at.wait(0.4)
	var box := lobby.dialogs.size_box
	var panel := box.find_child("SizeBoxPanel", true, false) as Control if box else null
	if panel == null:
		_fail("the mode card's figure does not open the TEAM panel")
		return
	var parts := ["GroupCodeRow", "GroupCode", "GroupCodeCopy", "GroupCodeSwitch", "TeamFillTick", "SizeTile_1", "SizeTile_2", "SizeTile_4"]
	for part: String in parts:
		var c := panel.find_child(part, true, false) as Control
		if c == null or not c.is_visible_in_tree() or not panel.get_global_rect().grow(0.5).encloses(c.get_global_rect()):
			_fail("the TEAM panel's %s is missing or clipped" % part)
	if _text(panel, "GroupCode").replace(" ", "").length() != Cloud.CODE_LEN:
		_fail("the TEAM panel's code is not %d digits (%s)" % [Cloud.CODE_LEN, _text(panel, "GroupCode")])
	_no_overlap([panel.find_child("GroupCodeRow", true, false), panel.find_child("GroupCodeSwitch", true, false),
		panel.find_child("TeamFillTick", true, false), panel.find_child("SizeTile_1", true, false)])
	_no_overlap([panel, lobby.mode_card, lobby.start_btn])
	_touch_ok(panel)
	await at.shot("g00_team_panel_solo")
	# JOIN BY CODE: the tick turns the switch on and off.
	var was := cloud.code_join
	await _tap(panel.find_child("GroupCodeSwitch", true, false) as Control)
	await at.wait(0.3)
	if cloud.code_join == was or lobby.dialogs.size_box == null:
		_fail("the TEAM panel's JOIN BY CODE tick does not switch Cloud.code_join (or closed the panel)")
	cloud.set_code_join(was)
	await at.wait(0.3)
	# FILL EMPTY PLACES: on by default, the tick flips the setting.
	var fill_was := bool(Game.settings.get("team_fill", true))
	box = lobby.dialogs.size_box
	await _tap(box.find_child("TeamFillTick", true, false) as Control if box else null)
	await at.wait(0.3)
	if bool(Game.settings.get("team_fill", true)) == fill_was:
		_fail("the FILL EMPTY PLACES tick does not change the setting")
	Game.settings.team_fill = fill_was
	await at.wait(0.3)
	# A tile picks its team type at once and the box stays open on it (1.12: as the reference's).
	box = lobby.dialogs.size_box
	await _tap(box.find_child("SizeTile_4", true, false) as Control if box else null)
	await at.wait(0.4)
	box = lobby.dialogs.size_box
	if Game.team_size != 4 or box == null or not bool((box.find_child("SizeTile_4", true, false) as Control).get_meta("on", false)):
		_fail("the TEAM panel's SQUAD tile does not pick SQUAD and stay open on it (team size %d)" % Game.team_size)
	await _tap(box.find_child("SizeTile_2", true, false) as Control if box else null)
	await at.wait(0.4)
	if Game.team_size != 2 or Game.team_type() != "duo":
		_fail("the TEAM panel's DUO tile does not pick DUO")
	lobby.dialogs.close_size_box()
	await at.wait(0.2)


## Taps the TEAM bar and gives the TEAM panel (null when it did not open).
func _open_team_panel(lobby: Lobby) -> Control:
	var team_bar := lobby.find_child("TeamBar", true, false) as Control
	if team_bar == null or not team_bar.is_visible_in_tree():
		_fail("no TEAM bar while in a group")
		return null
	await _tap(team_bar)
	await at.wait(0.4)
	var panel := lobby.dialogs.modal.find_child("TeamPanel", true, false) as Control if lobby.dialogs.modal else null
	if panel == null:
		_fail("the TEAM bar does not open the TEAM panel")
	return panel


## The leader of 4: three models besides the hero with name plates; REMOVE, DISBAND, INVITE greyed.
func _leader(lobby: Lobby) -> void:
	_set_group(cloud.my_id, "lonewolf", 2)
	await at.wait(0.6)
	var models := _models(lobby)
	if models.size() != 3:
		_fail("the line-up has %d member models, not 3" % models.size())
	var names: Array = []
	for cm: CharacterModel in models:
		var plate := cm.get_node_or_null(^"NamePlate") as Label3D
		names.append(plate.text if plate else "")
		var mark := cm.get_node_or_null(^"LeaderMark") as Label3D
		if mark == null or mark.visible:
			_fail("a member's model shows a LEADER mark while this player leads")
		if not cm.is_visible_in_tree() or cm.bundle == "":
			_fail("a member's model is hidden or has no outfit")
	names.sort()
	if names != ["ABEL", "KITE", "ZORA"]:
		_fail("the name plates are %s" % str(names))
	var heroes := lobby.find_children("*", "CharacterModel", true, false).filter(func(n: Node) -> bool: return not n.is_queued_for_deletion())
	if heroes.size() != 4:
		_fail("the lobby has %d character models, not the hero + 3" % heroes.size())
	# (moved on purpose, the squad line-up) Everyone in one row facing the camera: the hero in front
	# a little left of the middle, the first member on his right, the second on his left, the third
	# further right, each on his own round platform (the hexagonal podium gives way); no + plate.
	if not is_equal_approx(lobby.hero_x(), Lobby.HERO_X_GROUP) or not lobby.lineup_on():
		_fail("the line-up does not stand with members in the group")
	await at.wait(0.6)
	var hero_px := lobby.camera.unproject_position(lobby.model.global_position).x
	var sides := [0, 0]
	for cm: CharacterModel in models:
		sides[0 if lobby.camera.unproject_position(cm.global_position).x < hero_px else 1] += 1
	if sides != [1, 2]:
		_fail("the row is not one member left of the hero and two right (%s)" % str(sides))
	var hex := lobby.find_child("HexPodium", true, false) as Node3D
	var row := lobby.find_child("LineUp", true, false) as Node3D
	if hex == null or hex.visible or row == null or not row.visible:
		_fail("the hexagonal podium does not give way to the line-up's platforms")
	else:
		for n in 4:
			var plat := row.get_node_or_null("Platform_%d" % n) as Node3D
			if plat == null or not plat.visible or not plat.scale.is_equal_approx(Vector3.ONE):
				_fail("Platform_%d does not stand under its character" % n)
	if not is_equal_approx(lobby.model.position.y, Lobby.LINEUP_TOP):
		_fail("the hero does not stand on his round platform (%.2f)" % lobby.model.position.y)
	var key := lobby.get_node_or_null(^"KeyLight") as SpotLight3D
	var fill := lobby.get_node_or_null(^"FillLight") as OmniLight3D
	if key == null or fill == null or key.spot_angle != Lobby.KEY_ANGLE[1] or fill.position != Lobby.FILL_POS[1]:
		_fail("the key and fill lights do not take the whole row")
	else:
		for cm: CharacterModel in models:
			var to := (cm.global_position + Vector3(0, 1.0, 0) - key.global_position).normalized()
			if rad_to_deg(acos(to.dot(-key.global_transform.basis.z))) > key.spot_angle - 4.0:
				_fail("%s stands outside the key light's cone" % cm.name)
	var emblem := lobby.find_child("YardEmblem", true, false) as Node3D
	if emblem == null or emblem.visible:
		_fail("the yard's emblem still stands beside the hero in the line-up")
	await _member_lights(lobby, models)
	# The voice's mic / speaker pill stands beside the hero's plate under his feet; the two stay
	# clear of the chat strip with the hero further left, also with a left camera cutout (the strip
	# moves right, the 3D hero does not).
	var win := get_tree().root
	var win_was := win.size
	win.size = Vector2i(1280, 720)          # (a 16:9 phone: the headless window is square)
	for cut: float in [0.0, 90.0]:
		UI.margins_for_test = Vector2(cut, 0.0)
		await at.wait(1.2)
		var pill := lobby.find_child("VoicePill", true, false) as Control
		var plate := lobby.find_child("HeroPlate", true, false) as Control
		var strip := lobby.find_child("ChatStrip", true, false) as Control
		if pill == null or not pill.is_visible_in_tree() or plate == null or not plate.is_visible_in_tree():
			_fail("no voice pill or hero plate under the hero in the line-up (cutout %d)" % int(cut))
			continue
		var pr := pill.get_global_rect()
		var hr := plate.get_global_rect()
		if absf(pr.position.x - hr.end.x - LobbyPlate.PILL_GAP) > 1.5 or absf(pr.get_center().y - hr.get_center().y) > 1.5:
			_fail("the voice pill %s does not stand beside the hero's plate %s (cutout %d)" % [str(pr), str(hr), int(cut)])
		if strip == null or not strip.is_visible_in_tree() or strip.get_global_rect().intersects(pr) or strip.get_global_rect().intersects(hr):
			_fail("the chat strip %s runs into the hero's plate %s or the voice pill %s (cutout %d)" % [str(strip.get_global_rect() if strip else Rect2()), str(hr), str(pr), int(cut)])
		# a 16:9 phone sees less to the sides than the row's 2:1 (CAM_GROUP_ASPECT): the camera steps
		# back, every foot and plate stands clear above the bottom bar, the mode card and START
		var plates: Array = [plate] + lobby.find_children("MemberPlate_*", "LobbyPlate", true, false)
		for nm: String in ["BottomBar", "ModeCard", "StartButton"]:
			var blk := lobby.find_child(nm, true, false) as Control
			if blk == null or not blk.is_visible_in_tree():
				continue
			for cm: CharacterModel in [lobby.model] + _models(lobby):
				if blk.get_global_rect().grow(4.0).has_point(lobby.camera.unproject_position(cm.global_position)):
					_fail("%s's feet stand behind %s at 16:9 (cutout %d)" % [cm.name, nm, int(cut)])
			for p2: Control in plates:
				if p2.is_visible_in_tree() and p2.get_global_rect().intersects(blk.get_global_rect()):
					_fail("%s runs into %s at 16:9 (cutout %d)" % [p2.name, nm, int(cut)])
	UI.margins_for_test = Vector2(-1, -1)
	# a 4:3 tablet sees less to the sides: the camera steps back, the whole row stays in frame
	win.size = Vector2i(960, 720)
	await at.wait(0.6)
	var vs43 := lobby.get_viewport().get_visible_rect().size
	for cm: CharacterModel in [lobby.model] + _models(lobby):
		var fx := lobby.camera.unproject_position(cm.global_position).x / vs43.x
		if fx < 0.08 or fx > 0.92:
			_fail("%s stands out of a 4:3 screen's frame (%.2f)" % [cm.name, fx])
	win.size = win_was
	await at.wait(0.3)
	var team_bar := lobby.find_child("TeamBar", true, false) as Control
	var card := lobby.find_child("PlayerCard", true, false) as Control
	if team_bar == null or not team_bar.is_visible_in_tree() or card == null or team_bar.get_global_rect().position.y < card.get_global_rect().end.y - 1.0:
		_fail("the TEAM bar is not under the player card")
	await at.shot("g02a_team_bar")
	var bar := await _open_team_panel(lobby)
	if bar == null:
		return
	for n in [1, 2, 3, 4]:
		if bar.find_child("GroupMember_%d" % n, true, false) == null or bar.find_child("SpeakMark_%d" % n, true, false) == null:
			_fail("no GroupMember_%d (with its speaking mark's place)" % n)
	if bar.find_child("GroupRemove_1", true, false) != null or bar.find_child("GroupRemove_2", true, false) == null \
			or bar.find_child("GroupRemove_4", true, false) == null:
		_fail("REMOVE is not on every other member only")
	if bar.find_child("GroupDisband", true, false) == null or bar.find_child("GroupExit", true, false) != null:
		_fail("the leader does not see DISBAND GROUP (alone)")
	if bar.find_child("GroupMember_1", true, false).find_child("LeaderTag", true, false) == null:
		_fail("the leader's row has no leader flag")
	# (moved on purpose: a full group's + INVITE stays, greyed, instead of no row)
	var inv := bar.find_child("GroupInvite", true, false) as Button
	if inv == null or not inv.disabled:
		_fail("a full group's + INVITE is not greyed")
	if bar.find_child("GroupTeams", true, false) == null:
		_fail("the TEAM panel has no TEAMS")
	var view := lobby.get_viewport().get_visible_rect()
	for c: Node in bar.find_children("Group*", "Control", true, false):
		if (c as Control).is_visible_in_tree() and not view.encloses((c as Control).get_global_rect().grow(-0.5)):
			_fail("%s runs off the screen in the TEAM panel of 4" % c.name)
	var code_row := bar.find_child("GroupCodeRow", true, false) as Control
	if code_row == null or _text(code_row, "GroupCode").length() != 12:
		_fail("the leader's TEAM panel has no 10-digit code (%s)" % (_text(code_row, "GroupCode") if code_row else "none"))
	else:
		for part: String in ["GroupCode", "GroupCodeCopy"]:
			var c := code_row.find_child(part, true, false) as Control
			if c == null or not c.is_visible_in_tree() or not code_row.get_global_rect().grow(0.5).encloses(c.get_global_rect()):
				_fail("%s is missing or clipped out of the code row" % part)
		_no_overlap([code_row.find_child("GroupCode", true, false), code_row.find_child("GroupCodeCopy", true, false)])
	_touch_ok(bar)
	await at.shot("g02_leader_of_four")
	await _tap(bar.find_child("GroupRemove_3", true, false) as Control)
	await at.wait(0.4)
	await _tap(lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.3)
	if cloud.group_members().size() != 3 or _models(lobby).size() != 2:
		_fail("REMOVE did not drop the member (%d left)" % cloud.group_members().size())
	# A place is free now: ADD on the right fills it from the leader's invite list (the social panel).
	lobby.dialogs.close_modal()
	await at.wait(0.3)
	var add := lobby.find_child("AddFriendButton", true, false) as Control
	if add == null or not add.is_visible_in_tree() or lobby.add_route() != "invite":
		_fail("the leader of 3 has no ADD that invites (%s)" % lobby.add_route())
	else:
		await _tap(add)
		await at.wait(0.4)
		if lobby.dialogs.modal == null or lobby.dialogs.modal.find_child("SocialPanel", true, false) == null:
			_fail("the leader's ADD does not open the invite list")
		lobby.dialogs.close_modal()
		await at.wait(0.2)


## START (the leader, DUO): a group of 3 (2 VS 1) is told it needs the internet; a group of 2 (one
## team) searches: the search tab with PLAYERS n/N, its X.
func _start_and_search(lobby: Lobby) -> void:
	if not lobby.start_btn.is_visible_in_tree():
		_fail("the leader has no START")
	await _tap(lobby.start_btn)
	await at.wait(0.4)
	if _text(lobby.dialogs.modal, "NoticeText") != "OFFLINE: THE MATCH NEEDS THE INTERNET":
		_fail("group_start's answer is not shown (%s)" % _text(lobby.dialogs.modal, "NoticeText"))
	lobby.dialogs.close_modal()
	await at.wait(0.2)
	var other := String(cloud.group_members()[2].id)
	cloud.kick_from_group(other)
	await at.wait(0.3)
	await _tap(lobby.start_btn)
	await at.wait(0.5)
	var tab := lobby.search_tab
	if lobby.dialogs.modal != null or not tab.is_visible_in_tree() or _text(tab, "SearchPlayers") != "PLAYERS 2/4" \
			or cloud.search_needed != 4:
		_fail("no search tab with PLAYERS 2/4 (and no popup) (%s)" % _text(tab, "SearchPlayers"))
	if _find_text(tab, "BOT") or _text(tab, "SearchTimer") == "":
		_fail("the search tab mentions bots or has no timer")
	cloud.search_found = 3
	await at.wait(0.3)
	if _text(tab, "SearchPlayers") != "PLAYERS 3/4":
		_fail("the search count does not follow Cloud.search_found")
	_touch_ok(tab)
	await at.shot("g03_searching_players")
	await _tap(tab.find_child("SearchCancel", true, false) as Control)
	await at.wait(0.3)
	if cloud.search_needed != 0 or tab.is_visible_in_tree():
		_fail("the search tab's X does not stop the search")


## TEAMS: the leader's slot panel; tap a member, then a place: Cloud.set_group_team.
func _teams(lobby: Lobby) -> void:
	var bar := await _open_team_panel(lobby)
	await _tap(bar.find_child("GroupTeams", true, false) as Control if bar else null)
	await at.wait(0.4)
	var panel := lobby.dialogs.modal.find_child("SlotPanel", true, false) if lobby.dialogs.modal else null
	if panel == null or panel.find_child("Slot_0_0", true, false) == null or panel.find_child("Slot_1_1", true, false) == null \
			or panel.find_child("HostTag", true, false) == null:
		_fail("TEAMS has no BLUE / ORANGE slot panel with the leader's tag")
		return
	_touch_ok(panel)
	await at.shot("g04_group_teams")
	var who := String(cloud.group_members()[1].id)
	await _tap(panel.find_child("Slot_0_1", true, false) as Control)
	await at.wait(0.2)
	panel = lobby.dialogs.modal.find_child("SlotPanel", true, false)
	await _tap(panel.find_child("Slot_1_1", true, false) as Control if panel else null)
	await at.wait(0.3)
	var moved: Dictionary = cloud.group_members()[1]
	if String(moved.id) != who or int(moved.team) != 1 or int(moved.slot) != 3:
		_fail("moving a member did not reach Cloud.set_group_team (%s)" % str(moved))
	lobby.dialogs.close_modal()
	await at.wait(0.2)


## A member: WAITING FOR <LEADER>, the leader's LEADER mark, the leader's mode, EXIT GROUP.
func _member(lobby: Lobby) -> void:
	var own_was := [Game.mode, Game.team_size, Game.duel]
	Game.mode = "training"               # (this player's own pick before the group: given back on leaving it)
	Game.set_team_type("duo")
	_set_group(ids.ZORA, "lonewolf", 4)
	await at.wait(0.6)
	if Game.team_size != 4 or Game.mode != "lonewolf":
		_fail("the member's mode does not follow the leader's (%s %d)" % [Game.mode, Game.team_size])
	var wait := lobby.find_child("GroupWaitLeader", true, false) as Control
	if wait == null or not wait.is_visible_in_tree() or lobby.start_btn.is_visible_in_tree() \
			or _find_label(wait, "WAITING FOR ZORA TO START") == null:
		_fail("a member does not see WAITING FOR ZORA TO START in START's place")
	var marks := 0
	for cm: CharacterModel in _models(lobby):
		var mark := cm.get_node_or_null(^"LeaderMark") as Label3D
		var name_plate := cm.get_node_or_null(^"NamePlate") as Label3D
		if mark and mark.visible:
			marks += 1
			if name_plate == null or name_plate.text != "ZORA":
				_fail("the LEADER mark is not on ZORA's model")
	if marks != 1:
		_fail("%d models show the LEADER mark, not 1" % marks)
	var bar := await _open_team_panel(lobby)
	if bar == null:
		return
	if bar.find_child("GroupExit", true, false) == null or bar.find_child("GroupDisband", true, false) != null \
			or bar.find_child("GroupRemove_2", true, false) != null or not (bar.find_child("GroupInvite", true, false) as Button).disabled:
		_fail("a member does not see EXIT GROUP alone (+ INVITE greyed)")
	# The leader's JOIN BY CODE off: no code, no COPY, the line that the leader shares it; on: the
	# code with COPY (no switch: it is the leader's).
	cloud.group.code = "4213579086"
	cloud.group.code_join = false
	cloud.group_changed.emit()
	await at.wait(0.3)
	bar = lobby.dialogs.modal.find_child("TeamPanel", true, false) as Control if lobby.dialogs.modal else null
	if bar == null or bar.find_child("GroupCodeRow", true, false) != null or bar.find_child("GroupCodeNote", true, false) == null \
			or not _find_text(bar, LobbyTeam.CODE_NOTE):
		_fail("a member sees the GROUP CODE while the leader's JOIN BY CODE is off (or the panel closed)")
	cloud.group.code_join = true
	cloud.group_changed.emit()
	await at.wait(0.3)
	var m_row := bar.find_child("GroupCodeRow", true, false) as Control if bar else null
	if m_row == null or _text(m_row, "GroupCode") != "42 1357 9086" or m_row.find_child("GroupCodeCopy", true, false) == null \
			or bar.find_child("GroupCodeNote", true, false) != null:
		_fail("a member does not see the code with COPY while the leader's JOIN BY CODE is on")
	await at.shot("g05a_member_code_on")
	lobby.dialogs.close_modal()
	await at.wait(0.2)
	# The mode card's TEAM panel opens for a member too, read-only: the leader's size lit, the JOIN BY
	# CODE tick shown greyed, no FILL EMPTY PLACES, a tile tap changes nothing.
	var fig := lobby.mode_card.find_child("SizeBoxButton", true, false) as Control
	await _tap(fig)
	await at.wait(0.4)
	var box := lobby.dialogs.size_box
	var t2 := box.find_child("SizeTile_2", true, false) as Button if box else null
	var jt := box.find_child("GroupCodeSwitch", true, false) as Button if box else null
	if t2 == null or not t2.disabled or jt == null or not jt.disabled or box.find_child("TeamFillTick", true, false) != null:
		_fail("a member's TEAM panel is not read-only (tiles and JOIN BY CODE greyed, no FILL EMPTY PLACES)")
	await at.shot("g05d_member_team_panel")
	await _tap(t2)
	await at.wait(0.3)
	if Game.team_size != 4:
		_fail("a member's tile tap changed the size")
	lobby.dialogs.close_size_box()
	var before := JSON.stringify(cloud.group)
	await _tap(wait)
	await _tap(lobby.find_child("ModeCard", true, false) as Control)
	await at.wait(0.4)
	if lobby.dialogs.modal == null or lobby.dialogs.modal.find_child("Mode_lonewolf", true, false) != null:
		_fail("a member could open SELECT MODE")
	lobby.dialogs.close_modal()
	if JSON.stringify(cloud.group) != before or cloud.search_needed != 0:
		_fail("a member's taps changed the group")
	cloud.search_found = 5
	cloud.search_needed = 8
	await at.wait(0.5)
	# The group's search: the same tab as the leader's, without the X (the leader cancels), and
	# the MATCHING... plate in START's place instead of WAITING FOR.
	var tab := lobby.search_tab
	var x := tab.find_child("SearchCancel", true, false) as Control
	var matching := lobby.find_child("MatchingPlate", true, false) as Control
	if not tab.is_visible_in_tree() or _text(tab, "SearchPlayers") != "PLAYERS 5/8" or x.is_visible_in_tree() \
			or wait.is_visible_in_tree() or matching == null or not matching.is_visible_in_tree():
		_fail("a member does not see the group's search tab without its X (%s)" % _text(tab, "SearchPlayers"))
	_no_overlap([tab, matching, lobby.find_child("TeamBar", true, false)])
	await at.shot("g05b_member_searching")
	# TEAMS opened meanwhile (from the TEAM panel): its popup stays clear of the search tab.
	bar = await _open_team_panel(lobby)
	await _tap(bar.find_child("GroupTeams", true, false) as Control if bar else null)
	await at.wait(0.4)
	var frame := lobby.dialogs.modal.find_child("Frame", true, false) as Control if lobby.dialogs.modal else null
	if frame == null:
		_fail("a member's TEAMS did not open")
	else:
		_no_overlap([tab, frame])
		await at.shot("g05c_member_teams_searching")
	lobby.dialogs.close_modal()
	await at.wait(0.2)
	cloud.search_found = 0
	cloud.search_needed = 0
	await at.wait(0.3)
	await at.shot("g05_member_view")
	# KITE leaves, a place is free: ADD on the right. Only the leader invites (the social panel would
	# show a member every "+" greyed), so a member's ADD opens the TEAM panel, with the code to share.
	(cloud.group.members as Array).resize(3)
	cloud.group_changed.emit()
	await at.wait(0.6)
	var add := lobby.find_child("AddFriendButton", true, false) as Control
	if add == null or not add.is_visible_in_tree() or lobby.add_route() != "team" or lobby.add_invites():
		_fail("a member of 3 has no ADD, or it would invite (%s)" % lobby.add_route())
	else:
		await _tap(add)
		await at.wait(0.4)
		var modal := lobby.dialogs.modal
		if modal == null or modal.find_child("TeamPanel", true, false) == null or modal.find_child("SocialPanel", true, false) != null:
			_fail("a member's ADD does not open the TEAM panel")
		lobby.dialogs.close_modal()
		await at.wait(0.2)
	bar = await _open_team_panel(lobby)
	await _tap(bar.find_child("GroupExit", true, false) as Control if bar else null)
	await at.wait(0.4)
	await _tap(lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.6)
	if not cloud.group.is_empty() or not _models(lobby).is_empty() or not lobby.start_btn.is_visible_in_tree():
		_fail("EXIT GROUP did not leave (models %d)" % _models(lobby).size())
	var emblem := lobby.find_child("YardEmblem", true, false) as Node3D
	var hex := lobby.find_child("HexPodium", true, false) as Node3D
	if emblem == null or not emblem.visible or hex == null or not hex.visible or lobby.lineup_on():
		_fail("alone again, the hexagonal podium or the yard's emblem is not back")
	for n in Lobby.MEMBER_SPOTS.size():
		var l := lobby.find_child("MemberLight_%d" % (n + 1), true, false) as Light3D
		if l == null or l.visible:
			_fail("MemberLight_%d stays on with nobody on its place" % (n + 1))
	if Game.mode != "training" or Game.team_type() != "duo" or _text(lobby.mode_card, "ModeName") != Game.mode_name("training"):
		_fail("out of the group the card does not show the player's own pick again (%s %s)" % [Game.mode, Game.team_type()])
	Game.mode = String(own_was[0])
	Game.team_size = int(own_was[1])
	Game.duel = bool(own_was[2])
	lobby._refresh_mode()


## The DUEL in a group of two (the team type DUEL): the leader's START shows MATCHING... (and the podium's + plate,
## in a group with room, stands right of the hero meanwhile no more: a challenge is out) until the
## member's phone takes it; a duel it never takes gives START back with a notice. No relay here: the
## check lets Cloud think it is connected so the challenge "goes out" (to nowhere).
func _duel_plate(lobby: Lobby) -> void:
	cloud.leave_group()
	lobby.dialogs.close_modal()
	var type_was := Game.team_type()
	Game.set_team_type("duel")                               # (1.12: DUEL is the team type, not SOLO)
	_set_group(cloud.my_id, "lonewolf", 1)
	(cloud.group.members as Array).resize(2)                 # this player and ZORA
	cloud.group_changed.emit()
	await at.wait(0.5)
	var zora := ids.ZORA as String
	cloud.peers[zora] = {"name": "ZORA", "bundle": "neon", "pk": Crypto.new().generate_rsa(1024).save_to_string(true),
		"seen": Time.get_ticks_msec() + 600000}
	var was_connected := cloud._connected
	# (the lobby's relay attempts to 127.0.0.1:9 would drop the stand-in link the moment a closed
	# socket is polled: no socket, no retry while the stand-in holds)
	if cloud._ws != null:
		cloud._ws.close()
		cloud._ws = null
	cloud._retry_t = 1.0e9
	cloud._connected = true
	await _tap(lobby.start_btn)
	await at.wait(0.6)
	var matching := lobby.find_child("MatchingPlate", true, false) as Control
	if cloud.waiting_for_id() != zora or matching == null or not matching.is_visible_in_tree() or lobby.start_btn.is_visible_in_tree() \
			or lobby.dialogs.modal != null:
		_fail("the leader's DUEL start does not show MATCHING... while the member's phone answers (to %s; notice %s; team size %d)"
			% [cloud.waiting_for(), _text(lobby.dialogs.modal, "NoticeText"), Game.team_size])
	await at.shot("g09_duel_matching")
	# SELECT MODE's TRAINING meanwhile waits for the duel's answer (the lobby lane's review: it loaded the dummy).
	lobby.start_practice()
	await at.wait(0.3)
	if lobby.start_btn.disabled or Game.practice or lobby.dialogs.modal == null or not _find_text(lobby.dialogs.modal, "WAIT FOR THE DUEL'S ANSWER FIRST"):
		_fail("TRAINING while the DUEL waits must say WAIT FOR THE DUEL'S ANSWER FIRST and load nothing")
	lobby.dialogs.close_modal()
	await at.wait(0.2)
	# The member's phone never takes it: START comes back, a notice says so.
	cloud.cancel_invite(false)
	cloud.invite_answered.emit(false, "ZORA")
	await at.wait(0.6)
	if matching.is_visible_in_tree() or not lobby.start_btn.is_visible_in_tree() or lobby.dialogs.modal == null \
			or not _find_text(lobby.dialogs.modal, "ZORA did not take the duel"):
		_fail("a DUEL never taken does not give START back with a notice")
	lobby.dialogs.close_modal()
	await at.wait(0.3)
	cloud._connected = was_connected
	cloud._retry_t = 0.5
	cloud.peers.erase(zora)
	cloud.leave_group()
	Game.set_team_type(type_was)
	await at.wait(0.3)


## GROUP INVITE: the popup, waiting behind a question, ACCEPT.
func _group_invite(lobby: Lobby) -> void:
	lobby.dialogs.confirm("A QUESTION", "Waiting here.", "OK", func() -> void: pass)
	var key := Crypto.new().generate_random_bytes(32)
	cloud._ginv = {"id": ids.VIPER, "name": "VIPER", "bundle": "default", "gid": "b2".repeat(16), "room": "b2".repeat(16),
		"aes": key, "mac": key, "size": 2, "t": Time.get_ticks_msec()}
	cloud.group_invited.emit("VIPER")
	await at.wait(0.3)
	if lobby.dialogs.modal == null or lobby.dialogs.modal.find_child("GroupInvitePopup", true, false) != null:
		_fail("the GROUP INVITE did not wait behind the open question")
	await _tap(lobby.dialogs.modal.find_child("ConfirmCancel", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.4)
	var popup := lobby.dialogs.modal
	var body := popup.find_child("GroupInvitePopup", true, false) if popup else null
	if body == null or _text(body, "GroupInviteText") != "VIPER invites you to their group" \
			or body.find_child("AcceptButton", true, false) == null or body.find_child("DeclineButton", true, false) == null:
		_fail("no GROUP INVITE popup with ACCEPT / DECLINE after the question closed")
		return
	_touch_ok(popup)
	await at.shot("g06_group_invite_popup")
	await _tap(body.find_child("AcceptButton", true, false) as Control)
	await at.wait(0.3)
	if String(cloud.group.get("leader", "")) != ids.VIPER or String(cloud.group.get("status", "")) != "joining" or lobby.dialogs.modal != null:
		_fail("ACCEPT did not join VIPER's group and close (%s)" % str(cloud.group.get("status")))


## CUSTOM ROOM with slots (the ONLINE window's CUSTOM ROOM tab), with no relay: a room this phone
## hosts, a player put in it as its "gjoin" would, KICK, and a kicked player's notice.
func _room(lobby: Lobby) -> void:
	lobby.friends.open("room")
	await at.wait(0.4)
	var popup := lobby.dialogs.modal
	for n in [1, 2, 4]:
		if popup == null or popup.find_child("RoomMode_%d" % n, true, false) == null:
			_fail("CREATE has no RoomMode_%d" % n)
	await _tap(popup.find_child("RoomMode_4", true, false) as Control if popup else null)
	await at.wait(0.3)
	await _tap(lobby.dialogs.modal.find_child("RoomCreate", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.4)
	var panel := lobby.dialogs.modal.find_child("SlotPanel", true, false) if lobby.dialogs.modal else null
	if not cloud.in_room() or int(cloud.group.get("size", 0)) != 4 or panel == null or panel.find_child("Slot_1_3", true, false) == null \
			or panel.find_child("HostTag", true, false) == null or panel.find_child("SlotKick_0", true, false) != null:
		_fail("CREATE with SQUAD does not open a room with 8 places and the HOST tag")
	await at.shot("g07_room_squad")
	cloud.close_room()
	cloud.open_room("4821", {}, "424242", 2)
	(cloud._grp.invited as Dictionary)[ids.ZORA] = Time.get_ticks_msec()     # (the right password let ZORA in)
	cloud._on_gjoin(ids.ZORA, {"name": "ZORA", "bundle": "neon"})
	lobby.friends.open("room")
	await at.wait(0.4)
	popup = lobby.dialogs.modal
	panel = popup.find_child("SlotPanel", true, false) if popup else null
	var start := popup.find_child("RoomStart", true, false) as Button if popup else null
	# (changed on purpose, the room's page as the reference's: KICK is on the other player's card, a
	# tap on an empty place asks CHANGE PLACE? first; START also waits for the relay, as the page's
	# status line says (RoomPage.status), so this phone with no relay is offline and START dimmed)
	if start == null or not start.disabled or not _text(popup, "RoomStatus").begins_with("OFFLINE"):
		_fail("offline, the room's START should be dimmed and its line say OFFLINE (%s)" % _text(popup, "RoomStatus"))
	var status_was := cloud.status
	if cloud._ws != null:                # (as if the relay were there: the roster is what is checked here;
		cloud._ws.close()                # no relay attempts meanwhile, they would say "connecting" again)
		cloud._ws = null
	cloud._retry_t = 1.0e9
	cloud.status = "online"
	await at.wait(0.7)                   # (the page follows the relay without being built again: RoomPage.follow_status)
	popup = lobby.dialogs.modal
	panel = popup.find_child("SlotPanel", true, false) if popup else null
	start = popup.find_child("RoomStart", true, false) as Button if popup else null
	if panel == null or start == null or start.disabled or _find_label(panel.find_child("Slot_1_0", true, false), "ZORA") == null:
		_fail("a DUO room does not show ZORA on ORANGE with START")
		return
	_touch_ok(popup)
	await at.shot("g08_room_duo")
	await _in_room_lobby(lobby)
	popup = lobby.dialogs.modal
	panel = popup.find_child("SlotPanel", true, false) if popup else null
	if panel == null:
		_fail("the room's page did not open again from the lobby")
		return
	await _tap(panel.find_child("Slot_0_1", true, false) as Control)
	await at.wait(0.4)
	await _tap(lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.4)
	if int(cloud.group_members()[0].slot) != 1:
		_fail("a tap on an empty place (CHANGE PLACE? CONFIRM) does not move the host there (%s)" % str(cloud.group_members()[0]))
	panel = lobby.dialogs.modal.find_child("SlotPanel", true, false) if lobby.dialogs.modal else null
	await _tap(panel.find_child("Slot_1_0", true, false) as Control if panel else null)
	await at.wait(0.4)
	await _tap(lobby.dialogs.modal.find_child("CardKick", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.3)
	await _tap(lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Control if lobby.dialogs.modal else null)
	await at.wait(0.4)
	start = lobby.dialogs.modal.find_child("RoomStart", true, false) as Button if lobby.dialogs.modal else null
	if cloud.group_members().size() != 1 or start == null or not start.disabled:
		_fail("KICK does not remove the player (or START does not wait again)")
	cloud.status = status_was
	cloud._retry_t = 0.5
	cloud.close_room()
	# A player in someone's room, KICKed: back in the lobby with a notice.
	var key := Crypto.new().generate_random_bytes(32)
	cloud._grp = {"gid": "c3".repeat(16), "aes": key, "mac": key, "seq": 0, "their": {}, "seen": {}, "invited": {}, "beat_t": 3.0,
		"join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "joining": false, "manual": true}
	cloud.group = {"gid": "c3".repeat(16), "leader": ids.KITE, "status": "idle", "mode": "lonewolf", "size": 2, "room": "135790", "members": [
		{"id": ids.KITE, "name": "KITE", "bundle": "neon", "team": 0, "slot": 0}, {"id": cloud.my_id, "name": "ME", "bundle": "default", "team": 1, "slot": 2}]}
	cloud.group_changed.emit()
	await at.wait(0.3)
	cloud._room_gone("THE HOST REMOVED YOU FROM ROOM %s")
	await at.wait(0.4)
	if _text(lobby.dialogs.modal, "NoticeText") != "THE HOST REMOVED YOU FROM ROOM 135790" or cloud.in_room():
		_fail("a kicked player is not told (%s)" % _text(lobby.dialogs.modal, "NoticeText"))
	lobby.dialogs.close_modal()
	await at.wait(0.2)


## The host with its DUO room open sees the lobby (here: the room's page closed without leaving,
## as a window over it can): the lobby never leaves the room by itself (two-phone hunt H1: 1.11.0's
## START played a TRAINING match there and closed the room for everyone). START reads IN ROOM and
## opens the room's page, with TRAINING GROUND on the card too; the mode card is dimmed and opens
## the page; the top tab RoomTab says IN ROOM 2/4 and opens it; SELECT MODE's TRAINING opens it.
## The room stays open throughout and no match loads.
func _in_room_lobby(lobby: Lobby) -> void:
	var code := cloud.room_code
	var mode_was := Game.mode
	var size_was := Game.team_size
	Game.mode = "training"
	Game.team_size = 1
	lobby.dialogs.close_modal()
	await at.wait(0.5)
	var tab := lobby.room_tab
	var cap := lobby.start_btn.get_node_or_null(^"Caption") as Label
	if tab == null or not tab.is_visible_in_tree() or tab.text != "IN ROOM 2/4" or tab.size.y < UI.TOUCH_MIN:
		_fail("the lobby in a room shows no IN ROOM 2/4 tab at the top (%s)" % (tab.text if tab else "none"))
	if cap == null or cap.text != "IN ROOM" or lobby.mode_card.modulate.a > 0.6 or lobby.start_btn.disabled:
		_fail("the lobby in a room: START should read IN ROOM and the mode card be dimmed (%s, %.2f)" % [cap.text if cap else "?", lobby.mode_card.modulate.a])
	await at.shot("g08b_lobby_in_room")
	var page_open := func() -> bool:
		return lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("RoomPage", true, false) != null
	await _tap(lobby.start_btn)
	await at.wait(0.5)
	if not page_open.call() or lobby.start_btn.disabled or not cloud.in_room() or cloud.room_code != code:
		_fail("START in a room (TRAINING GROUND on the card) must open the room's page, keep the room and load no match")
	if tab != null and tab.visible:
		_fail("the IN ROOM tab still shows over the room's page")
	lobby.dialogs.close_modal()
	await at.wait(0.4)
	await _tap(lobby.mode_card)
	await at.wait(0.5)
	if not page_open.call() or lobby.dialogs.modal.has_meta("mode_page"):
		_fail("the dimmed mode card in a room must open the room's page, not SELECT MODE")
	lobby.dialogs.close_modal()
	await at.wait(0.4)
	lobby.start_practice()               # (SELECT MODE's TRAINING, as the mode page calls it)
	await at.wait(0.5)
	if not page_open.call() or lobby.start_btn.disabled or Game.practice:
		_fail("TRAINING in a room must open the room's page and load no match")
	lobby.dialogs.close_modal()
	await at.wait(0.4)
	await _tap(tab)
	await at.wait(0.5)
	if not page_open.call() or not cloud.in_room() or cloud.room_code != code:
		_fail("the IN ROOM tab must open the room's page")
	Game.mode = mode_was
	Game.team_size = size_was
	lobby.update_start_gate()


# ---------------------------------------------------------------- helpers

## Each member in the line-up stands in a light of his ring colour (MemberLight_<n> under
## GroupMembers): unshadowed, on while his place is taken from MEDIUM up and off on LOW; its cull
## mask is his own layer bit, which his meshes carry and nothing else on the stage does (the hero,
## the other members, the platforms and the yard never take it).
func _member_lights(lobby: Lobby, models: Array) -> void:
	var all_bits := 0
	for n in Lobby.MEMBER_SPOTS.size():
		all_bits |= Lobby.MEMBER_LIGHT_BIT << n
	var g_was := int(Game.settings.graphics)
	for g: int in [1, 0, 2]:
		Game.settings.graphics = g
		Game.settings_changed.emit()
		await at.wait(0.1)
		for n in Lobby.MEMBER_SPOTS.size():
			var l := lobby.find_child("MemberLight_%d" % (n + 1), true, false) as SpotLight3D
			if l == null or l.get_parent() != lobby.group_view or l.light_cull_mask != Lobby.MEMBER_LIGHT_BIT << n \
					or l.shadow_enabled or l.light_color != Lobby.MEMBER_COLORS[n]:
				_fail("MemberLight_%d is missing or not his own (mask %d)" % [n + 1, l.light_cull_mask if l else -1])
			elif l.is_visible_in_tree() != (g >= 1):
				_fail("MemberLight_%d is %s on graphics %d" % [n + 1, "on" if l.visible else "off", g])
	Game.settings.graphics = g_was
	Game.settings_changed.emit()
	await at.wait(0.1)
	for cm: CharacterModel in models:
		var bit := Lobby.MEMBER_LIGHT_BIT << (int(String(cm.name).trim_prefix("GroupModel_")) - 1)
		for mi: MeshInstance3D in cm.meshes.values():
			if mi.layers & all_bits != bit or mi.layers & CharacterModel.LAYER_ACTORS == 0:
				_fail("%s's %s does not carry his own light's bit alone (layers %d)" % [cm.name, mi.name, mi.layers])
	var theirs := {}
	for cm: Node in lobby.group_view.get_children():
		if cm is CharacterModel:
			for mi: MeshInstance3D in (cm as CharacterModel).meshes.values():
				theirs[mi.get_instance_id()] = true
	for v: Node in lobby.find_children("*", "VisualInstance3D", true, false):
		if (v as VisualInstance3D).layers & all_bits != 0 and not theirs.has(v.get_instance_id()):
			_fail("%s takes a member's light (layers %d)" % [lobby.get_path_to(v), (v as VisualInstance3D).layers])

## A group of 4 (this player, ZORA, ABEL, KITE) led by `leader` in Cloud, as its roster brings it
## (the leader first, the default sides), with the group's keys; then group_changed as Cloud emits it.
func _set_group(leader: String, m: String, n: int) -> void:
	var me := {"id": cloud.my_id, "name": "ME", "bundle": "default"}
	var list: Array = [{"id": ids.ZORA, "name": "ZORA", "bundle": "neon"}, {"id": ids.ABEL, "name": "ABEL", "bundle": "default"},
		{"id": ids.KITE, "name": "KITE", "bundle": "neon"}]
	list.insert(0 if leader == cloud.my_id else 1, me)
	var key := Crypto.new().generate_random_bytes(32)
	cloud._grp = {"gid": "a1".repeat(16), "aes": key, "mac": key, "seq": 0, "their": {}, "seen": {}, "invited": {}, "beat_t": 3.0,
		"join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "joining": false, "manual": false}
	cloud.group = {"gid": "a1".repeat(16), "leader": leader, "status": "idle", "mode": m, "size": n, "members": list}
	NetGroup.arrange(list, n, false)
	cloud.group_changed.emit()


## The member models in the line-up (not the hero; none on their way out).
func _models(lobby: Lobby) -> Array:
	var gv := lobby.find_child("GroupMembers", true, false)
	if gv == null:
		return []
	return gv.get_children().filter(func(n: Node) -> bool: return n is CharacterModel and not n.is_queued_for_deletion() \
		and not String(n.name).begins_with("GroupModelGone"))


func _new_lobby(old: Node) -> Lobby:
	var old_id := old.get_instance_id() if old else 0
	var ok := await _until(func() -> bool:
		var s := get_tree().current_scene
		return s is Lobby and s.get_instance_id() != old_id and s.is_node_ready(), 30.0)
	await at.wait(0.6)
	return get_tree().current_scene as Lobby if ok else null


## Every visible button under `root` is a 56 px touch target.
## None of these (the visible ones) overlap on the screen.
func _no_overlap(nodes: Array) -> void:
	var shown: Array = []
	for n: Variant in nodes:
		if n is Control and (n as Control).is_visible_in_tree():
			shown.append(n)
	for i in shown.size():
		for j in range(i + 1, shown.size()):
			var a := (shown[i] as Control).get_global_rect()
			var b := (shown[j] as Control).get_global_rect()
			if a.intersects(b):
				_fail("%s %s overlaps %s %s" % [(shown[i] as Control).name, str(a), (shown[j] as Control).name, str(b)])


func _touch_ok(root: Node) -> void:
	for b in root.find_children("*", "BaseButton", true, false):
		var c := b as Control
		if c.is_visible_in_tree() and (c.size.y < UI.TOUCH_MIN - 0.5 or c.size.x < UI.TOUCH_MIN - 0.5):
			_fail("%s is smaller than 56 px (%s)" % [c.name, str(c.size)])


## A real tap in the middle of a control (window pixels, as the engine gets a touch).
func _tap(c: Control) -> void:
	if c == null or not is_instance_valid(c):
		_fail("tap target exists")
		return
	var w: Vector2 = get_tree().root.get_final_transform() * c.get_global_rect().get_center()
	at.touch(0, w, true)
	await at.wait(0.08)
	at.touch(0, w, false)
	await at.wait(0.12)


func _text(root: Node, node_name: String) -> String:
	var l := root.find_child(node_name, true, false) as Label if root else null
	return l.text if l else ""


func _find_label(root: Node, text: String) -> Label:
	if root == null:
		return null
	for l in root.find_children("*", "Label", true, false):
		if (l as Label).text == text:
			return l as Label
	return null


## A label's or a button's text under `root` holds `part`.
func _shows(root: Node, part: String) -> bool:
	for c in root.find_children("*", "", true, false):
		if (c is Label and (c as Label).text.contains(part)) or (c is Button and (c as Button).text.contains(part)):
			return true
	return false


func _find_text(root: Node, part: String) -> bool:
	for l in root.find_children("*", "Label", true, false):
		if (l as Label).text.contains(part):
			return true
	return false


func _until(cond: Callable, seconds: float) -> bool:
	var t := 0.0
	while not cond.call() and t < seconds:
		await at.wait(0.25)
		t += 0.25
	return cond.call()


func _fail(what: String) -> void:
	bad += 1
	at.log_line("FAIL " + what)


func _done(error: String) -> int:
	if error != "":
		_fail(error)
	at.log_line("GROUP LOBBY CHECK DONE bad=%d" % bad)
	return bad
