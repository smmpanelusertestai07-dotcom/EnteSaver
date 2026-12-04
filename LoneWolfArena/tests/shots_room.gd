extends Node
## Screenshot tour of the custom room's create page and the friends' rows (made-up players; the
## online service is pointed at a local port nobody listens on and held still):
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_room.gd
## FRIENDS rows (one online with DUEL 1 VS 1, one offline: the same columns), CUSTOM ROOM's ROOM
## page, its GAME page (CLASSIC, then CUSTOM options), and the open room with its rules strip.
## Returns the failed checks.

var _fails := 0


func run(at: Node) -> int:
	OS.set_environment("LW_MQTT_URL", "ws://127.0.0.1:9")
	if DisplayServer.get_name() == "headless":
		get_tree().root.size = Vector2i(1560, 720)
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	await at.wait(1.5)
	var lobby := get_tree().current_scene as Lobby
	var cloud := Game.cloud_service()
	cloud.set_process(false)
	cloud.status = "online"
	var now := int(Time.get_unix_time_from_system())
	var ids := []
	for f: Array in [["NIGHTFOX21", true, 23], ["RIVERSTONE", false, 7], ["A_VERY_LONG_NAME_77", true, 41]]:
		var id := String(f[0]).sha256_text().left(32)
		ids.append(id)
		Game.profile.friends[id] = {"name": String(f[0])}
		cloud.directory[id] = {"name": String(f[0]), "bundle": "shadow", "pk": "", "ts": now - 3600, "v": 3, "avatar": "shadow",
			"banner": "gold_rush", "level": int(f[2]), "signature": ""}
		if bool(f[1]):
			cloud.peers[id] = {"name": String(f[0]), "bundle": "shadow", "pk": "", "seen": Time.get_ticks_msec()}
	lobby.friends.open("friends")
	await at.wait(0.8)
	var rows := []
	for id: String in ids:
		var b := lobby.dialogs.modal.find_child("Player_" + Cloud.friend_code(id), true, false) as Control
		rows.append(b.size.x if b else -1.0)
	_check(rows[0] > 0 and rows[0] == rows[1] and rows[1] == rows[2], "FRIENDS rows: the name column is as wide with and without DUEL 1 VS 1 (%s)" % str(rows))
	await at.shot("r01_friends_rows")
	lobby.friends.open("room")
	await at.wait(0.8)
	var modal := lobby.dialogs.modal
	_check(modal.find_child("RoomPage_room", true, false) != null and modal.find_child("RoomName", true, false) != null
		and modal.find_child("RoomMode_4", true, false) != null, "the create page shows ROOM with the name, password and TEAM MODE")
	await at.shot("r02_room_page")
	await _tap(at, modal.find_child("RoomMode_2", true, false) as Control)
	await _tap(at, lobby.dialogs.modal.find_child("RoomPage_game", true, false) as Control)
	modal = lobby.dialogs.modal
	_check(modal.find_child("RoomPreset_classic", true, false) != null and modal.find_child("Rule_hp", true, false) != null
		and modal.find_child("Rule_zone_no", true, false) != null, "GAME shows the presets, the fields and the YES / NO rows")
	_check((modal.find_child("Rule_rounds", true, false) as Button).text == "FIRST TO 4", "DUO's CLASSIC plays first to 4 as today")
	await at.shot("r03_game_classic")
	await _tap(at, modal.find_child("Rule_hp", true, false) as Control)
	await _tap(at, lobby.dialogs.modal.find_child("Rule_speed", true, false) as Control)
	await _tap(at, lobby.dialogs.modal.find_child("Rule_gun_fixed", true, false) as Control)
	await _tap(at, lobby.dialogs.modal.find_child("Rule_zone_no", true, false) as Control)
	modal = lobby.dialogs.modal
	_check((modal.find_child("Rule_hp", true, false) as Button).text == "150" and modal.find_child("Rule_gun_id", true, false) != null
		and not RoomRules.is_classic(lobby.friends.room_draft.rules, true), "a changed option is CUSTOM (HP 150, ONE GUN, no zone)")
	await at.shot("r04_game_custom")
	await _tap(at, modal.find_child("RoomCreate", true, false) as Control)
	await at.wait(0.6)
	modal = lobby.dialogs.modal
	# (changed on purpose: the room's page shows its RULE TABLE, no more the strip of tags)
	_check(modal != null and modal.find_child("RoomRuleTable", true, false) != null and int(cloud.room_rules.hp) == 150
		and (modal.find_child("RuleValue_hp", true, false) as Label).text == "150", "the open room shows its rules (HP 150 in its rule table)")
	await at.shot("r05_room_open")
	_check(_page_agrees(lobby, cloud), "the room's START and its status line agree (%s)" % str(RoomPage.status(cloud)))
	cloud.close_room()
	lobby.dialogs.close_modal()
	await _room_pages(at, lobby, cloud)
	await at.wait(0.4)
	# The right-hand social panel: FRIENDS with the invite "+", the status choice, GROUP CODE's keypad.
	var arrow := lobby.find_child("SocialArrow", true, false) as Button
	_check(arrow != null and arrow.visible, "the lobby shows the social panel's arrow at the right edge")
	await _tap(at, arrow)
	modal = lobby.dialogs.modal
	_check(modal != null and modal.find_child("SocialPanel", true, false) != null and modal.find_child("SocialInvite_" + Cloud.friend_code(ids[0]), true, false) != null
		and not (modal.find_child("SocialInvite_" + Cloud.friend_code(ids[0]), true, false) as Button).disabled
		and (modal.find_child("SocialInvite_" + Cloud.friend_code(ids[1]), true, false) as Button).disabled,
		"the social panel lists friends with the invite + (greyed for one offline)")
	await at.shot("r06_social_panel")
	await _tap(at, modal.find_child("SocialStatus", true, false) as Control)
	_check(LobbySocial.status() == 2 and LobbySocial.invite_answer(2) == "decline" and LobbySocial.invite_answer(0) == "accept",
		"the status steps ONLINE -> BUSY (invites declined at once); JOIN ME ANYTIME accepts")
	Game.settings.team_status = 1
	await _tap(at, lobby.dialogs.modal.find_child("SocialGroupCode", true, false) as Control)
	for k in ["4", "2", "1", "3"]:
		await _tap(at, lobby.dialogs.modal.find_child("CodeKey_" + k, true, false) as Control)
	_check((lobby.dialogs.modal.find_child("CodePadShown", true, false) as Label).text.replace(" ", "") == "4213", "GROUP CODE's keypad shows the digits as a code")
	await at.shot("r07_group_code_pad")
	lobby.dialogs.close_modal()
	# RECENT: a player met in a match who is no friend gets ADD FRIEND, not a greyed "+".
	var stranger := "tour-r-stranger".sha256_text().left(32)
	Game.profile.recent = [{"id": stranger, "name": "DRIFTER"}, {"id": ids[0], "name": "FRIEND ONE"}]
	lobby.social.open("recent")
	await at.wait(0.5)
	modal = lobby.dialogs.modal
	_check(modal != null and modal.find_child("SocialAdd_" + Cloud.friend_code(stranger), true, false) != null
		and modal.find_child("SocialInvite_" + Cloud.friend_code(stranger), true, false) == null
		and modal.find_child("SocialInvite_" + Cloud.friend_code(ids[0]), true, false) != null,
		"RECENT: ADD FRIEND on a stranger, the invite + on a friend")
	await at.shot("r08_social_recent")
	lobby.dialogs.close_modal()
	# In a group already: the keypad says so at once and stays open (it closes only for its own join).
	var me_was := cloud.my_id
	if cloud.my_id == "":
		cloud.my_id = "tour-r-me".sha256_text().left(32)
	cloud.group = {"gid": "d4".repeat(16), "leader": cloud.my_id, "status": "idle", "mode": "lonewolf", "size": 2,
		"members": [{"id": cloud.my_id, "name": "ME", "bundle": "default"}, {"id": ids[0], "name": "FRIEND ONE", "bundle": "default"}]}
	lobby.social.open_pad()
	await at.wait(1.2)
	modal = lobby.dialogs.modal
	var pad_state := modal.find_child("CodePadState", true, false) as Label if modal else null
	_check(pad_state != null and pad_state.text.begins_with("EXIT YOUR GROUP FIRST"), "the keypad stays open in a group and says EXIT YOUR GROUP FIRST")
	await at.shot("r09_code_pad_in_group")
	lobby.dialogs.close_modal()
	cloud.group = {}
	cloud.my_id = me_was
	Game.profile = saved_profile
	return _fails


## The room's own page (RoomPage) as host and as player, SOLO / DUO / SQUAD, with and without a
## password, the longest room name and player names, a player talking, the rules unfolded, and a
## left camera cutout: room3_*.png. Made-up rooms (the service is held still).
func _room_pages(at: Node, lobby: Lobby, cloud: Cloud) -> void:
	var me_id := cloud.my_id if cloud.my_id != "" else "tour-r-me".sha256_text().left(32)
	var my_was := cloud.my_id
	cloud.my_id = me_id
	cloud.status = "online"
	var pics := Game.avatar_ids()
	var long_name := "W".repeat(Game.NAME_MAX)
	var others := []
	for i in 7:
		others.append(("tour-r-seat-%d" % i).sha256_text().left(32))
	var looks := [[pics[pics.size() - 1], "hive", 37], [pics[1 % pics.size()], "gold_rush", 999], [pics[0], "shards", 4],
		[pics[2 % pics.size()], "contour", 12], [pics[0], "scope", 150], [pics[1 % pics.size()], "default", 2], [pics[0], "hive", 9]]
	var seat := func(id: String, n: String, team: int, slot: int, lk: Array) -> Dictionary:
		return {"id": id, "name": n, "bundle": "default", "team": team, "slot": slot, "lk": lk}
	var cases := [
		# name, host, size, password, public, members (besides me), my team / slot, rules
		["solo_host_alone", true, 1, "", true, [], 0, 0, RoomRules.classic(1, "NIGHTFOX21'S ROOM")],
		["solo_host_full_pw", true, 1, "5521", false, [[0, "RIVERSTONE", 1, 2]], 0, 0, RoomRules.classic(1, "W".repeat(RoomRules.NAME_MAX))],
		["duo_player", false, 2, "4821", true, [[0, long_name, 0, 0], [2, "KITE", 1, 2]], 0, 1, RoomRules.classic(2, "FRIDAY NIGHT DUO")],
		["squad_host_full", true, 4, "", true, [[0, long_name, 0, 1], [1, "KITE", 0, 2], [2, "EMBER_7", 0, 3], [3, long_name, 1, 4],
			[4, "RIVERSTONE", 1, 5], [5, "A_LONG_NAME_77", 1, 6], [6, "ZORA", 1, 7]], 0, 0,
			{"name": "W".repeat(RoomRules.NAME_MAX), "rounds": 3, "hp": 100, "speed": 125, "zone": false}],
		["squad_uneven_host", true, 4, "", false, [[0, "KITE", 1, 4], [1, "EMBER_7", 1, 5]], 0, 0, RoomRules.classic(4, "SQUAD NIGHT")],
	]
	for c: Array in cases:
		var host: bool = c[1]
		var size: int = c[2]
		var leader: String = me_id if host else String(others[0])
		var mem := [seat.call(me_id, String(Game.profile.name), int(c[6]), int(c[7]), [])]
		for e: Array in c[5]:
			mem.append(seat.call(String(others[int(e[0])]), String(e[1]), int(e[2]), int(e[3]), looks[int(e[0])]))
		cloud._grp = {"gid": "tour-room-" + String(c[0])}
		cloud.group = {"room": "482913", "size": size, "leader": leader, "members": mem, "status": "idle"}
		cloud.room_guest = {"id": String(others[0])} if host and size == 1 and mem.size() > 1 else {}
		if host:
			cloud.room_code = "482913"
			cloud.room_pin = String(c[3])
			cloud.room_public = bool(c[4])
			cloud.room_rules = RoomRules.sanitize(c[8])
			cloud.join_state = ""
		else:
			cloud.room_code = ""
			cloud.join_state = "in"
			cloud._join = {"code": "482913", "pw": String(c[3]) != ""}
			cloud.joined_rules = RoomRules.sanitize(c[8])
			cloud.joined_public = 1 if bool(c[4]) else 0
		NetChat.reset_for_test()
		NetChat.group_add(String(cloud._grp.gid), 0, false, String(Game.profile.name) if host else long_name, "WELCOME! TWO MINUTES AND WE START", leader)
		NetChat.group_add(String(cloud._grp.gid), 0, false, "KITE", "READY WHEN YOU ARE [b]bold[/b]")
		if String(c[0]) == "squad_host_full":
			NetVoice.hub()._heard[String(others[1])] = Time.get_ticks_msec() + 600000      # (KITE talking)
			NetVoice.set_muted(String(others[4]), true)
		lobby.friends.open("room")
		await at.wait(0.6)
		var page := lobby.dialogs.modal
		_check(page != null and page.find_child("RoomHead", true, false) != null and page.find_child("RoomMe", true, false) != null
			and page.find_child("RoomInfo", true, false) != null and page.find_child("RoomPlayers", true, false) != null
			and page.find_child("RoomChatBox", true, false) != null and (page.find_child("RoomStart", true, false) != null) == host
			and (page.find_child("RoomWait", true, false) != null) != host, "%s: the room's page has its regions (START for the host only)" % c[0])
		_check(_page_agrees(lobby, cloud), "%s: START and the status line agree (%s)" % [c[0], str(RoomPage.status(cloud))])
		_check(_fits(lobby), "%s: everything on the page fits the screen, seats and buttons are touch targets" % c[0])
		var title := page.find_child("PageTitle", true, false) as Label
		_check(title != null and title.text == RoomPage.title(cloud).to_upper(), "%s: the page's title is the room's name" % c[0])
		var n_seats := 0
		for t in 2:
			for i in NetGroup.places(size, true):
				n_seats += 1 if page.find_child("Slot_%d_%d" % [t, i], true, false) != null else 0
		_check(n_seats == NetGroup.cap(size, true), "%s: one numbered bar per place (%d)" % [c[0], n_seats])
		await at.shot("room3_" + String(c[0]))
		if String(c[0]) == "squad_host_full":
			await _tap(at, page.find_child("RoomRulesMore", true, false) as Control)
			var all := lobby.dialogs.modal.find_child("RoomRulesAll", true, false)
			var folded := lobby.dialogs.modal.find_child("RoomRuleTable", true, false)
			_check(all != null and (folded.find_child("RuleValue_hp", true, false) as Label).get_theme_color("font_color") == UI.ACCENT
				and (folded.find_child("RuleValue_jump", true, false) as Label).get_theme_color("font_color") == UI.TEXT
				and (all.find_child("RuleValue_zone", true, false) as Label).get_theme_color("font_color") == UI.ACCENT
				and (all.find_child("RuleValue_aim", true, false) as Label).get_theme_color("font_color") == UI.TEXT,
				"the chevron unfolds the whole rule table; a value off CLASSIC is yellow, a CLASSIC one white")
			await at.shot("room3_squad_rules_open")
			await _tap(at, lobby.dialogs.modal.find_child("RoomRulesMore", true, false) as Control)
			_check(lobby.dialogs.modal.find_child("RoomRulesAll", true, false) == null, "... and folds it again")
			# another player's place: their card with PROFILE, ADD FRIEND, MUTE and KICK
			await _tap(at, lobby.dialogs.modal.find_child("Slot_0_2", true, false) as Control)
			var card := lobby.dialogs.modal
			_check(card != null and card.find_child("RoomPlayerCard", true, false) != null and card.find_child("CardProfile", true, false) != null
				and card.find_child("CardMute", true, false) != null and card.find_child("CardKick", true, false) != null
				and card.find_child("RoomAsk", true, false) != null and card.find_child("RoomPage", true, false) != null,
				"a tap on another player's place opens their card over the room's page (PROFILE, MUTE, KICK for the host)")
			await at.shot("room3_player_card")
			var add_btn := card.find_child("CardAddFriend", true, false) as Button
			await _tap(at, add_btn)
			_check(add_btn != null and is_instance_valid(add_btn) and not add_btn.disabled and not Game.cloud_service().friend_asked(String(others[1])),
				"ADD FRIEND that could not go (no relay here) does not say REQUEST SENT: it can be tapped again")
			lobby.friends.open("room")
			await at.wait(0.3)
			NetVoice.set_muted(String(others[4]), false)
			NetVoice.hub()._heard.erase(String(others[1]))
		if String(c[0]) == "squad_uneven_host":
			await _tap(at, lobby.dialogs.modal.find_child("Slot_0_3", true, false) as Control)
			var ask := lobby.dialogs.modal
			_check(ask != null and ask.find_child("ConfirmOk", true, false) != null and ask.find_child("ConfirmCancel", true, false) != null
				and ask.find_child("RoomPage", true, false) != null and ask.find_child("RoomAsk", true, false) != null,
				"a tap on an empty place asks CHANGE PLACE? (CANCEL | CONFIRM) over the room's page, as the reference does")
			await at.shot("room3_change_place")
			await _tap(at, ask.find_child("ConfirmCancel", true, false) as Control)
			await _tap(at, lobby.dialogs.modal.find_child("RoomLeave", true, false) as Control)
			var leave := lobby.dialogs.modal
			_check(leave != null and leave.find_child("ConfirmOk", true, false) != null and cloud.room_code == "482913"
				and leave.find_child("RoomPage", true, false) != null,
				"X asks first: CLOSE THIS ROOM? over the room's page (the room stays open meanwhile)")
			await at.shot("room3_close_ask")
			await _tap(at, leave.find_child("ConfirmCancel", true, false) as Control)
			_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("RoomPage", true, false) != null
				and lobby.dialogs.modal.find_child("RoomAsk", true, false) == null, "... CANCEL: back on the room's page, the question gone")
		if String(c[0]) == "duo_player":
			UI.margins_for_test = Vector2(90, 0)
			lobby.friends.open("room")
			await at.wait(1.2)
			_check(_fits(lobby), "with a left camera cutout the page still fits")
			await at.shot("room3_duo_player_cutout")
			UI.margins_for_test = Vector2(-1, -1)
	cloud.group = {}
	cloud._grp = {}
	cloud.room_code = ""
	cloud.room_pin = ""
	cloud.room_guest = {}
	cloud.join_state = ""
	cloud._join = {}
	cloud.my_id = my_was
	NetChat.reset_for_test()
	lobby.dialogs.close_modal()
	await at.wait(0.3)


## START is enabled exactly when RoomPage.status says the room can start, and the players panel's
## line says that same status (a player: the same line in START's place).
func _page_agrees(lobby: Lobby, cloud: Cloud) -> bool:
	var page := lobby.dialogs.modal
	var st := RoomPage.status(cloud)
	var said := page.find_child("RoomStatus", true, false) as Label if page else null
	var start := page.find_child("RoomStart", true, false) as Button if page else null
	var wait := page.find_child("RoomWait", true, false) as Label if page else null
	if said == null or said.text != String(st.text):
		return false
	if start:
		return start.disabled != bool(st.ok) and (page.find_child("RoomStartWhy", true, false) as Control).visible == start.disabled
	return wait != null and wait.text == String(st.text)


## The room's page inside the screen: its regions, START and INVITE end on it, the seats and the
## glyph buttons are touch targets (56 px), the INFO column and the PLAYERS panel do not overlap.
func _fits(lobby: Lobby) -> bool:
	var page := lobby.dialogs.modal
	if page == null:
		return false
	var vs := lobby.get_viewport().get_visible_rect().size
	for n in ["RoomInfo", "RoomPlayers", "RoomChatBox", "RoomStart", "RoomWait", "RoomInvite", "RoomMe", "RoomVoice"]:
		var c := page.find_child(n, true, false) as Control
		if c and (c.get_global_rect().end.x > vs.x + 0.5 or c.get_global_rect().end.y > vs.y + 0.5 or c.get_global_rect().position.x < -0.5):
			print("[shots_room] off the screen: %s %s" % [n, str(c.get_global_rect())])
			return false
	var info := page.find_child("RoomInfo", true, false) as Control
	var players := page.find_child("RoomPlayers", true, false) as Control
	if info.get_global_rect().intersects(players.get_global_rect()):
		return false
	for n in ["RoomCopyId", "RoomSpeaker", "RoomMic", "RoomInvite", "RoomLeave", "RoomChat", "RoomRulesMore"]:
		var c := page.find_child(n, true, false) as Control
		if c == null or c.size.y < UI.TOUCH_MIN - 0.5:
			print("[shots_room] not a touch target: %s %s" % [n, str(c.size) if c else "missing"])
			return false
	for b in page.find_children("*", "BaseButton", true, false):
		var c := b as Control
		if c.is_visible_in_tree() and (c.size.y < UI.TOUCH_MIN - 0.5 or c.size.x < UI.TOUCH_MIN - 0.5):
			print("[shots_room] a button smaller than a touch target: %s %s" % [c.name, str(c.size)])
			return false
	var more := page.find_child("RoomRulesMore", true, false) as Control
	if more.get_global_rect().end.y > info.get_global_rect().end.y + 0.5:
		print("[shots_room] the chevron overflows the INFO panel: %s" % str(more.get_global_rect()))
		return false
	for b in page.find_children("Slot_*", "Button", true, false):
		if (b as Control).size.y < UI.TOUCH_MIN - 0.5 or (b as Control).get_global_rect().end.y > players.get_global_rect().end.y + 0.5:
			print("[shots_room] seat %s %s" % [b.name, str((b as Control).get_global_rect())])
			return false
	var title := page.find_child("PageTitle", true, false) as Control
	var me := page.find_child("RoomMe", true, false) as Control
	return title != null and me != null and title.get_global_rect().position.x >= me.get_global_rect().end.x - 1.0


func _tap(at: Node, c: Control) -> void:
	if c == null:
		_check(false, "a control to tap is missing")
		return
	(c as BaseButton).pressed.emit()
	await at.wait(0.4)


func _check(cond: bool, what: String) -> void:
	if not cond:
		_fails += 1
		print("[shots_room] FAIL " + what)
	else:
		print("[shots_room] ok   " + what)
