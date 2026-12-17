extends Node
## Screenshot tour of the lobby's own windows (made-up players; the online service is pointed at a
## local port nobody listens on and held still, so no relay is reached):
##   tools/qa/capture.sh <out_dir> 1280x720 script:res://tests/shots_lobby.gd
## The game's server is out of reach too: a run with no LW_SERVER_URL has a closed local port
## (ServerApi.DEAD_BASE_URL; lwrun, capture.sh and run_checks.sh name one too), and the tour stops at
## once with one FAIL when it is not a local one (LW_SERVER_URL pointed at the live server: it makes an
## account there, and the server's answers come in the middle of the tour), but for the one scenario
## that fakes its answers (ServerApi.transport).
## The lobby, the FRIENDS page on each tab (friends, requests, players, custom room, no internet,
## and the empty friends list), a player in a group tapping a room (LEAVE YOUR GROUP? first, once,
## also with the game's server answering, whose look-up of the room goes out at once) and creating
## one, the server's late answer about a room after X, Android back or another room tapped (nothing
## joined) and after TRY ANOTHER PASSWORD (joined), the chat panel, a confirmation popup,
## SELECT MODE (the mode page),
## the mode card's TEAM box in TRAINING GROUND, the lobby in LONE WOLF with each team type (SOLO,
## DUO, SQUAD, DUEL with START dimmed: INVITE A FRIEND TO DUEL, also with a left camera cutout),
## then a solo's TEAM box, a group of 4 with the TEAM bar, the hero left and the members to its
## right, the TEAM panel from the left (also with a left camera cutout), a member's read-only TEAM
## box, and a group of two with DUEL (START plays it) and with SOLO (dimmed). Returns the failed
## checks.

const PEOPLE := [["tour-l-fox", "NIGHTFOX21", "shadow", 23, true, false], ["tour-l-kite", "KITE", "default", 9, true, true],
	["tour-l-ember", "EMBER_7", "default", 41, false, false]]
const STRANGERS := [["tour-l-rook", "ROOKIE99", 3, true], ["tour-l-vex", "VEXA", 15, false]]

var _fails := 0
var _at_ref: Node
## The engine's reports of a lambda called with a capture that was freed, over the whole tour: the
## update of a window already gone (UI._follow_cutout's was, six times, each a window built and
## closed again in one frame: after LEAVE GROUP, a page built twice).
const LogCount := preload("res://tests/ui3_unit.gd").LogCount
var _freed_calls: LogCount


func run(at: Node) -> int:
	_at_ref = at
	OS.set_environment("LW_MQTT_URL", "ws://127.0.0.1:9")
	# The hero merge's first runs were bare: the live server answered, its look-up of a room came after
	# the LEAVE GROUP check and joined that room while the tour looked at the list (LEAVE GROUP, the
	# list's bottom bar and its counts failed, then a SCRIPT ERROR). Such a run checks nothing.
	if not _local(ServerApi.base_url()):
		_check(false, "the game's server is at a closed local port (LW_SERVER_URL), not %s: the tour stops" % ServerApi.base_url())
		return _fails
	if DisplayServer.get_name() == "headless":
		get_tree().root.size = Vector2i(1280, 720)
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	var saved_settings: Dictionary = Game.settings.duplicate(true)
	NetChat.reset_for_test()
	await at.wait(1.5)
	var lobby := get_tree().current_scene as Lobby
	if lobby == null:
		_check(false, "the lobby is up")
		return _fails
	if lobby.dialogs.modal:
		lobby.dialogs.close_modal()
	var cloud := Game.cloud_service()
	cloud.set_process(false)
	cloud.status = "online"
	cloud.relay_rtt = 64
	if Server.reachable():
		_check(false, "the game's server does not answer (its local port is closed): an answer would come in the middle of the tour")
		return _fails
	_freed_calls = LogCount.new("was freed", Logger.ERROR_TYPE_ERROR)
	OS.add_logger(_freed_calls)
	var now := int(Time.get_unix_time_from_system())
	await at.shot("l01_lobby")
	# What most phones see: AUTO picks MEDIUM there (the hero's outline must stay smooth: 2x MSAA).
	var g_was := int(Game.settings.graphics)
	Game.settings.graphics = 1
	Game.settings_changed.emit()
	await at.wait(0.4)
	_check(get_viewport().msaa_3d == Viewport.MSAA_2X, "MEDIUM graphics keep 2x MSAA on the lobby stage")
	await at.shot("l01b_lobby_medium")
	Game.settings.graphics = g_was
	Game.settings_changed.emit()
	await at.wait(0.2)
	# the ping chip: the wifi mark alone, the number on a tap
	var chip := lobby.find_child("PingChip", true, false) as Control
	if chip:
		var tap := InputEventMouseButton.new()
		tap.button_index = MOUSE_BUTTON_LEFT
		tap.pressed = true
		chip._gui_input(tap)
		await at.wait(0.6)
		_check(float(chip.get("number_t")) > 0.0, "a tap on the ping chip shows the number")
		await at.shot("l01c_ping_number")
		chip.set("number_t", 0.0)
		chip.queue_redraw()
	# FRIENDS with nobody yet: the empty state and its link.
	lobby._open_friends("friends")
	await at.wait(0.6)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("EmptyState", true, false) != null, "no friends: the empty state")
	await at.shot("l02_friends_empty")
	var ids := {}
	for p: Array in PEOPLE:
		var id := String(p[0]).sha256_text().left(32)
		ids[p[1]] = id
		Game.profile.friends[id] = {"name": p[1]}
		cloud.directory[id] = {"name": p[1], "bundle": p[2], "pk": "", "ts": now - 3600 * (1 + PEOPLE.find(p)), "v": 3,
			"avatar": "default", "banner": "", "level": p[3], "signature": "", "career": {}}
		if bool(p[4]):
			cloud.peers[id] = {"name": p[1], "bundle": p[2], "pk": "", "seen": Time.get_ticks_msec()}
			if bool(p[5]):
				cloud.peers[id]["im"] = true
	for p: Array in STRANGERS:
		var id := String(p[0]).sha256_text().left(32)
		cloud.directory[id] = {"name": p[1], "bundle": "default", "pk": "", "ts": now - 600, "v": 3, "avatar": "default",
			"banner": "", "level": p[2], "signature": "", "career": {}}
		if bool(p[3]):
			cloud.peers[id] = {"name": p[1], "bundle": "default", "pk": "", "seen": Time.get_ticks_msec()}
	var asker := "tour-l-asker".sha256_text().left(32)
	cloud.friend_requests[asker] = {"name": "SABRE", "pk": "", "ts": now}
	cloud.peers_changed.emit()
	lobby._open_friends("friends")
	await at.wait(0.8)
	var page := lobby.dialogs.modal
	_check(page != null and page.find_child("Tab_requests", true, false) != null and page.find_child("RequestsLink", true, false) != null
		and page.find_child("Duel_" + Cloud.friend_code(ids.NIGHTFOX21), true, false) != null, "FRIENDS lists the friends and links the requests")
	await at.shot("l03_friends")
	# the guide is behind the "?" beside the title (no paragraph on the page)
	var help_b := page.find_child("Help", true, false) as Button if page else null
	_check(help_b != null and page.find_child("Help", true, false).get_parent() != null, "FRIENDS has the '?' beside its title")
	if help_b:
		help_b.pressed.emit()
		await at.wait(0.3)
		var tip := get_tree().root.find_child("HelpTip", false, false)
		_check(tip != null and tip.find_child("HelpTipText", true, false) != null, "the '?' opens its tooltip")
		await at.shot("l03b_help_tip")
		if tip:
			tip.queue_free()
		await at.wait(0.1)
	lobby.friends.open("requests")
	await at.wait(0.6)
	_check(lobby.dialogs.modal.find_child("FriendAccept", true, false) != null, "REQUESTS has ACCEPT")
	await at.shot("l04_requests")
	# The REQUESTS tab's count follows a new request and one answered.
	var tab_req := lobby.dialogs.modal.find_child("Tab_requests", true, false) as Button
	var asker2 := "tour-l-asker2".sha256_text().left(32)
	cloud.friend_requests[asker2] = {"name": "ORBIT", "pk": "", "ts": now}
	# (the page polls every 0.4 s; a loaded machine's slow frames get up to 2 s)
	await _until(func() -> bool: return tab_req != null and tab_req.text == "REQUESTS  2", 2.0)
	_check(tab_req != null and tab_req.text == "REQUESTS  2", "a new request counts on the REQUESTS tab (%s)" % (tab_req.text if tab_req else "none"))
	cloud.friend_requests.erase(asker2)
	cloud.friend_requests.erase(asker)
	await _until(func() -> bool: return tab_req != null and tab_req.text == "REQUESTS", 2.0)
	_check(tab_req != null and tab_req.text == "REQUESTS", "answered requests leave the REQUESTS tab's count (%s)" % (tab_req.text if tab_req else "none"))
	cloud.friend_requests[asker] = {"name": "SABRE", "pk": "", "ts": now}
	lobby.friends.open("online")
	# (opening a tab asks the cloud to connect: with no relay that can turn the tour's held "online"
	# into CONNECTING before the list is filled, depending on when the refused connection was seen;
	# the tour holds it online, the list follows within its 0.4 s refresh)
	cloud.status = "online"
	await at.wait(0.6)
	_check(lobby.dialogs.modal.find_child("OnlineHead", true, false) != null, "PLAYERS lists who is online (status %s)" % cloud.status)
	await at.shot("l05_players")
	_check(lobby.dialogs.modal.find_child("Tab_room", true, false) == null and lobby.dialogs.modal.find_child("Tab_local", true, false) == null,
		"FRIENDS keeps FRIENDS / REQUESTS / PLAYERS (CUSTOM ROOM and PLAY WITHOUT INTERNET are pages of their own)")
	# CUSTOM ROOM: no room open (the empty state with its big CREATE), then the live list (made-up
	# cards, put in once the page listens: opening it starts the list from nothing), the team-size
	# tabs, the bottom bar (REFRESH, the ID field, QUICK JOIN, CREATE).
	var hub := NetRooms.hub()
	lobby.friends.open("rooms")
	cloud.status = "online"
	await at.wait(0.8)
	var rpage := lobby.dialogs.modal
	_check(rpage != null and rpage.find_child("RoomsEmpty", true, false) != null and rpage.find_child("RoomsEmptyCreate", true, false) != null
		and hub.cards.is_empty(), "CUSTOM ROOM with no room open: the empty state with its big CREATE")
	await at.shot("l06d_rooms_empty")
	# a room hidden because its time and this phone's clock do not agree (no listed room agrees with this clock): a line says so
	hub._off["tour-off"] = {"off": 9000, "p": PackedByteArray(), "kept": false, "seen": Time.get_ticks_msec()}
	cloud.rooms_changed.emit()
	await at.wait(0.3)
	var clock_line := rpage.find_child("RoomsClock", true, false) as Label
	_check(clock_line != null and clock_line.text.begins_with("1 ROOM NOT SHOWN") and rpage.find_child("RoomsEmptyCreate", true, false) != null,
		"a room hidden for a clock that is off: a line under the empty state says so")
	await at.shot("l06i_rooms_clock")
	hub._off.clear()
	cloud.rooms_changed.emit()
	await at.wait(0.3)
	_check(rpage.find_child("RoomsClock", true, false) == null, "... and goes when none is hidden")
	var rnow := int(Time.get_unix_time_from_system())
	for r: Array in [["tour-r-1", "FRIDAY FIGHTS", "NIGHTFOX21", 1, 1, "FIRST TO 5 - HP 200", false, "314159"],
			["tour-r-2", "SQUAD NIGHT", "EMBER_7", 4, 5, "FIRST TO 4 - ONE GUN", true, "271828"],
			["tour-r-3", "SNIPERS ONLY", "VEXA", 2, 4, "FIRST TO 4 - HP 100", false, "161803"],
			["tour-r-4", "KITE'S ROOM", "KITE", 2, 3, "FIRST TO 4 - HP 200", false, "141421"],
			["tour-r-5", "A_VERY_LONG_ROOM_NAME_77", "A_VERY_LONG_NAME_77", 4, 2, "FIRST TO 7 - HP 250", true, "173205"],
			["tour-r-6", "ONE TAP", "ZORA", 1, 1, "FIRST TO 9 - HP 50", false, "223606"],
			["tour-r-7", "OLD TIMERS", "GRANITE", 4, 3, "FIRST TO 4 - HP 200", false, "244948"]]:
		var rid := String(r[0]).sha256_text().left(32)
		# (the last one's host plays an older version, "sv" 1: listed, dimmed, UPDATE where the join mark is)
		hub.cards[rid] = {"id": rid, "name": r[1], "host": r[2], "size": r[3], "filled": r[4], "total": 2 * int(r[3]), "rules": r[5],
			"pw": r[6], "code": r[7], "ts": rnow, "seen": Time.get_ticks_msec() + 600000, "first": hub.cards.size() + 1,
			"sv": 1 if String(r[0]) == "tour-r-7" else NetRooms.SIGNS, "rank": 2}
	cloud.rooms_changed.emit()
	await at.wait(0.6)
	rpage = lobby.dialogs.modal
	var rrows := rpage.find_child("NetList", true, false) as VBoxContainer if rpage else null
	var first_row := rrows.get_child(0) as Control if rrows and rrows.get_child_count() > 0 else null
	var last_row := rrows.get_child(rrows.get_child_count() - 1) as Control if rrows and rrows.get_child_count() > 0 else null
	_check(rpage != null and rpage.find_child("PublicRoom_314159", true, false) != null and rpage.find_child("RoomsQuick", true, false) != null
		and rpage.find_child("RoomsCreate", true, false) != null and rpage.find_child("Tab_friends", true, false) == null
		and rpage.find_child("RoomsEmpty", true, false) == null
		and (rpage.find_child("PageTitle", true, false) as Label).text == "CUSTOM ROOM", "CUSTOM ROOM lists the public rooms (own page, no FRIENDS tabs)")
	# (changed on purpose: the newest room used to go on top; rooms now keep the order they came in, so no row moves when one opens)
	_check(first_row != null and String(first_row.name) == "PublicRoom_314159" and String(last_row.name) == "PublicRoom_161803",
		"the open rooms in the order they came, the full room last (%s .. %s)" % [first_row.name if first_row else &"-", last_row.name if last_row else &"-"])
	# the rows are kept: a card that changes one room redraws that row only, a new room goes under the open ones, nothing moves
	var kept_row := rpage.find_child("PublicRoom_141421", true, false)
	var squad_row := rpage.find_child("PublicRoom_271828", true, false)
	var top_id := "tour-r-1".sha256_text().left(32)
	var squad_id := "tour-r-2".sha256_text().left(32)
	var open_rows: Array = []        # (the rows of the open rooms, in their places; the full room is the last row)
	for i in rrows.get_child_count() - 1:
		open_rows.append(rrows.get_child(i))
	hub.moved_ms = -100000
	hub.cards[squad_id].filled = 6
	var new_id := "tour-r-8".sha256_text().left(32)
	hub.cards[new_id] = {"id": new_id, "name": "LATE SHOW", "host": "MOTH", "size": 1, "filled": 1, "total": 2, "rules": "FIRST TO 5 - HP 200",
		"pw": false, "code": "264575", "ts": rnow, "seen": Time.get_ticks_msec() + 600000, "first": 99, "sv": NetRooms.SIGNS, "rank": 2}
	cloud.rooms_changed.emit()
	await at.wait(0.3)
	var late_row := rpage.find_child("PublicRoom_264575", true, false)
	var same_places := true
	for i in open_rows.size():
		same_places = same_places and rrows.get_child(i) == open_rows[i]
	# (the full room's row is the one row that went down, under the new room: the list says a row moved)
	_check(is_instance_valid(kept_row) and kept_row == rpage.find_child("PublicRoom_141421", true, false) and rrows.get_child(0) == first_row
		and same_places and squad_row == rpage.find_child("PublicRoom_271828", true, false) and int((squad_row.get_meta("room") as Dictionary).filled) == 6
		and late_row != null and late_row.get_index() == rrows.get_child_count() - 2 and rrows.get_child(rrows.get_child_count() - 1) == last_row
		and hub.moved_ms != -100000,
		"a changed room and a new one: the open rooms' rows stay the nodes and the places they were, the new room goes under them, above the full one (the new row at %d of %d)" % [
		late_row.get_index() if late_row else -1, rrows.get_child_count()])
	hub.moved_ms = -100000
	hub.cards.erase(top_id)
	cloud.rooms_changed.emit()           # (the page follows at once: the rows are in their new places now)
	_check(not is_instance_valid(first_row) or first_row.is_queued_for_deletion() or first_row.get_parent() != rrows, "a closed room's row goes")
	_check(hub.moved_ms != -100000 and kept_row == rpage.find_child("PublicRoom_141421", true, false), "... the rows under it move up, and the list says it moved")
	(kept_row as Button).pressed.emit()  # (the finger that was already coming down)
	await at.wait(0.2)
	_check(cloud.join_state == "" and lobby.dialogs.modal == rpage, "a tap right after the rows moved joins nothing (the finger aimed at the row that was there)")
	hub.moved_ms = -100000
	hub.cards[squad_id].filled = 5
	var tr1 := "tour-r-1".sha256_text().left(32)
	hub.cards[tr1] = {"id": tr1, "name": "FRIDAY FIGHTS", "host": "NIGHTFOX21", "size": 1, "filled": 1, "total": 2, "rules": "FIRST TO 5 - HP 200",
		"pw": false, "code": "314159", "ts": rnow, "seen": Time.get_ticks_msec() + 600000, "first": 0, "sv": NetRooms.SIGNS, "rank": 2}
	hub.cards.erase(new_id)
	cloud.rooms_changed.emit()
	await at.wait(0.3)
	hub.moved_ms = -100000
	(rpage.find_child("PublicRoom_244948", true, false) as Button).pressed.emit()
	await at.wait(0.2)
	_check(cloud.join_state == "" and lobby.dialogs.modal == rpage, "a room whose host plays an older version is not joined from the list (a notice says why)")
	# a player in a group is asked before a room is joined: one tap on a row must not end the group
	var me_was := cloud.my_id
	if cloud.my_id == "":
		cloud.my_id = "tour-l-me".sha256_text().left(32)
	cloud.group = {"gid": "e5".repeat(16), "leader": cloud.my_id, "status": "idle", "mode": "lonewolf", "size": 2,
		"members": [{"id": cloud.my_id, "name": "ME", "bundle": "default"}, {"id": "tour-l-mate".sha256_text().left(32), "name": "MATE", "bundle": "default"}]}
	(rpage.find_child("PublicRoom_141421", true, false) as Button).pressed.emit()
	await at.wait(0.4)
	var ask_ok := lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Button if lobby.dialogs.modal else null
	_check(ask_ok != null and ask_ok.text == "LEAVE GROUP" and cloud.join_state == "" and cloud.in_group(),
		"in a group: a tap on a room asks LEAVE YOUR GROUP? first (nothing is joined, the group stays)")
	await at.shot("l06h_room_leave_group")
	if ask_ok:
		(lobby.dialogs.modal.find_child("ConfirmCancel", true, false) as Button).pressed.emit()
		await at.wait(0.5)
		rpage = lobby.dialogs.modal
		_check(rpage != null and rpage.find_child("PublicRoom_141421", true, false) != null and cloud.join_state == "" and cloud.in_group()
			and hub.cards.size() == 7, "CANCEL: back on the list (still live), still in the group")
		(rpage.find_child("PublicRoom_141421", true, false) as Button).pressed.emit()
		await at.wait(0.4)
		ask_ok = lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Button if lobby.dialogs.modal else null
		if ask_ok:
			ask_ok.pressed.emit()
		await at.wait(0.5)
		_check(cloud.join_state == "asking" and cloud.joining_code() == "141421", "LEAVE GROUP: the join goes on (state %s)" % cloud.join_state)
	cloud.leave_join()
	await _leave_group_server_answers(at, lobby, cloud)
	cloud.leave_join()
	cloud.group = {}
	cloud.my_id = me_was
	lobby.friends.open("rooms")
	cloud.status = "online"
	await at.wait(0.6)
	rpage = lobby.dialogs.modal
	# (a page that is not the list, or none, fails these two checks and the tour goes on)
	var rbar := rpage.find_child("RoomsBar", true, false) as Control if rpage else null
	var rmake := rpage.find_child("RoomsCreate", true, false) as Control if rpage else null
	var rvs := lobby.get_viewport().get_visible_rect().size
	_check(rbar != null and rmake != null and rbar.get_global_rect().end.y <= rvs.y and rbar.get_global_rect().end.x <= rvs.x
		and rmake.get_global_rect().end.x <= rvs.x,
		"the room list's bottom bar fits the page (ends at %s of %s)" % [str(rbar.get_global_rect().end) if rbar else "-", str(rvs)])
	# (changed on purpose: OPEN counts the rooms that can be joined from here, NetRooms.joinable; the
	# room of a host on an older version is listed but not one of them)
	var rcount := _text(rpage, "RoomsCount")
	var rduo := rpage.find_child("RoomsTab_2", true, false) as Button if rpage else null
	_check(rcount == "5 OPEN  ·  1 FULL" and rduo != null and rduo.text == "DUO  2",
		"the head and the tabs count the rooms (%s, %s)" % [rcount if rcount != "" else "-", rduo.text if rduo else "-"])
	await at.shot("l06a_rooms")
	await _list_states(at, lobby, cloud, hub)
	rpage = lobby.dialogs.modal
	(rpage.find_child("RoomsTab_2", true, false) as Button).pressed.emit()
	await at.wait(0.5)
	rpage = lobby.dialogs.modal
	_check(rpage.find_child("PublicRoom_141421", true, false) != null and rpage.find_child("PublicRoom_314159", true, false) == null
		and hub.cards.size() == 7, "the DUO tab shows the DUO rooms only (the list is kept)")
	await at.shot("l06e_rooms_duo")
	(rpage.find_child("RoomsTab_0", true, false) as Button).pressed.emit()
	await at.wait(0.5)
	rpage = lobby.dialogs.modal
	(rpage.find_child("PublicRoom_271828", true, false) as Button).pressed.emit()
	await at.wait(0.4)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("RoomPinAsk", true, false) != null, "a room with a password asks for it")
	await at.shot("l06c_room_password")
	# a left camera cutout: the list's tabs, rows and bottom bar keep clear of it and still fit
	UI.margins_for_test = Vector2(90, 0)
	lobby.friends.open("rooms")
	cloud.status = "online"
	await at.wait(0.8)
	rpage = lobby.dialogs.modal
	var cut_tab := rpage.find_child("RoomsTab_0", true, false) as Control
	var cut_bar := rpage.find_child("RoomsBar", true, false) as Control
	var cut_row := rpage.find_child("PublicRoom_314159", true, false) as Control
	_check(cut_tab != null and cut_bar != null and cut_row != null and cut_tab.global_position.x >= 90.0
		and cut_bar.get_global_rect().end.x <= rvs.x and cut_row.get_global_rect().end.x <= rvs.x
		and (rpage.find_child("RoomsCreate", true, false) as Control).get_global_rect().end.x <= rvs.x,
		"the room list keeps clear of a left cutout and its bar still fits (tab at %.0f, bar ends at %.0f of %.0f)" % [
		cut_tab.global_position.x if cut_tab else -1.0, cut_bar.get_global_rect().end.x if cut_bar else -1.0, rvs.x])
	await at.shot("l06g_rooms_cutout")
	UI.margins_for_test = Vector2(-1, -1)
	# SELECT MODE's CUSTOM ROOM button counts the rooms with a free place (6 of the 7).
	lobby.dialogs.select_mode()
	cloud.status = "online"
	# (the count follows the status set just above at the page's next 0.5 s tick: waited for, up to 3 s
	# of a loaded machine's real time, not a fixed slice that can end just before the tick)
	await _until(func() -> bool:
		var tg := lobby.dialogs.modal.find_child("RoomsOpen", true, false) as Label if lobby.dialogs.modal else null
		return tg != null and tg.visible and tg.text == "5 OPEN", 3.0)
	var open_tag := lobby.dialogs.modal.find_child("RoomsOpen", true, false) as Label if lobby.dialogs.modal else null
	_check(open_tag != null and open_tag.visible and open_tag.text == "5 OPEN" and hub.cards.size() == 7,
		"SELECT MODE's CUSTOM ROOM button counts the rooms that can be joined: 5 OPEN (%s)" % (open_tag.text if open_tag else "-"))
	await at.shot("l06f_modes_rooms_open")
	# the page built again while the list stays live and the number is the same: its own tag again,
	# on its first frame (two frames here, whatever the machine's speed: not a wait in seconds)
	lobby.dialogs.select_mode()
	await at.get_tree().process_frame
	await at.get_tree().process_frame
	open_tag = lobby.dialogs.modal.find_child("RoomsOpen", true, false) as Label if lobby.dialogs.modal else null
	_check(open_tag != null and open_tag.visible and open_tag.text == "5 OPEN",
		"... and the page built again with the same number shows it again, on its first frame (%s)" % (open_tag.text if open_tag else "-"))
	hub.reset()
	lobby.friends.open("room")
	await at.wait(0.6)
	_check(lobby.dialogs.modal.find_child("RoomPublic_yes", true, false) != null and lobby.dialogs.modal.find_child("RoomMap", true, false) != null
		and lobby.dialogs.modal.find_child("RoomPage_game", true, false) != null
		and (lobby.dialogs.modal.find_child("PageTitle", true, false) as Label).text == "CREATE ROOM",
		"CREATE has ROOM TYPE, the map tile and the ROOM / GAME side tabs")
	var cbtn := lobby.dialogs.modal.find_child("RoomCreate", true, false) as Control
	_check(cbtn != null and cbtn.get_global_rect().end.y <= rvs.y and (lobby.dialogs.modal.find_child("RoomPlayers", true, false) as Control).get_global_rect().end.y
		<= cbtn.get_global_rect().position.y + 1.0, "the ROOM options fit over CREATE ROOM without scrolling")
	await at.shot("l06_room")
	# CREATE ROOM by a player in a group asks first too; LEAVE GROUP creates the room, whose group
	# is its own (the one they were in left for it: Cloud._open_room)
	var lead_was := cloud.my_id
	if cloud.my_id == "":
		cloud.my_id = "tour-l-me".sha256_text().left(32)
	cloud.group = {"gid": "e6".repeat(16), "leader": cloud.my_id, "status": "idle", "mode": "lonewolf", "size": 2,
		"members": [{"id": cloud.my_id, "name": "ME", "bundle": "default"}, {"id": "tour-l-mate".sha256_text().left(32), "name": "MATE", "bundle": "default"}]}
	(cbtn as Button).pressed.emit()
	await at.wait(0.3)
	var make_ok := lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Button if lobby.dialogs.modal else null
	_check(make_ok != null and make_ok.text == "LEAVE GROUP" and cloud.room_code == "" and cloud.in_group(),
		"in a group: CREATE ROOM asks LEAVE YOUR GROUP? first (no room yet, the group stays)")
	if make_ok:
		make_ok.pressed.emit()
		await at.wait(0.3)
	_check(cloud.room_code != "" and cloud.in_room() and (cloud.group.members as Array).size() == 1 and String(cloud.group.leader) == cloud.my_id
		and lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("RoomStart", true, false) != null,
		"... LEAVE GROUP: the room opens, its group its own (room %s)" % (cloud.room_code if cloud.room_code != "" else "-"))
	cloud.close_room()
	cloud.group = {}
	cloud._grp = {}
	cloud.my_id = lead_was
	# A RUNNING room (SQUAD, this phone hosts): the ID and password, the places, CLOSE ROOM and START,
	# all inside the page's height.
	var me_id := cloud.my_id if cloud.my_id != "" else "tour-l-me".sha256_text().left(32)
	var my_was := cloud.my_id
	cloud.my_id = me_id
	cloud.room_code = "482913"
	cloud.room_pin = "5521"
	cloud._grp = {"gid": "tour"}
	var mem := [{"id": me_id, "name": String(Game.profile.name), "bundle": "default", "team": 0, "slot": 0},
		{"id": ids.NIGHTFOX21, "name": "NIGHTFOX21", "bundle": "shadow", "team": 0, "slot": 1},
		{"id": ids.KITE, "name": "KITE", "bundle": "default", "team": 1, "slot": 4},
		{"id": ids.EMBER_7, "name": "EMBER_7", "bundle": "default", "team": 1, "slot": 5}]
	cloud.group = {"room": "482913", "size": 4, "leader": me_id, "members": mem, "status": "idle"}
	lobby.friends.open("room")
	cloud.status = "online"
	await at.wait(0.6)
	var rstart := lobby.dialogs.modal.find_child("RoomStart", true, false) as Control
	var rhead := lobby.dialogs.modal.find_child("RoomHead", true, false) as Control
	var rplayers := lobby.dialogs.modal.find_child("RoomPlayers", true, false) as Control
	var vs_r := lobby.get_viewport().get_visible_rect().size
	# (changed on purpose: the room's page as the reference's, RoomHead is its top bar, the places
	# in the PLAYERS panel under it)
	_check(rstart != null and rhead != null and rplayers != null and rstart.get_global_rect().end.y <= vs_r.y
		and rplayers.global_position.y >= rhead.get_global_rect().end.y and rstart.get_global_rect().end.x <= vs_r.x,
		"a running room's places and START fit the page (START ends at %.0f of %.0f)" % [rstart.get_global_rect().end.y if rstart else -1.0, vs_r.y])
	await at.shot("l06b_room_running")
	lobby._refresh_hero_plate()
	var room_plate := lobby.find_child("HeroPlate", true, false) as LobbyPlate
	_check(room_plate != null and not room_plate.can_leave, "in a CUSTOM ROOM the hero's plate has no leave glyph (the room page has LEAVE)")
	cloud.group = {}
	cloud._grp = {}
	cloud.room_code = ""
	cloud.room_pin = ""
	cloud.my_id = my_was
	lobby.friends.open("local")
	await at.wait(0.6)
	await at.shot("l07_no_internet")
	lobby.dialogs.close_modal()
	# The chat panel from the left.
	var fox: String = ids.NIGHTFOX21
	for m: Array in [[now - 90000, false, "GG! THAT LAST ROUND WAS CLOSE"], [now - 560, true, "REMATCH TONIGHT?"],
			[now - 90, false, "SURE, AFTER 9. BRING THE SNIPER"], [now - 30, true, "DEAL. SEE YOU THEN!"]]:
		NetChat.add(fox, int(m[0]), bool(m[1]), String(m[2]))
	NetChat.add(ids.KITE, now - 20, false, "READY?")
	LobbyNet.open(lobby, fox, "NIGHTFOX21", "friends")
	await at.wait(0.8)
	var chat := lobby.dialogs.modal
	_check(chat != null and chat.find_child("ChatWindow", true, false) != null and chat.find_children("ChatMine*", "", true, false).size() == 2
		and chat.find_child("ChatPerson_" + Cloud.friend_code(ids.KITE), true, false) != null, "the chat panel shows the messages and the friends")
	await at.shot("l08_chat")
	# (round 8) the quick phrases behind the square button left of SEND, as a list above it
	var qb := chat.find_child("ChatQuickButton", true, false) as Button if chat else null
	if qb:
		qb.pressed.emit()
		await at.wait(0.3)
		_check(lobby.ui.find_child("ChatQuickList", true, false) != null and lobby.ui.find_child("Quick_0", true, false) != null,
			"the quick button opens the quick phrases as a list")
		await at.shot("l08b_chat_quick")
		qb.pressed.emit()
		await at.wait(0.2)
	_check(qb != null and lobby.ui.find_child("ChatQuickList", true, false) == null, "the quick button closes its list again")
	# The friends column follows another friend's new message and who is online.
	var kite_row := chat.find_child("ChatPerson_" + Cloud.friend_code(ids.KITE), true, false) if chat else null
	var kite_n := int(kite_row.get_meta("unread", -1)) if kite_row else -1
	NetChat.add(ids.KITE, now - 5, false, "STILL THERE?")
	Game.cloud_service().friend_chat_changed.emit(ids.KITE)
	await at.wait(0.1)
	kite_row = chat.find_child("ChatPerson_" + Cloud.friend_code(ids.KITE), true, false) if chat else null
	_check(kite_row != null and int(kite_row.get_meta("unread", -1)) == kite_n + 1,
		"the chat's friends column counts another friend's new message (%d -> %d)" % [kite_n, int(kite_row.get_meta("unread", -1)) if kite_row else -1])
	var kite_on := bool(kite_row.get_meta("online", false)) if kite_row else false
	var peers_was: Dictionary = Game.cloud_service().peers.duplicate()
	if kite_on:
		Game.cloud_service().peers.erase(ids.KITE)
	else:
		Game.cloud_service().peers[ids.KITE] = {"name": "KITE", "bundle": "", "pk": "", "seen": Time.get_ticks_msec(), "im": false}
	Game.cloud_service().peers_changed.emit()
	await at.wait(0.1)
	kite_row = chat.find_child("ChatPerson_" + Cloud.friend_code(ids.KITE), true, false) if chat else null
	_check(kite_row != null and bool(kite_row.get_meta("online", kite_on)) != kite_on, "the chat's friends column follows who is online")
	Game.cloud_service().peers = peers_was
	Game.cloud_service().peers_changed.emit()
	# Typing: the panel and its header stay put, only the input row (and the quick phrases) rise
	# above the keyboard; the dim behind the panel covers the whole lobby so nothing under it is
	# pressed while the chat is open.
	var cframe := chat.find_child("Frame", true, false) as Control if chat else null
	var cclose := chat.find_child("Close", true, false) as Control if chat else null
	var cfield := chat.find_child("ChatField", true, false) as LineEdit if chat else null
	var cout := chat.find_child("ChatOutside", true, false) as Control if chat else null
	if cframe and cclose and cfield and cout:
		# (the tour opened FRIENDS just before: the panel is exactly the screen's height, the field on it)
		var vs0 := lobby.get_viewport().get_visible_rect().size
		_check(absf(cframe.size.y - vs0.y) < 1.0 and Rect2(Vector2.ZERO, vs0).encloses(cfield.get_global_rect()),
			"the chat panel is the screen's height with its field on screen (panel %.0f of %.0f, field %s)" % [
			cframe.size.y, vs0.y, str(cfield.get_global_rect())])
		var fy := cframe.global_position.y
		var xy := cclose.global_position.y
		var ly := cfield.global_position.y
		# a fake 330 px keyboard: KeyboardLift's bar sits on it with the text and SEND; nothing moves
		var kb := lobby.get_node(^"/root/Keyboard") as KeyboardLift
		cfield.grab_focus()
		cfield.text = "SEE YOU IN THE ROOM"
		KeyboardLift.fake_height = 330
		await at.wait(0.3)
		var vs := lobby.get_viewport().get_visible_rect().size
		_check(is_equal_approx(cframe.global_position.y, fy) and is_equal_approx(cclose.global_position.y, xy) and absf(cframe.size.y - vs.y) < 1.0
			and absf(cfield.global_position.y - ly) < 1.0 and kb.bar.visible and absf(kb.bar.position.y + kb.bar.size.y - (vs.y - 330.0)) < 1.0
			and kb.ok.text == "SEND", "typing in the chat: the bar with SEND right on the keyboard, the panel stays (bar %.0f)" % kb.bar.position.y)
		_check(cout.get_global_rect().has_point(Vector2(5, vs.y - 5)) and cout.get_global_rect().has_point(Vector2(vs.x - 5, 5)),
			"the chat's outside covers the whole lobby")
		await at.shot("l08c_chat_typing")
		KeyboardLift.fake_height = 0
		await at.wait(0.2)
		KeyboardLift.fake_height = -1
		_check(not kb.bar.visible and not cfield.has_focus(), "the keyboard closed: the bar goes, the typing ends")
		cfield.text = ""
	else:
		_check(false, "the chat panel has its Frame, Close, field and outside")
	# a left camera cutout: the panel's background still starts at the edge, its content clear of it
	UI.margins_for_test = Vector2(90, 0)
	lobby.dialogs.close_modal()
	LobbyNet.open(lobby, fox, "NIGHTFOX21", "friends")
	await at.wait(0.8)
	chat = lobby.dialogs.modal
	var frame := chat.find_child("Frame", true, false) as Control if chat else null
	var tab := chat.find_child("ChatTab_friends", true, false) as Control if chat else null
	var kite := chat.find_child("ChatPerson_" + Cloud.friend_code(ids.KITE), true, false) as Control if chat else null
	_check(frame != null and tab != null and kite != null and is_zero_approx(frame.global_position.x)
		and absf(frame.size.y - lobby.get_viewport().get_visible_rect().size.y) < 1.0 and tab.global_position.x >= 90.0 and kite.global_position.x >= 90.0, "the chat panel's content keeps clear of a left cutout")
	await at.shot("l08b_chat_cutout")
	UI.margins_for_test = Vector2(-1, -1)
	var outside := chat.find_child("ChatOutside", true, false) as Button if chat else null
	if outside:
		outside.pressed.emit()
	await at.wait(0.6)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("Tab_friends", true, false) != null, "a tap beside the chat goes back to FRIENDS")
	lobby.dialogs.close_modal()
	# A confirmation popup and SELECT MODE.
	lobby.dialogs.confirm("REMOVE FRIEND", "Remove KITE from your friends? You can send a new friend request later.", "REMOVE", func() -> void: pass, Callable(), true)
	await at.wait(0.4)
	await at.shot("l09_popup")
	lobby.dialogs.close_modal()
	lobby.dialogs.select_mode()
	await at.wait(0.6)
	await at.shot("l10_select_mode")
	_check_mode_page(lobby)
	# a real tap on the X's centre closes the page (the body reaches up beside it)
	var mclose := lobby.dialogs.modal.find_child("Close", true, false) as Control if lobby.dialogs.modal else null
	var has_x := mclose != null
	if has_x:
		var at_x: Vector2 = lobby.get_tree().root.get_final_transform() * mclose.get_global_rect().get_center()
		at.touch(0, at_x, true)
		await at.wait(0.08)
		at.touch(0, at_x, false)
		await at.wait(0.3)
	_check(has_x and lobby.dialogs.modal == null, "a tap on the mode page's X closes it")
	# With a left camera cutout the page keeps its cards and buttons clear of it.
	await _cutout(lobby, Vector2(90, 40))
	lobby.dialogs.close_modal()
	lobby.dialogs.select_mode()
	await at.wait(0.6)
	var cards := lobby.dialogs.modal.find_child("ModeCards", true, false) as Control if lobby.dialogs.modal else null
	_check(cards != null and cards.global_position.x >= 90.0, "the mode page keeps clear of a left cutout")
	_check_mode_page(lobby)
	await at.shot("l10b_select_mode_cutout")
	await _cutout(lobby, Vector2(-1, -1))
	# HOW TO PLAY on its bottom row: a page whose X comes back to the mode page.
	var how := lobby.dialogs.modal.find_child("ModeWay_help", true, false) as Button if lobby.dialogs.modal else null
	if how:
		how.pressed.emit()
	await at.wait(0.4)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("HowToScroll", true, false) != null, "HOW TO PLAY opens from the mode page")
	await at.shot("l10c_mode_how_to_play")
	lobby.dialogs.back()
	await at.wait(0.3)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("Mode_lonewolf", true, false) != null, "HOW TO PLAY's X goes back to the mode page")
	lobby.dialogs.close_modal()
	# The mode card's TEAM box in TRAINING GROUND: SOLO / DUO / SQUAD and the bot's level, no DUEL.
	Game.mode = "training"
	Game.set_team_type("solo")
	lobby._refresh_mode()
	lobby.dialogs.open_size_box()
	await at.wait(0.5)
	var add_b := lobby.find_child("AddFriendButton", true, false) as Control
	_check(add_b != null and not add_b.visible, "the team-size box hides ADD under it")
	var box0 := lobby.dialogs.size_box
	_check(box0 != null and box0.find_child("SizeTile_4", true, false) != null and box0.find_child("LevelTile_HARD", true, false) != null
		and box0.find_child("SizeTile_duel", true, false) == null, "TRAINING GROUND's TEAM box: SOLO / DUO / SQUAD and the bot's level")
	_check_box_place(lobby)
	await at.shot("l11_size_box")
	lobby.dialogs.close_size_box()
	_check(_text(lobby, "ModeName") == "TRAINING GROUND" and _text(lobby, "ModeFormat") == "Cargo Cage  ·  Bot: Normal",
		"the mode card: TRAINING GROUND over the arena and the bot's level (%s)" % _text(lobby, "ModeFormat"))
	# LONE WOLF with each team type: the icon at the card's right end follows; DUEL without a friend
	# dims START with its reason (also with a left camera cutout).
	Game.mode = "lonewolf"
	Game.settings.mode = "lonewolf"
	var shots := {"solo": "l12_lobby_lone_wolf", "duo": "l12b_lobby_duo", "squad": "l12c_lobby_squad", "duel": "l12d_lobby_duel_no_friend"}
	for t: String in shots:
		Game.set_team_type(t)
		lobby._refresh_mode()
		await at.wait(0.6)
		var why := lobby.start_btn.get_node_or_null(^"StartReason") as Label
		var dimmed := why != null and why.visible and why.text == "INVITE A FRIEND TO DUEL"
		_check(_text(lobby, "ModeName") == "LONE WOLF" and _text(lobby, "ModeFormat") == "Cargo Cage" and dimmed == (t == "duel")
			and lobby.start_btn.is_visible_in_tree(), "LONE WOLF %s on the mode card, START %s" % [t, "dimmed: INVITE A FRIEND TO DUEL" if t == "duel" else "bright"])
		await at.shot(String(shots[t]))
	await _cutout(lobby, Vector2(90, 40))
	await at.wait(0.4)
	var vw := lobby.get_viewport().get_visible_rect().size.x
	var strip := lobby.find_child("ChatStrip", true, false) as Control
	var why3 := lobby.start_btn.get_node_or_null(^"StartReason") as Label
	_check(strip != null and strip.get_global_rect().position.x >= 90.0 and lobby.mode_card.get_global_rect().end.x <= vw - 40.0 + 0.5
		and lobby.start_btn.get_global_rect().end.x <= vw - 40.0 + 0.5 and why3 != null and why3.visible,
		"DUEL's lobby keeps clear of a camera cutout on both sides (chat strip at %.0f, mode card ends at %.0f of %.0f)" % [
		strip.get_global_rect().position.x if strip else -1.0, lobby.mode_card.get_global_rect().end.x, vw])
	await at.shot("l12e_lobby_duel_cutout")
	await _cutout(lobby, Vector2(-1, -1))
	Game.set_team_type("solo")
	lobby._refresh_mode()
	await at.wait(0.4)
	await _team_screens(at, lobby, cloud)
	Game.profile = saved_profile
	Game.settings = saved_settings
	NetChat.reset_for_test()
	await at.get_tree().process_frame          # (the last window's end-of-frame calls in)
	OS.remove_logger(_freed_calls)
	_check(_freed_calls.n == 0, "no update ran on a window already freed (%d engine reports of a freed lambda capture)" % _freed_calls.n)
	print("SHOTS_LOBBY fails=%d" % _fails)
	return _fails


## LONE WOLF's team screens (made-up group; Cloud held still).
func _team_screens(at: Node, lobby: Lobby, cloud: Cloud) -> void:
	var me_id := cloud.my_id if cloud.my_id != "" else "tour-l-me".sha256_text().left(32)
	var my_was := cloud.my_id
	cloud.my_id = me_id
	if cloud.my_code == "":
		cloud.my_code = "4213579086"
	Game.set_team_type("squad")
	lobby._refresh_mode()
	lobby.dialogs.open_size_box()
	await at.wait(0.5)
	var box := lobby.dialogs.size_box
	_check(box != null and box.find_child("GroupCodeRow", true, false) != null and box.find_child("TeamFillTick", true, false) != null
		and box.find_child("SizeTile_4", true, false) != null, "a solo's TEAM panel: code, ticks, tiles")
	await at.shot("l13_team_panel_solo")
	lobby.dialogs.close_size_box()
	var ids := ["tour-l-fox", "tour-l-kite", "tour-l-ember"].map(func(x: String) -> String: return x.sha256_text().left(32))
	var mem := [{"id": me_id, "name": String(Game.profile.name), "bundle": "default"},
		{"id": ids[0], "name": "NIGHTFOX21", "bundle": "shadow"}, {"id": ids[1], "name": "KITE", "bundle": "default"},
		{"id": ids[2], "name": "EMBER_7", "bundle": "default"}]
	var key := Crypto.new().generate_random_bytes(32)
	cloud._grp = {"gid": "c3".repeat(16), "aes": key, "mac": key, "seq": 0, "their": {}, "seen": {}, "invited": {}, "beat_t": 3.0,
		"join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "joining": false, "manual": false}
	NetGroup.arrange(mem, 4, false)
	cloud.group = {"gid": "c3".repeat(16), "leader": me_id, "status": "idle", "mode": "lonewolf", "size": 4, "members": mem}
	cloud.group_changed.emit()
	await at.wait(1.4)
	var bar := lobby.find_child("TeamBar", true, false) as Control
	_check(bar != null and bar.is_visible_in_tree() and lobby.find_child("PodiumInvite", true, false) == null, "a group shows the TEAM bar, no + plate")
	# the name plates: small 2D plates under the feet (the hero's above its voice pill, with the leave
	# glyph and the leader's flag), none up over the skyline
	var hero_plate := lobby.find_child("HeroPlate", true, false) as LobbyPlate
	var plates := lobby.find_children("MemberPlate_*", "LobbyPlate", true, false)
	var low := true
	for p2: LobbyPlate in plates:
		low = low and p2.visible and p2.get_global_rect().position.y > lobby.get_viewport().get_visible_rect().size.y * 0.45 and p2.player_name != ""
	_check(hero_plate != null and hero_plate.visible and hero_plate.can_leave and hero_plate.leader and plates.size() == 3 and low,
		"group lobby: the hero's plate (flag, leave glyph) and 3 member plates under the feet")
	await at.shot("l14_group_lobby")
	if hero_plate:
		var tap := InputEventMouseButton.new()
		tap.button_index = MOUSE_BUTTON_LEFT
		tap.pressed = true
		tap.position = hero_plate.leave_rect().get_center()
		hero_plate._gui_input(tap)
		await at.wait(0.4)
		_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("ConfirmOk", true, false) != null and not hero_plate.visible,
			"the leave glyph asks DISBAND GROUP first (the plates step aside)")
		await at.shot("l14e_leave_confirm")
		lobby.dialogs.close_modal()
		await at.wait(0.2)
	lobby.team.open_panel()
	await at.wait(1.0)
	var panel := lobby.dialogs.modal.find_child("TeamPanel", true, false) as Control if lobby.dialogs.modal else null
	var vs := lobby.get_viewport().get_visible_rect()
	var exit := panel.find_child("GroupDisband", true, false) as Control if panel else null
	_check(panel != null and exit != null and vs.encloses(exit.get_global_rect().grow(-0.5)), "the TEAM panel of 4 fits the screen (%s in %s)"
		% [str(exit.get_global_rect()) if exit else "no DISBAND", str(vs)])
	await at.shot("l14b_team_panel")
	lobby.dialogs.close_modal()
	await _cutout(lobby, Vector2(90, 0))
	lobby.team.open_panel()
	await at.wait(1.0)
	panel = lobby.dialogs.modal.find_child("TeamPanel", true, false) as Control if lobby.dialogs.modal else null
	var head := panel.find_child("GroupHead", true, false) as Control if panel else null
	_check(head != null and head.global_position.x >= 90.0, "the TEAM panel's content keeps clear of a left cutout")
	await at.shot("l14c_team_panel_cutout")
	lobby.dialogs.close_modal()
	await at.wait(0.3)
	_check(lobby._main_ui.offset_left == 90.0, "the group's lobby keeps clear of a left cutout")
	await at.shot("l14d_group_lobby_cutout")
	await _cutout(lobby, Vector2(-1, -1))
	# A member's view: this phone in NIGHTFOX21's group (a group of its own: a group's leader is fixed
	# for its life, Cloud, so a phone never changes places with its leader), the leader's DUO on the
	# mode card and in the TEAM box, read-only.
	mem.push_front(mem.pop_at(1))
	NetGroup.arrange(mem, 2, false)
	cloud._grp = {"gid": "e5".repeat(16), "aes": key, "mac": key, "seq": 0, "their": {}, "seen": {}, "invited": {}, "beat_t": 3.0,
		"join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "joining": false, "manual": false}
	cloud.group = {"gid": "e5".repeat(16), "leader": ids[0], "status": "idle", "mode": "lonewolf", "size": 2, "members": mem,
		"code": "4213579086", "code_join": true}
	cloud.group_changed.emit()
	await at.wait(0.8)
	lobby.dialogs.open_size_box()
	await at.wait(0.5)
	var duo_tile := lobby.dialogs.size_box.find_child("SizeTile_2", true, false) as Button if lobby.dialogs.size_box else null
	_check(Game.team_type() == "duo" and duo_tile != null and bool(duo_tile.get_meta("on", false)) and duo_tile.disabled,
		"a member's TEAM box shows the leader's DUO, read-only (%s)" % Game.team_type())
	await at.shot("l15_member_team_panel")
	lobby.dialogs.close_size_box()
	# EXIT GROUP (the TEAM panel's, asked first): out of the group it followed, the card shows this
	# player's own team type again, the SQUAD it had before (Lobby._own_pick, design/INTERFACES.txt).
	lobby.team.open_panel()
	await at.wait(1.0)
	# (Whether each button was there is kept before its press: the press closes the panel or the
	# question, which frees the button, and a freed node then reads as null.)
	var exit_b := lobby.dialogs.modal.find_child("GroupExit", true, false) as Button if lobby.dialogs.modal else null
	var exit_found := exit_b != null
	if exit_b:
		exit_b.pressed.emit()
	await at.wait(0.4)
	var exit_ok := lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Button if lobby.dialogs.modal else null
	var asked := exit_ok != null
	if exit_ok:
		exit_ok.pressed.emit()
	await at.wait(0.6)
	_check(exit_found and asked and not LobbyTeam.in_group() and Game.mode == "lonewolf" and Game.team_type() == "squad"
		and Lobby._own_pick.is_empty(), "EXIT GROUP gives the member its own team type back (%s %s; EXIT GROUP %s, asked %s, in a group %s, kept pick %s)"
		% [Game.mode, Game.team_type(), exit_found, asked, LobbyTeam.in_group(), str(Lobby._own_pick)])
	# A group of two this phone leads (its own, as its first GROUP INVITE makes it, in its SQUAD), then
	# DUEL picked on the TEAM box (a tap on its tile, the leader's way): START plays the duel, bright,
	# and the group carries it ("dl": the member's card follows); SOLO there is dimmed (QUICK MATCH is
	# one player's search). (This tour once made this phone the leader of the group it had followed,
	# which no phone does: the lobby then gave the member's own pick back over the DUEL.)
	var two := [{"id": me_id, "name": String(Game.profile.name), "bundle": "default"}, {"id": ids[0], "name": "NIGHTFOX21", "bundle": "shadow"}]
	NetGroup.arrange(two, 4, false)
	cloud._grp = {"gid": "d4".repeat(16), "aes": key, "mac": key, "seq": 0, "their": {}, "seen": {}, "invited": {}, "beat_t": 3.0,
		"join_t": 0.0, "leader_ms": Time.get_ticks_msec(), "joining": false, "manual": false}
	cloud.group = {"gid": "d4".repeat(16), "leader": me_id, "status": "idle", "mode": "lonewolf", "size": 4, "members": two}
	cloud.group_changed.emit()
	await at.wait(0.6)
	var duel_b: bool = await _tap_type_tile(at, lobby, "duel")
	var why2 := lobby.start_btn.get_node_or_null(^"StartReason") as Label
	var route := Lobby.start_route(Game.mode, Game.team_size, Game.TEAMS_ONLINE, LobbyTeam.players(), Game.duel)
	_check(duel_b and LobbyTeam.members().size() == 2 and lobby.start_btn.is_visible_in_tree() and why2 != null and not why2.visible
		and route == "duel" and int(cloud.group.get("size", 0)) == 1 and bool(cloud.group.get("duel", false)),
		"a group of two with DUEL: START plays the duel and the group carries it (START: %s, %s, reason %s; %d players; the group's size %s, duel %s)"
		% [route, "shown" if lobby.start_btn.is_visible_in_tree() else "hidden", _says(why2), LobbyTeam.members().size(),
		str(cloud.group.get("size")), str(cloud.group.get("duel"))])
	await at.shot("l16_group_duel")
	lobby.dialogs.open_size_box()
	await at.wait(0.5)
	var duel_tile := lobby.dialogs.size_box.find_child("SizeTile_duel", true, false) as Control if lobby.dialogs.size_box else null
	_check(duel_tile != null and bool(duel_tile.get_meta("on", false)), "the TEAM box shows DUEL picked")
	await at.shot("l16b_group_duel_box")
	lobby.dialogs.close_size_box()
	var solo_b: bool = await _tap_type_tile(at, lobby, "solo")
	var why_solo := lobby.start_btn.get_node_or_null(^"StartReason") as Label
	_check(solo_b and why_solo != null and why_solo.visible and why_solo.text == "SOLO PLAYS WITHOUT A GROUP" and not bool(cloud.group.get("duel", true)),
		"SOLO in a group of two: START dimmed with its reason (reason %s; the group's duel %s)" % [_says(why_solo), str(cloud.group.get("duel"))])
	await at.shot("l16c_group_solo")
	cloud.group = {}
	cloud._grp = {}
	cloud.group_changed.emit()
	cloud.my_id = my_was
	await at.wait(0.6)


## What a reason label under START says, for a check's line: "hidden", "shown: <its text>" or "none".
static func _says(why: Label) -> String:
	if why == null:
		return "none"
	return ("shown: " + why.text) if why.visible else "hidden"


## A team type picked as a player picks it: the mode card's TEAM box opened, a tap on the type's tile
## (SizeTile_<1|2|4|duel>: LobbyDialogs.pick_type, then the group follows), the box closed. False when
## the box or the tile is not there.
func _tap_type_tile(at: Node, lobby: Lobby, t: String) -> bool:
	lobby.dialogs.open_size_box()
	await at.wait(0.4)
	var tile := lobby.dialogs.size_box.find_child(LobbyDialogs.tile_node(t), true, false) as Button if lobby.dialogs.size_box else null
	var found := tile != null          # (now: the box's close frees the tile, which then reads as null)
	if tile:
		tile.pressed.emit()
	await at.wait(0.3)
	lobby.dialogs.close_size_box()
	await at.wait(0.5)
	return found


## The list's row states (the live list as the tour set it): a room whose match runs reads
## PLAYING, is not counted OPEN, not joined, skipped by QUICK JOIN and back to normal after; a tap
## on a row's body opens its RULES SHEET (a tap outside closes it, JOIN joins as the join mark);
## REFRESH counts down; an empty list says LOOKING FOR ROOMS while it is heard.
func _list_states(at: Node, lobby: Lobby, cloud: Cloud, hub: NetRooms) -> void:
	var rpage := lobby.dialogs.modal
	var play_id := "tour-r-6".sha256_text().left(32)
	var one_id := "tour-r-1".sha256_text().left(32)
	(hub.cards[play_id] as Dictionary).playing = true
	(hub.cards[one_id] as Dictionary).playing = true
	cloud.rooms_changed.emit()
	await at.wait(0.4)
	var play_row := rpage.find_child("PublicRoom_223606", true, false) as Button
	var count := (rpage.find_child("RoomsCount", true, false) as Label).text
	_check(play_row != null and bool((play_row.get_meta("room") as Dictionary).get("playing", false)) and count == "3 OPEN  ·  1 FULL  ·  2 PLAYING",
		"a room whose match runs reads PLAYING and is not counted OPEN (%s)" % count)
	var picks := {}
	for i in 40:
		picks[String(hub.quick_pick(Time.get_ticks_msec(), 0, i).get("code", ""))] = true
	_check(not picks.has("223606") and not picks.has("314159") and not picks.is_empty(), "QUICK JOIN never picks a room whose match runs (%s)" % str(picks.keys()))
	await at.shot("l06i_rooms_playing")
	play_row.pressed.emit()
	await at.wait(0.3)
	_check(cloud.join_state == "" and lobby.friends._net_note.contains("PLAYING A MATCH"), "a tap on a PLAYING room joins nothing and says why")
	(hub.cards[play_id] as Dictionary).playing = false
	(hub.cards[one_id] as Dictionary).playing = false
	cloud.rooms_changed.emit()
	await at.wait(0.4)
	count = (rpage.find_child("RoomsCount", true, false) as Label).text
	_check(count == "5 OPEN  ·  1 FULL", "... and back to normal when its match is over (%s)" % count)
	# VIEW DETAILS: a tap on a row's body (the same sheet as a PAID CUSTOM card's, without the money)
	var sq_rules := RoomRules.classic(4, "SQUAD NIGHT")
	sq_rules.hp = 150
	sq_rules.zone = false
	(hub.cards["tour-r-2".sha256_text().left(32)] as Dictionary).full_rules = sq_rules
	var sq_row := rpage.find_child("PublicRoom_271828", true, false) as Button
	sq_row.set_meta("tap_x", 60.0)       # (a finger on the row's picture, not on its join mark)
	sq_row.pressed.emit()
	await at.wait(0.3)
	var sheet := rpage.find_child("RoomDetails", true, false) as Button
	var hp := sheet.find_child("RuleValue_hp", true, false) as Label if sheet else null
	var jump := sheet.find_child("RuleValue_jump", true, false) as Label if sheet else null
	var sq_card := hub.cards["tour-r-2".sha256_text().left(32)] as Dictionary
	_check(sheet != null and hp != null and hp.get_theme_color("font_color") == UI.ACCENT and jump.get_theme_color("font_color") == UI.TEXT
		and (sheet.find_child("DetailsMode", true, false) as Label).text == "LONE WOLF"
		and (sheet.find_child("DetailsSize", true, false) as Label).text == "SQUAD  ·  4 VS 4"
		and (sheet.find_child("DetailsCount", true, false) as Label).text == "%d / %d" % [int(sq_card.filled), int(sq_card.total)]
		and sheet.find_child("DetailsFree", true, false) != null and sheet.find_child("DetailsEntry", true, false) == null
		and sheet.find_child("DetailsJoin", true, false) != null and cloud.join_state == "",
		"a tap on a row's body opens its VIEW DETAILS over the list (FREE, the places, off CLASSIC in yellow, JOIN at its foot), nothing joined")
	await at.shot("l06j_rooms_details")
	if sheet:
		sheet.pressed.emit()             # (a tap outside the sheet)
	await at.wait(0.2)
	_check(rpage.find_child("RoomDetails", true, false) == null or (rpage.find_child("RoomDetails", true, false) as Node).is_queued_for_deletion(),
		"a tap outside closes the sheet")
	# REFRESH: read again at once, then its countdown where its mark is
	var refresh := rpage.find_child("RoomsRefresh", true, false) as Button
	refresh.pressed.emit()
	await at.wait(0.3)
	_check(refresh.disabled and RoomList.refresh_until > Time.get_ticks_msec() + 8000, "REFRESH reads the list again, then counts 10 s down in its place")
	await at.shot("l06k_rooms_refresh_wait")
	RoomList.refresh_until = 0
	# (its own 0.25 s timer brings it back: waited for, up to 2 s, not a fixed 0.4 s that a slow frame can outlast)
	await _until(func() -> bool: return not refresh.disabled, 2.0)
	_check(not refresh.disabled, "... and is itself again after")
	# LOOKING FOR ROOMS: an empty list while it is heard
	var kept := hub.cards.duplicate(true)
	hub.cards.clear()
	cloud._rooms_sub_ms = Time.get_ticks_msec()
	cloud.rooms_changed.emit()
	await at.wait(0.3)
	var said := rpage.find_child("RoomsEmpty", true, false)
	_check(said != null and _shows(said, "LOOKING FOR ROOMS"), "an empty list just after the listening started says LOOKING FOR ROOMS")
	await at.shot("l06l_rooms_looking")
	await at.wait(2.4)
	said = rpage.find_child("RoomsEmpty", true, false)
	_check(said != null and not _shows(said, "LOOKING FOR ROOMS") and _shows(said, "NO OPEN ROOMS RIGHT NOW"), "... and after a moment that there are none")
	hub.cards = kept
	cloud._rooms_sub_ms = -100000
	cloud.rooms_changed.emit()
	await at.wait(0.3)


## The group's join again, with the game's server answering as on every phone that is online: a join
## asks the server about the room first (Server.fetch_code: a PAID CUSTOM room has a fee) and goes on
## with its answer, which comes a moment later. The group is left only when the room lets the player
## in (Cloud._room_enter), so that answer finds them still in it: LEAVE GROUP must hold for this join
## to its end (asked once), and the room list must be back meanwhile, saying LOOKING AT ROOM <id>...
## LEAVE GROUP sends that look-up at once, even when the list's copy of the PAID rooms is old by then
## (the server takes one call at a time: a refresh of the list sent in front of it made LOOKING AT
## ROOM... wait for both, up to twice ServerApi.HTTP_TIMEOUT_S). Then the answers that come after the
## player moved on (_late_answers).
## The server is a fake transport (ServerApi.transport) with a key of its own to sign: nothing leaves
## the machine. It holds every room's look-up until the tour has looked at the page (a slow network,
## and no race with the page's refresh), then answers as the real one does for a free room; while
## `hold_lists` is on it holds the list's refreshes too. The tour's own server (none) is put back
## after, and its rooms if they went (a lobby left bare stops the live list, which starts from nothing
## again: NetRooms.reset), so a failure here is not carried into the tour's later checks.
func _leave_group_server_answers(at: Node, lobby: Lobby, cloud: Cloud) -> void:
	var signer := Cloud.new()
	signer._use_key(Crypto.new().generate_rsa(2048))
	var was := {"transport": Server.transport, "identity": Server.identity, "hello_ok": Server.hello_ok, "coins": Server.coins,
		"cfg_t": Server._cfg_t, "open_list": Server.open_list, "open_ms": Server.open_ms}
	var rooms_was: Dictionary = NetRooms.hub().cards.duplicate(true)
	# the rooms' look-ups (GET /v1/t/open?code=<id>): how many came for each ID, the ones not answered
	# yet ("held"); the list's refreshes (GET /v1/t/open): how many came, the ones held ("lists_held")
	var looks := {"asked": {}, "held": [], "lists": 0, "lists_held": [], "hold_lists": false}
	Server.transport = func(req: Dictionary, done: Callable) -> void:
		var path := String(req.path)
		if path.contains("/v1/t/open?code="):
			var code := path.get_slice("?code=", 1)
			looks.asked[code] = int((looks.asked as Dictionary).get(code, 0)) + 1
			(looks.held as Array).append(done)
			return
		if path.ends_with("/v1/t/open"):
			looks.lists = int(looks.lists) + 1
			if bool(looks.hold_lists):
				(looks.lists_held as Array).append(done)
				return
		# (the list's PAID CUSTOM rooms: none; the lobby's poll: no coins, no invites)
		var answer := {"ok": true, "list": []} if path.contains("/v1/t/open") else {"ok": true, "coins": 0, "win_coins": 0, "active": "", "invites": []}
		done.call_deferred(200, JSON.stringify(answer))
	# answers the calls held under `key` ("held", "lists_held"): a free room (no PAID CUSTOM card), no PAID rooms
	var answer_held := func(key: String) -> void:
		var held: Array = looks[key]
		looks[key] = []
		for done: Callable in held:
			done.call(200, JSON.stringify({"ok": true, "list": []}))
	var asked := func(code: String) -> int: return int((looks.asked as Dictionary).get(code, 0))
	Server.identity = signer
	Server.hello_ok = true
	Server.coins = 0
	Server._cfg_t = 1.0e9                # (the runtime settings are not asked for meanwhile)
	lobby.friends.open("rooms")
	cloud.status = "online"
	await at.wait(0.6)
	var row := lobby.dialogs.modal.find_child("PublicRoom_141421", true, false) as Button if lobby.dialogs.modal else null
	if row:
		row.pressed.emit()
	await at.wait(0.4)
	var ask_ok := lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Button if lobby.dialogs.modal else null
	_check(Server.reachable() and ask_ok != null and ask_ok.text == "LEAVE GROUP" and cloud.join_state == "" and cloud.in_group() and asked.call("141421") == 0,
		"the server answering, in a group: a tap on a room asks LEAVE YOUR GROUP? first (nothing asked yet)")
	# By the time the player has read the rows and the question, the list's copy of the PAID rooms is
	# older than OPEN_FRESH_MS (read 20 s ago here), and a slow network holds a refresh of it.
	Server.open_ms = Time.get_ticks_msec() - 20000
	looks.hold_lists = true
	var lists_was := int(looks.lists)
	if ask_ok:
		ask_ok.pressed.emit()
		cloud.status = "online"          # (opening a page asks the cloud to connect: the tour holds it online)
	await _until(func() -> bool: return asked.call("141421") > 0, 1.0)
	_check(asked.call("141421") == 1, "... LEAVE GROUP asks the server about the room at once, no refresh of the list's old copy in front of it (%d refresh, %d look-up)" % [
		int(looks.lists) - lists_was, asked.call("141421")])
	await _until(func() -> bool: return lobby.dialogs.modal != null and _shows(lobby.dialogs.modal, "LOOKING AT ROOM 141421"), 1.0)
	var page := lobby.dialogs.modal
	_check(page != null and page.find_child("RoomsBar", true, false) != null and _shows(page, "LOOKING AT ROOM 141421")
		and cloud.join_state == "" and cloud.in_group() and asked.call("141421") == 1,
		"... LEAVE GROUP: the room list again, saying LOOKING AT ROOM 141421... while the server answers (%s, %d look-up)" % [
		"the list" if page != null and page.find_child("RoomsBar", true, false) != null else "no list", asked.call("141421")])
	await at.shot("l06m_room_leave_group_server")
	looks.hold_lists = false
	answer_held.call("lists_held")
	answer_held.call("held")
	await _until(func() -> bool: return cloud.join_state != "" or (lobby.dialogs.modal != null
		and lobby.dialogs.modal.find_child("ConfirmOk", true, false) != null), 1.0)
	var again := lobby.dialogs.modal.find_child("ConfirmOk", true, false) if lobby.dialogs.modal else null
	_check(cloud.join_state == "asking" and cloud.joining_code() == "141421" and again == null and asked.call("141421") == 1,
		"... and with the server's answer the join goes on, LEAVE YOUR GROUP? not asked again (state %s%s, %d look-up)" % [
		cloud.join_state, ", asked again" if again else "", asked.call("141421")])
	cloud.leave_join()
	await _late_answers(at, lobby, cloud, looks, answer_held, rooms_was)
	# (every call answered, the fake server's last answers in, then the tour's own server again)
	answer_held.call("lists_held")
	answer_held.call("held")
	await _until(func() -> bool: return not Server._busy and Server._queue.is_empty(), 3.0)
	Server.transport = was.transport
	Server.identity = was.identity
	Server.hello_ok = was.hello_ok
	Server.coins = was.coins
	Server._cfg_t = was.cfg_t
	Server.open_list = was.open_list
	Server.open_ms = was.open_ms
	signer.free()
	# (the lobby follows the list's listening once a frame: settled first, else it starts again from
	# nothing right after the rooms are put back)
	await at.get_tree().process_frame
	await at.get_tree().process_frame
	if NetRooms.hub().cards.is_empty() and not rooms_was.is_empty():
		NetRooms.hub().cards = rooms_was
		cloud.rooms_changed.emit()


## The room's look-up answered late (a slow network) after the player moved on: the answer goes on
## only while the page that asked is open and no other room was tapped on it since. X on the list
## while it says LOOKING AT ROOM... after LEAVE GROUP (nothing joined: the group stays, as on CANCEL),
## Android back there with no group, and a second room tapped meanwhile (the room tapped last is the
## one joined). And the page that asked need not be the list: TRY ANOTHER PASSWORD's popup comes
## from the join page and its JOIN goes on with the answer (it was dropped: the page was not "rooms").
## looks, answer_held: _leave_group_server_answers' fake server; rooms: the tour's rooms.
func _late_answers(at: Node, lobby: Lobby, cloud: Cloud, looks: Dictionary, answer_held: Callable, rooms: Dictionary) -> void:
	var held := func() -> int: return (looks.held as Array).size()
	# in a group: LEAVE GROUP, then the list's X while it says LOOKING AT ROOM...
	await _rooms_again(at, lobby, cloud, rooms)
	_tap_room(lobby, "141421")
	await at.wait(0.4)
	var go := lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Button if lobby.dialogs.modal else null
	var asked_first := go.text if go else "-"     # (read before the tap: it closes the question, which frees it)
	if go:
		go.pressed.emit()
		cloud.status = "online"
	await _until(func() -> bool: return _modal_shows(lobby, "LOOKING AT ROOM 141421") and held.call() == 1, 1.0)
	var looking := _modal_shows(lobby, "LOOKING AT ROOM 141421") and int(held.call()) == 1
	var x := lobby.dialogs.modal.find_child("Close", true, false) as Button if lobby.dialogs.modal else null
	if x:
		x.pressed.emit()
	await at.wait(0.2)
	var shut := lobby.dialogs.modal == null
	answer_held.call("held")
	await at.wait(0.5)
	_check(asked_first == "LEAVE GROUP" and looking and shut and lobby.dialogs.modal == null and cloud.join_state == "" and cloud.in_group(),
		"in a group, X on the list while it says LOOKING AT ROOM... after LEAVE GROUP: the late answer joins nothing, no page comes back, the group stays (%s, join '%s' %s)" % [
		_page_said(lobby), cloud.join_state, cloud.joining_code()])
	# no group: Android back while the list says LOOKING AT ROOM...
	cloud.leave_join()
	cloud.group = {}
	await _rooms_again(at, lobby, cloud, rooms)
	_tap_room(lobby, "141421")
	await _until(func() -> bool: return _modal_shows(lobby, "LOOKING AT ROOM 141421") and held.call() == 1, 1.0)
	looking = _modal_shows(lobby, "LOOKING AT ROOM 141421") and held.call() == 1
	lobby.notification(NOTIFICATION_WM_GO_BACK_REQUEST)
	await at.wait(0.2)
	shut = lobby.dialogs.modal == null
	answer_held.call("held")
	await at.wait(0.5)
	_check(looking and shut and lobby.dialogs.modal == null and cloud.join_state == "",
		"no group, Android back while the list says LOOKING AT ROOM...: the late answer joins nothing, no page comes back (%s, join '%s' %s)" % [
		_page_said(lobby), cloud.join_state, cloud.joining_code()])
	# another room tapped while the list says LOOKING AT ROOM...: the answers come in the order asked
	cloud.leave_join()
	await _rooms_again(at, lobby, cloud, rooms)
	_tap_room(lobby, "141421")
	await _until(func() -> bool: return _modal_shows(lobby, "LOOKING AT ROOM 141421") and held.call() == 1, 1.0)
	_tap_room(lobby, "314159")
	await at.wait(0.2)
	var second := _modal_shows(lobby, "LOOKING AT ROOM 314159")
	answer_held.call("held")             # (141421's answer: then 314159's look-up goes out)
	await _until(func() -> bool: return held.call() == 1 or cloud.join_state != "", 1.0)
	answer_held.call("held")
	await _until(func() -> bool: return cloud.join_state != "", 1.0)
	_check(second and cloud.join_state == "asking" and cloud.joining_code() == "314159",
		"another room tapped while the list says LOOKING AT ROOM...: the room tapped last is joined, the first one's late answer joins nothing (join '%s' %s)" % [
		cloud.join_state, cloud.joining_code()])
	# TRY ANOTHER PASSWORD after a WRONG PASSWORD: its popup comes from the join page, not the list,
	# and is the page that asked; it is still open when the answer comes, so the room is joined
	cloud.leave_join()
	cloud.join_room("141421", "1111", NetRooms.hub().by_code("141421"))
	cloud.join_state = "wrong"           # (the host's NO to that password, by hand: the tour has no host)
	lobby.friends._room_join_code = "141421"
	lobby.friends.open("room")
	await at.wait(0.4)
	var retry := lobby.dialogs.modal.find_child("JoinRetry", true, false) as Button if lobby.dialogs.modal else null
	var retried := retry != null         # (kept before the tap: the popup it opens frees the page)
	if retry:
		retry.pressed.emit()
	await at.wait(0.4)
	var pin := lobby.dialogs.modal.find_child("RoomPinAsk", true, false) as LineEdit if lobby.dialogs.modal else null
	var pin_go := lobby.dialogs.modal.find_child("RoomPinJoin", true, false) as Button if lobby.dialogs.modal else null
	var typed := pin != null and pin_go != null
	if typed:
		pin.text = "4321"
		pin_go.pressed.emit()
	await _until(func() -> bool: return held.call() == 1, 1.0)
	var waited := int(held.call()) == 1 and cloud.join_state == ""
	answer_held.call("held")
	await _until(func() -> bool: return cloud.join_state != "", 1.0)
	_check(retried and typed and waited and cloud.join_state == "asking" and cloud.joining_code() == "141421",
		"TRY ANOTHER PASSWORD with the server answering: JOIN asks it about the room, and its answer joins the room (join '%s' %s)" % [
		cloud.join_state, cloud.joining_code()])
	cloud.leave_join()


## The room list opened again with the tour's rooms: a lobby left bare stops the live list, which
## starts from nothing when a page wants it again (NetRooms.reset).
func _rooms_again(at: Node, lobby: Lobby, cloud: Cloud, rooms: Dictionary) -> void:
	lobby.friends.open("rooms")
	cloud.status = "online"
	if NetRooms.hub().cards.is_empty():
		NetRooms.hub().cards = rooms.duplicate(true)
		cloud.rooms_changed.emit()
	await at.wait(0.6)


## A tap on the join mark of the listed room `code` (no row moved under the finger).
func _tap_room(lobby: Lobby, code: String) -> void:
	NetRooms.hub().moved_ms = -100000
	var row := lobby.dialogs.modal.find_child("PublicRoom_" + code, true, false) as Button if lobby.dialogs.modal else null
	if row:
		row.pressed.emit()


## Whether the page or popup open shows `part` in a label.
func _modal_shows(lobby: Lobby, part: String) -> bool:
	return lobby.dialogs.modal != null and is_instance_valid(lobby.dialogs.modal) and _shows(lobby.dialogs.modal, part)


## What is open, for a check's line: the page's title, "a popup", or "no page".
func _page_said(lobby: Lobby) -> String:
	var m := lobby.dialogs.modal
	if m == null or not is_instance_valid(m):
		return "no page"
	var t := m.find_child("PageTitle", true, false) as Label
	return "page " + t.text if t else "a popup"


func _shows(root: Node, part: String) -> bool:
	for c in root.find_children("*", "Label", true, false):
		if (c as Label).text.contains(part):
			return true
	return false


func _check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
		print("FAIL  " + what)
	else:
		print("ok    " + what)


## SELECT MODE as a page: the MODES tab, both cards side by side (LONE WOLF first) filling the page
## between the tab bar and the bottom row, inside the screen, in the reference's recipe (the name, the
## arena box, the "?" in the bottom right corner, LONE WOLF's DUEL tick top left; no chips, no
## numbers); the bottom row's four ways at the right.
func _check_mode_page(lobby: Lobby) -> void:
	var page := lobby.dialogs.modal
	var vs := lobby.get_viewport().get_visible_rect().size
	var tab := page.find_child("ModeTab", true, false) as Label if page else null
	var a := page.find_child("Mode_lonewolf", true, false) as Control if page else null
	var b := page.find_child("Mode_training", true, false) as Control if page else null
	var ways := page.find_child("ModeWays", true, false) as Control if page else null
	_check(page != null and page.has_meta("page") and tab != null and tab.text == "MODES", "SELECT MODE is a page with the MODES tab")
	if a == null or b == null or ways == null:
		_check(false, "the mode page has both cards and the bottom row")
		return
	var ra := a.get_global_rect()
	var rb := b.get_global_rect()
	_check(absf(ra.position.y - rb.position.y) < 1.0 and ra.end.x < rb.position.x and ra.size.y >= 300.0 and rb.end.x <= vs.x
		and ra.end.y < ways.get_global_rect().position.y and ways.get_global_rect().end.y <= vs.y,
		"the mode cards stand side by side above the bottom row, LONE WOLF first, on the screen (%s %s)" % [str(ra), str(rb)])
	var last_x := -1.0
	for k: String in ["rooms", "local", "training", "help"]:
		var w := ways.find_child("ModeWay_" + k, true, false) as Button
		_check(w != null and w.size.y >= UI.TOUCH_MIN and w.get_global_rect().end.x <= vs.x and w.global_position.x > last_x,
			"the bottom row has %s, in its place" % k)
		if w:
			last_x = w.global_position.x
	for card: Control in [a, b]:
		var m := String(card.name).trim_prefix("Mode_")
		var help := card.find_child("Help_" + m, true, false) as Control
		var arena := card.find_child("ModeArena", true, false) as Label
		var rc := card.get_global_rect()
		_check(help != null and help.get_global_rect().end.distance_to(rc.end) < 4.0 and help.size.x >= UI.TOUCH_MIN
			and arena != null and arena.text == "Cargo Cage" and card.find_children("*", "BaseButton", true, false).size() == (2 if m == "lonewolf" else 1),
			"%s's card: the arena box, the ? in its bottom right corner, no chips" % m)
	var tick := a.find_child("DuelTick", true, false) as Control
	_check(tick != null and tick.get_global_rect().position.distance_to(ra.position) < 4.0 and tick.size.y >= UI.TOUCH_MIN,
		"LONE WOLF's card has the DUEL tick in its top left corner")
	var ta := a.find_child("ModeTitle", true, false) as Control
	var tb := b.find_child("ModeTitle", true, false) as Control
	_check(ta != null and tb != null and absf(ta.global_position.y - tb.global_position.y) < 1.0, "both cards' names line up")


## The TEAM box stands just above the mode card, as wide as it, inside the screen.
## Stands in for a phone's camera cutout (Vector2(-1, -1) takes it away) and lays the lobby out for
## it before the next shot: the lobby follows a cutout on a resize and once a second of game time
## (UI.keep_clear_of_cutout), and in a slow capture the game's clock runs behind the tour's waits,
## so a shot could show the layout before the change.
func _cutout(lobby: Lobby, m: Vector2) -> void:
	UI.margins_for_test = m
	lobby._main_ui.resized.emit()
	await _at_ref.wait(0.2)


func _check_box_place(lobby: Lobby) -> void:
	var panel := lobby.dialogs.size_box.find_child("SizeBoxPanel", true, false) as Control if lobby.dialogs.size_box else null
	var pr := panel.get_global_rect() if panel else Rect2()
	var cr := lobby.mode_card.get_global_rect()
	_check(panel != null and pr.end.y <= cr.position.y + 0.5 and pr.end.y >= cr.position.y - 20.0 and absf(pr.size.x - cr.size.x) < 1.0
		and absf(pr.end.x - cr.end.x) < 1.0 and pr.position.y >= 0.0, "the TEAM box is just above the mode card, as wide as it (%s over %s)" % [str(pr), str(cr)])


func _text(root: Node, node_name: String) -> String:
	var l := root.find_child(node_name, true, false) as Label if root else null
	return l.text if l else ""


## Whether a server URL is on this machine (the tour's: a closed port; run_checks.sh's, lwrun's).
static func _local(url: String) -> bool:
	return url.begins_with("http://127.0.0.1") or url.begins_with("http://localhost")


## Waits (game time, 0.1 s steps) until cond() is true or `seconds` pass.
func _until(cond: Callable, seconds: float) -> void:
	var t := 0.0
	while not cond.call() and t < seconds:
		await _at_ref.wait(0.1)
		t += 0.1
