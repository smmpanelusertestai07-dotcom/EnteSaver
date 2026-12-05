extends Node
## Friends and custom rooms end to end (Cloud through tests/mqtt_mock.gd, started by
## tools/qa/run_checks.sh). The guest (LW_NET_ROLE=guest) asks the host to be friends and the host
## accepts; each phone lists the other's signed player card (v2: picture, banner, level and
## signature, kept by the relay) and sees a new banner arrive once the other phone changes it;
## the host opens room 424242 (ROOM chat: the guest says hi, the host answers) with password 4821 and rules (first to 1, unlimited walls
## and ammo, and this build's RoomRules off their defaults: HP 100, speed 125%, jump 150%, one gun
## the whole match (the sniper), no aim assist, a room name); the guest tries a wrong password (refused), then the right one; the host sees it in
## the room and starts (before that, _public_room: PUBLIC rooms LIVE on the guest's open CUSTOM ROOM list: a new room within about 2 s,
## its n / max following a join and a leave, QUICK JOIN, a room with a password (the padlock, JOIN BY ID, a wrong password, the right one),
## the host's CLOSE ROOM (a notice, back on the list, the row gone), both phones hosting at once; the private room never shows there);
## both play the match with the room's rules (the host's walls never run out)
## (the room's rules reach the guest with the room before START; both phones' arenas play HP 100,
## the speed, the jump, the sniper without a pick panel, no aim assist) and the host wins; both are back in
## the same room after it; the room's second match the guest QUITs at once, the host stays on its results
## (BACK TO ROOM, no REMATCH) for 45 s while the guest waits for it, and both are in the room again
## (_quit_and_wait). Prints "ROOM CHECK DONE bad=N".

const CODE := "424242"
const RULES := {"rounds": 1, "walls": true, "ammo": true, "frags": false, "hp": 100, "speed": 125, "jump": 150,
	"gun": "fixed", "gun_id": "sniper", "aim": false, "name": "CHECK ROOM"}
const PIN := "4821"
## Each phone's name card (its banner changes to "then" once it has seen the other's card).
const CARDS := {
	"host": {"avatar": "neon", "banner": "hive", "signature": "HOST SIDE", "xp": 5740, "then": "shards"},
	"guest": {"avatar": "royal", "banner": "scope", "signature": "GUEST SIDE", "xp": 0, "then": "contour"},
}

var bad := 0
var at: Node


func run(autotest: Node) -> int:
	at = autotest
	var host := OS.get_environment("LW_NET_ROLE") == "host"
	var me: Dictionary = CARDS["host" if host else "guest"]
	var them: Dictionary = CARDS["guest" if host else "host"]
	for k: String in ["avatar", "banner", "signature", "xp"]:
		Game.profile[k] = me[k]
	var cloud := Game.cloud_service()
	cloud.start_lobby()
	var started := [false]
	cloud.session_started.connect(func(_h: bool) -> void: started[0] = true)
	if not await _until(func() -> bool: return cloud.status == "online" and not cloud.peers.is_empty(), 30.0):
		return _done("the other phone was never seen in the lobby")
	var other := String(cloud.peers.keys()[0])
	# Friends: the guest asks, the host accepts, both list each other.
	if host:
		if not await _until(func() -> bool: return cloud.friend_requests.has(other), 20.0):
			return _done("no friend request arrived")
		cloud.answer_friend(other, true)
	else:
		if not cloud.request_friend(other):
			return _done("friend request not sent")
	if not await _until(func() -> bool: return Game.is_friend(other), 20.0):
		_fail("not friends after the request was accepted")
	if not cloud.friend_requests.is_empty() or not (Game.profile.friend_out as Dictionary).is_empty():
		_fail("friend requests left over after the answer")
	# ALL PLAYERS: the other phone's signed card (v3, with its career) is kept by the relay and listed whole; a
	# change of its banner publishes it again.
	cloud.start_directory()
	if not await _until(func() -> bool: return cloud.directory.has(other), 20.0):
		_fail("the other player's card never arrived")
	else:
		var card: Dictionary = cloud.directory[other]
		var level := clampi(1 + int(them.xp) / Game.XP_PER_LEVEL, 1, Cloud.CARD_LEVEL_MAX)
		if String(card.name) != String(cloud.peers[other].name):
			_fail("the card's name differs from the lobby's")
		if int(card.v) != 3 or (card.career as Dictionary).size() != 5 or card.avatar != them.avatar or card.banner != them.banner or int(card.level) != level \
				or card.signature != them.signature:
			_fail("the other player's v3 card did not come through whole: %s" % str(card))
		at.log_line("card v3: picture %s, banner %s, LV %d, \"%s\", career %s" % [card.avatar, card.banner, int(card.level), card.signature,
			str(card.career)])
		Game.profile.banner = me.then
		if not await _until(func() -> bool: return String((cloud.directory.get(other, {}) as Dictionary).get("banner", "")) == them.then, 20.0):
			_fail("the other player's new banner never arrived (a changed card is published again)")
	cloud.stop_directory()
	at.log_line("friends: %s (code %s)" % [Game.is_friend(other), Cloud.friend_code(other)])
	# Friends chat (NetChat): each phone sends the other a message, encrypted to the friend's key and
	# left on the relay; it arrives and is kept (unread), and its waiting copy is taken off the relay.
	var why := "?"
	for _i in 12:
		why = cloud.send_friend_chat(other, "hello from %s!" % ("host" if host else "guest"))
		if why == "":
			break
		await at.wait(0.5)
	if why != "":
		_fail("the friends chat message could not be sent (%s)" % why)
	var want := "HELLO FROM %s!" % ("GUEST" if host else "HOST")
	if not await _until(func() -> bool: return NetChat.messages(other).any(func(m: Array) -> bool:
			return not bool(m[1]) and String(m[2]) == want), 20.0):
		_fail("the friend's chat message never arrived")
	else:
		at.log_line("friends chat: \"%s\", unread %d" % [want, NetChat.unread(other)])
	# A PUBLIC room (scripts/net_rooms.gd): the host's signed card reaches the guest's CUSTOM ROOM
	# list, the guest joins it by tapping its row (no password), the host closes it again.
	await _public_room(cloud, host, other)
	await _both_host(cloud, host)
	# Custom room (PRIVATE: never listed, joined by its ID and password).
	if host:
		cloud.open_room(PIN, RULES, CODE)
		if not await _until(func() -> bool: return not cloud.room_guest.is_empty(), 40.0):
			return _done("nobody joined the room")
		if String(cloud.room_guest.id) != other:
			_fail("the wrong player joined the room")
		# ROOM chat (the room's group, end to end encrypted with its key): the guest's line arrives
		# with its name, the host answers.
		if not await _until(func() -> bool: return _room_lines(cloud, false).size() > 0, 20.0):
			_fail("the guest's ROOM chat line never arrived")
		else:
			at.log_line("room chat here: %s" % str(_room_lines(cloud, false)))
		await _say(cloud, "welcome in")
		await at.wait(1.0)
		if not cloud.start_room_match():
			return _done("the room's match did not start")
	else:
		cloud.start_rooms("check")  # (listening: a private room must never come up here)
		await at.wait(1.0)          # the host opens the room
		cloud.join_room(CODE, "0000")
		if not await _until(func() -> bool: return cloud.join_state == "wrong", 20.0):
			_fail("a wrong password was not refused (state %s)" % cloud.join_state)
		cloud.join_room(CODE, PIN)
		if not await _until(func() -> bool: return cloud.join_state == "in", 20.0):
			return _done("the right password did not get in (state %s)" % cloud.join_state)
		# The room's rules reach the joiner with the room (the host's roster), before START.
		if not await _until(func() -> bool: return int(cloud.room_rules_now().get("hp", 0)) == 100, 15.0):
			_fail("the room's rules never reached the joiner before the start (%s)" % str(cloud.room_rules_now()))
		elif String(cloud.room_rules_now().name) != "CHECK ROOM":
			_fail("the room's name did not come with its rules")
		# a private room is never listed
		if not NetRooms.hub().by_code(CODE).is_empty() or not NetRooms.hub().list().is_empty():
			_fail("the private room shows in the public list")
		cloud.stop_rooms("check")
		await _say(cloud, "hi host")
		if not await _until(func() -> bool: return _room_lines(cloud, false).any(func(m: Array) -> bool: return String(m[3]) == "WELCOME IN"), 15.0):
			_fail("the host's ROOM chat answer never arrived")
		else:
			at.log_line("room chat here: %s" % str(_room_lines(cloud, false)))
	if not await _until(func() -> bool: return started[0], 30.0):
		return _done("no session")
	if not await _until(func() -> bool: return get_tree().current_scene != null and get_tree().current_scene.name == "Arena", 30.0):
		return _done("the lobby never started the match")
	var arena: Node = get_tree().current_scene
	at.log_line("room rules here: %s, rounds to win %d" % [str(Game.room_rules), int(arena.get("rounds_to_win"))])
	if not bool(Game.room_rules.get("walls", false)) or not bool(Game.room_rules.get("ammo", false)) \
			or int(arena.get("rounds_to_win")) != 1:
		_fail("the room's rules did not reach this phone's match")
	await at.wait_for_phase(arena, 1, 60.0)
	if arena.get("phase") != 1:
		return _done("never reached FIGHT")
	await at.wait(1.5)
	var p: Fighter = arena.get("player")
	var b: Fighter = arena.get("bot")
	# Both phones play by this build's room rules (RoomRules on the arena).
	var rr: RoomRules = arena.get("rules")
	at.log_line("room rules object: custom %s, HP %d, speed x%.2f, jump x%.2f, gun %s, assist %s, player HP %d" % [rr.custom, int(p.hp_max),
		p.rule_speed, p.rule_jump, p.gun().id, (p as Player).room_assist, int(p.hp)])
	if not rr.custom or p.hp_max != 100.0 or p.hp > 100.0 or b.hp_max != 100.0 or not is_equal_approx(p.rule_speed, 1.25) \
			or not is_equal_approx(p.rule_jump * p.rule_jump, 1.5) or (p as Player).room_assist:
		_fail("this phone's match does not play the room's HP / speed / jump / aim rules")
	# The HUD measures health against the room's HP (HP 100: "HP 100/100", not "/200").
	var hp_said := String((arena.get("hud") as Node).call("hp_label"))
	if hp_said != "HP %d/100" % ceili(p.hp):
		_fail("the HUD's HP label should read against the room's HP 100 (%s)" % hp_said)
	if p.gun().id != "sniper" or b.gun().id != "sniper" or bool((arena.get("hud") as Node).get("panels").pick_open):
		_fail("ONE GUN: both fighters should hold the sniper without a pick panel (%s / %s)" % [p.gun().id, b.gun().id])
	# The online HUD layer: the round trip to the other phone is measured, and the host's chat line
	# (the room's encryption) shows in the guest's feed.
	var hud_net: HudNet = (arena.get("hud") as Node).get_node_or_null("HudNet")
	if hud_net == null:
		_fail("the online HUD layer (ping, chat) is missing")
	else:
		if not await _until(func() -> bool: return cloud.peer_rtt >= 0 and cloud.relay_rtt >= 0, 10.0):
			_fail("no round trip measured (opponent %d ms, relay %d ms)" % [cloud.peer_rtt, cloud.relay_rtt])
		at.log_line("ping: opponent %d ms, relay %d ms" % [cloud.peer_rtt, cloud.relay_rtt])
		if host:
			hud_net.send("nice shot")
		elif not await _until(func() -> bool: return hud_net.feed.any(func(e: Dictionary) -> bool: return String(e.text) == "NICE SHOT"), 10.0):
			_fail("the opponent's chat line never showed")
	if host:
		p.deploy_shield()
		await at.wait(0.3)
		if p.shields < 9 or p.weapon().reserve < 300:
			_fail("unlimited walls / ammo did not top up (walls %d, reserve %d)" % [p.shields, p.weapon().reserve])
		await at.wait(1.0)
		await _shoot_down(at, arena, p, b)
	if not await _until(func() -> bool: return bool(arena.get("_result_shown")), 30.0):
		return _done("the match did not end")
	var winner: Variant = arena.get("_winner")
	if host and winner != p:
		_fail("host should win")
	if not host and winner != b:
		_fail("guest should lose")
	await at.wait(1.0)
	if not await _back_in_room(cloud, host, other):
		return _done("")
	await _quit_and_wait(cloud, host, other)
	return _done("")


## After the room's match both phones go back to the lobby (as the results' LOBBY button does) and
## are in the SAME room again (Cloud.room_keep / room_resume): the host's is open with its ID,
## password and rules, still private; the player asks by itself, waits for the host and is let in
## without typing anything; each sees the room's page (the host with START, the player with LEAVE).
## go: false when this phone is already back in the lobby (the player who quit the match). Whether
## both are back in the room.
func _back_in_room(cloud: Cloud, host: bool, other: String, go := true, wait_s := 40.0) -> bool:
	if go:
		Game.goto_lobby()
	if not await _until(func() -> bool: return get_tree().current_scene is Lobby, 20.0):
		_fail("the lobby never came back after the room's match")
		return false
	var lobby := get_tree().current_scene as Lobby
	if host:
		if not await _until(func() -> bool: return cloud.room_code == CODE and cloud.in_room(), 15.0):
			_fail("the host's room did not open again after its match (room \"%s\")" % cloud.room_code)
			return false
		if cloud.room_pin != PIN or cloud.room_public or int(cloud.room_rules.get("hp", 0)) != 100 \
				or String(cloud.room_rules.get("name", "")) != "CHECK ROOM" or NetRooms.hub().hosting != "":
			_fail("the room that opened again is not the one the match came from (%s, public %s)" % [str(cloud.room_rules), cloud.room_public])
		if not await _until(func() -> bool: return cloud.group_members().size() == 2, wait_s):
			_fail("the player did not come back into the room after its match")
			return false
		elif not cloud.group_members().any(func(m: Dictionary) -> bool: return String(m.id) == other):
			_fail("the wrong player came back into the room")
	else:
		if not await _until(func() -> bool: return cloud.join_state == "in" and cloud.group_members().size() == 2, wait_s):
			_fail("the player was not let back into the room after its match (state \"%s\", room \"%s\")" % [cloud.join_state, cloud.joining_code()])
			return false
		if cloud.joining_code() != CODE or int(cloud.room_rules_now().get("hp", 0)) != 100:
			_fail("the room the player is back in is not the one the match came from (%s)" % str(cloud.room_rules_now()))
	await at.wait(1.0)
	var page: Node = await _page_in_front(lobby)
	if page == null or page.find_child("RoomHead", true, false) == null or page.find_child("SlotPanel", true, false) == null \
			or (page.find_child("RoomStart", true, false) != null) != host or (page.find_child("RoomLeave", true, false) == null):
		_fail("back from the match the room's page should be open (the host with START, the player without)")
	else:
		at.log_line("back in room %s after its match: %d in it" % [CODE, cloud.group_members().size()])
	await at.wait(3.0)                   # (the other phone looks at its side)
	return true


## The lobby's page, once what may be in front of it is closed (as a player finds it: a notice about
## the match, the name editor of a first start).
func _page_in_front(lobby: Lobby) -> Node:
	var page := lobby.dialogs.modal
	for front: String in ["NoticeOk", "NameOk"]:
		var b := page.find_child(front, true, false) as Button if page else null
		if b:
			at.log_line("in front of the room's page: %s" % front)
			b.pressed.emit()
			await at.wait(0.6)
			page = lobby.dialogs.modal
	return page


## Phone test of 1.11.0: the player who QUIT a room's match waited on "BACK TO ROOM nnnnnn: WAITING FOR
## ITS HOST..." and gave up (NO ROOM FOUND) while the host was still on the match's results; the room
## was alive and its host came back to it. The room's second match: the guest QUITs it in its first
## fight (the pause menu's QUIT MATCH), so the host wins (the opponent left) and stays on its results
## for 45 s (BACK TO ROOM there, no REMATCH); the guest, back in the lobby, waits the whole time, held
## by the host's answers ("ITS HOST IS FINISHING THE MATCH", Cloud.room_held) and never giving up; the
## host taps BACK TO ROOM and the guest is back in the room by itself.
const RESULTS_S := 45.0
func _quit_and_wait(cloud: Cloud, host: bool, other: String) -> void:
	var lobby := get_tree().current_scene as Lobby
	if host:
		var start := lobby.dialogs.modal.find_child("RoomStart", true, false) as Button if lobby and lobby.dialogs.modal else null
		if start == null or not await _until(func() -> bool: return not cloud.room_guest.is_empty(), 20.0):
			_fail("the host could not START the room's second match (START %s, player %s)" % [start != null, str(cloud.room_guest)])
			return
		start.pressed.emit()
	if not await _until(func() -> bool: return get_tree().current_scene != null and get_tree().current_scene.name == "Arena", 40.0):
		_fail("the room's second match never loaded")
		return
	var arena: Node = get_tree().current_scene
	await at.wait_for_phase(arena, 1, 60.0)
	if not is_instance_valid(arena) or arena.get("phase") != 1:
		_fail("the room's second match never reached its first fight")
		return
	if not host:
		await at.wait(1.0)
		arena.call("open_pause")
		await at.wait(0.5)
		var menu: Node = null
		for c: Node in (arena.get("pause_layer") as Node).get_children():
			if c is PauseMenu:
				menu = c
		if menu == null:
			_fail("the pause menu (QUIT MATCH) did not open")
			return
		menu.call("_quit_now")               # (QUIT MATCH, its question answered QUIT)
		if not await _until(func() -> bool: return get_tree().current_scene is Lobby and cloud.room_waiting_host(), 20.0):
			_fail("the player who quit is not asking to be let back into the room (state \"%s\")" % cloud.join_state)
			return
		if not await _until(func() -> bool: return cloud.room_held(), 15.0):
			_fail("the host on its results never told the player to wait for it")
		lobby = get_tree().current_scene as Lobby
		var page: Node = await _page_in_front(lobby)
		var said := page.find_child("JoinState", true, false) as Label if page else null
		if said == null or not said.text.contains("FINISHING THE MATCH"):
			_fail("the player's page should say its host is finishing the match (\"%s\")" % (said.text if said else "no page"))
		else:
			at.log_line("the player waits: \"%s\"" % said.text)
		# the whole time the host sits on its results, the player waits (never NO ROOM FOUND)
		var waited := 0.0
		while cloud.join_state == "asking" and waited < RESULTS_S + 40.0:
			await at.wait(0.5)
			waited += 0.5
		if cloud.join_state != "in":
			_fail("the player gave up waiting for the room's host after %.0f s (state \"%s\")" % [waited, cloud.join_state])
			return
		at.log_line("the player was let back in after waiting %.0f s for the host on its results" % waited)
		if waited < RESULTS_S - 10.0:
			_fail("the player was let in before its host left its results (%.0f s)" % waited)
		await _back_in_room(cloud, host, other, false, 20.0)
		return
	if not await _until(func() -> bool: return bool(arena.get("_result_shown")), 30.0):
		_fail("the host's match did not end when the player quit")
		return
	var back: Array = [null]
	if not await _until(func() -> bool:
			back[0] = get_tree().current_scene.find_child("BackToRoom", true, false) if get_tree().current_scene else null
			return back[0] != null, 20.0):
		_fail("the host's results of the room's match should offer BACK TO ROOM")
		return
	var scene := get_tree().current_scene
	if scene.find_child("Rematch", true, false) != null or scene.find_child("Lobby", true, false) != null:
		_fail("the results of a room's match should offer no REMATCH and no LOBBY besides BACK TO ROOM")
	at.log_line("the host stays %.0f s on its results (BACK TO ROOM)" % RESULTS_S)
	await at.wait(RESULTS_S)
	if not is_instance_valid(back[0]) or cloud.away_code() != CODE:
		_fail("the host left its results, or forgot its room, while it sat there")
		return
	(back[0] as Button).pressed.emit()
	await _back_in_room(cloud, host, other, false, 30.0)


## PUBLIC rooms, LIVE (the guest's CUSTOM ROOM page is open the whole time; the phones agree on
## the moment over the friends chat):
##  1. the guest's list is empty (LOOKING FOR ROOMS at first, then the empty state with CREATE ROOM)
##     and says so to the host;
##  2. the host opens PUB_CODE (DUO, PUBLIC as a new room is, no password): its row shows on the
##     guest's list within about 2 s, reading 1 / 4 with no padlock;
##  3. the guest taps the row and is in without a password: the card says 2 / 4 within about 2 s;
##     the guest leaves: 1 / 4 again; QUICK JOIN gets in as well;
##  4. the host opens LOCK_CODE with a password instead: the row changes to it, with the padlock;
##     the guest types the ID (JOIN BY ID), a wrong password is refused with TRY ANOTHER PASSWORD,
##     the right one gets in;
##  5. the host closes the room: the guest gets the notice and is back on the list, the row gone
##     within about 2 s.
## Between those:
##  2b. REFRESH (the listening from nothing) gets the open room again from the card the relay keeps
##      (nobody but the host may publish on that topic: the relay's mayPublish, tests/relay_unit.gd);
## and a third player, the stranger, played by the guest with a key of its own: it logs in to the
## relay as its own account and publishes on its own room topic, as any host does (_Third):
##  3b. another room's card comes while the guest sits in the room: the room's page is not built
##      again; that card is a 1.10.x host's (no "sv"): 3c. it is listed, a tap joins nothing and
##      says its host must update, QUICK JOIN does not take it; 3d. it closes the 1.10.x way (an
##      empty message) and goes about DOUBT_MS later;
##  3e. JOIN BY ID of a room this phone holds no card of, with no password: in (tied to the host
##      that proved itself with its signed answer).
const PUB_CODE := "616161"
const OLD_CODE := "919191"
const LOCK_CODE := "717171"
const LOCK_PIN := "2468"
func _public_room(cloud: Cloud, host: bool, other: String) -> void:
	var lobby := get_tree().current_scene as Lobby
	if lobby == null:
		_fail("the public room needs the lobby")
		return
	var hub := NetRooms.hub()
	if host:
		if not await _until(func() -> bool: return _heard(other, "LIST OPEN"), 40.0):
			_fail("the guest never said its room list is open")
		# (the visits are counted as the room's group changes: a short one is not missed between two looks)
		var visits := {"in": 0, "out": 0, "last": 1, "wrong": false}
		var watch := func() -> void:
			var n := cloud.group_members().size()
			if n >= 2 and int(visits["last"]) < 2:
				visits["in"] = int(visits["in"]) + 1
				if not cloud.group_members().any(func(m: Dictionary) -> bool: return String(m.id) == other):
					visits["wrong"] = true
			elif n < 2 and int(visits["last"]) >= 2:
				visits["out"] = int(visits["out"]) + 1
			visits["last"] = n
		cloud.group_changed.connect(watch)
		cloud.open_room("", {"name": "OPEN DOORS"}, PUB_CODE, 2, true)
		for step: Array in [["in", 1, "nobody joined the public room from the list"], ["out", 1, "the guest's leave was not seen"],
				["in", 2, "QUICK JOIN did not get the guest in"], ["out", 2, "the guest's second leave was not seen"],
				["in", 3, "a typed ID with no password did not get the guest in"], ["out", 3, "the guest's third leave was not seen"]]:
			if not await _until(func() -> bool: return int(visits[String(step[0])]) >= int(step[1]), 30.0):
				_fail(String(step[2]))
		cloud.group_changed.disconnect(watch)
		if bool(visits["wrong"]):
			_fail("the wrong player joined the public room")
		at.log_line("public room: the guest joined from the list, with QUICK JOIN and by its typed ID, and left each time (%d in, %d out)" % [int(visits["in"]), int(visits["out"])])
		await at.wait(2.5)               # (the guest reads 1 / 4 again)
		cloud.open_room(LOCK_PIN, {"name": "LOCKED DOORS"}, LOCK_CODE, 1, true)
		if not await _until(func() -> bool: return not cloud.room_guest.is_empty(), 40.0):
			_fail("nobody joined the public room with a password")
		elif String(cloud.room_guest.id) != other:
			_fail("the wrong player joined the room with a password")
		await at.wait(1.5)
		cloud.close_room()
		await at.wait(1.0)
		if hub.hosting != "":
			_fail("the public room's card was not taken back when it closed")
		await at.wait(3.0)
		return
	var stranger := Crypto.new().generate_rsa(2048)      # (a third player, played by the guest: only its cards)
	var s_pk := stranger.save_to_string(true)
	var third := _Third.new(stranger)
	var s_id := third.id
	lobby.friends.open("rooms")
	await at.wait(0.6)
	var page := lobby.dialogs.modal
	var looked := page != null and page.find_child("RoomsEmpty", true, false) != null and page.find_child("RoomsEmptyCreate", true, false) == null
	await at.wait(float(RoomList.LOOK_MS) / 1000.0 + 0.6)     # (LOOKING FOR ROOMS while the relay's kept cards may still come)
	page = lobby.dialogs.modal
	if not looked or page == null or page.find_child("RoomsEmpty", true, false) == null or page.find_child("RoomsEmptyCreate", true, false) == null \
			or not hub.list().is_empty():
		_fail("with no room open the list should read LOOKING FOR ROOMS at first, then the empty state with CREATE ROOM (%s, %d listed)" % [
			"looked" if looked else "no LOOKING", hub.list().size()])
	await _tell(cloud, other, "list open")
	# 2. LIVE: the new room's row, while the page stays open
	var row: Array = [null]
	if not await _until(func() -> bool:
			row[0] = lobby.dialogs.modal.find_child("PublicRoom_" + PUB_CODE, true, false) if lobby.dialogs.modal else null
			return row[0] != null, 30.0):
		_fail("the public room never showed on the CUSTOM ROOM list")
		return
	var e := hub.by_code(PUB_CODE)
	var late := Time.get_unix_time_from_system() - float(int(e.get("ts", 0)))
	at.log_line("public room card: %s, on the list %.1f s after its card's time" % [str(e), late])
	if late > 3.0:
		_fail("the new room took %.1f s to show on the open list (about 2 s at most)" % late)
	if String(e.get("name", "")) != "OPEN DOORS" or String(e.get("id", "")) != other or bool(e.get("pw", true)) or int(e.get("total", 0)) != 4 \
			or int(e.get("filled", 0)) != 1:
		_fail("the public room's card does not say what the host opened (%s)" % str(e))
	# 2b. the relay keeps the open room's card: REFRESH (the listening from nothing) gets it again
	cloud.refresh_rooms()
	if not await _until(func() -> bool: return not hub.by_code(PUB_CODE).is_empty(), 3.0):
		_fail("REFRESH did not bring the open room back from the card the relay keeps")
	await at.wait(0.6)
	row[0] = lobby.dialogs.modal.find_child("PublicRoom_" + PUB_CODE, true, false) if lobby.dialogs.modal else null
	if row[0] == null:
		_fail("the room's row is gone after the list was refreshed")
		return
	# 3. a tap joins (no password asked); the count follows the join and the leave
	(row[0] as Button).pressed.emit()
	if not await _until(func() -> bool: return cloud.join_state == "in" and cloud.group_members().size() == 2, 20.0):
		_fail("tapping the public room did not get in (state %s, %d in its group)" % [cloud.join_state, cloud.group_members().size()])
	if not await _until(func() -> bool: return int(hub.by_code(PUB_CODE).get("filled", 0)) == 2, 2.5):
		_fail("the room's count did not follow the join within about 2 s (%s)" % str(hub.by_code(PUB_CODE)))
	await at.wait(1.0)                   # (a visit lasts a moment)
	var inside := lobby.dialogs.modal
	if inside == null or inside.find_child("RoomHead", true, false) == null or inside.find_child("RoomLeave", true, false) == null \
			or inside.find_child("RoomStart", true, false) != null or inside.find_child("SlotPanel", true, false) == null:
		_fail("a player in the room should see its page: the head, the places, LEAVE and no START")
	else:
		# 3b. another room's card (a 1.10.x host's: no "sv") while this phone sits in the room
		var leave := inside.find_child("RoomLeave", true, false) as Button
		var old_card: Dictionary = JSON.parse_string(NetRooms.card_json({"host": "OLDHAND", "name": "OLD ROOM", "size": 2, "filled": 1, "total": 4,
			"rules": "FIRST TO 4", "pw": false, "code": OLD_CODE}, s_id, s_pk, int(Time.get_unix_time_from_system()), stranger))
		old_card.erase("sv")
		if not await third.open(at):
			_fail("the third player's own login to the relay was refused")
		third.card(JSON.stringify(old_card).to_utf8_buffer())
		if not await _until(func() -> bool: return not hub.by_code(OLD_CODE).is_empty(), 5.0):
			_fail("another room's card was not heard while this phone sits in a room")
		await at.wait(0.5)
		if lobby.dialogs.modal != inside or not is_instance_valid(leave) or not leave.is_inside_tree():
			_fail("the room's page was built again because another room's card came")
		else:
			# (changed on purpose: X leaves the room's page, asked first: LEAVE THIS ROOM? OK)
			leave.pressed.emit()
			await at.wait(0.3)
			var asked := lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Button if lobby.dialogs.modal else null
			if asked == null:
				_fail("X on the room's page did not ask LEAVE THIS ROOM?")
			else:
				asked.pressed.emit()
	if not await _until(func() -> bool: return int(hub.by_code(PUB_CODE).get("filled", 0)) == 1, 2.5):
		_fail("the room's count did not follow the leave within about 2 s (%s)" % str(hub.by_code(PUB_CODE)))
	await at.wait(0.6)
	# 3c. the 1.10.x host's room: listed, not joined from here
	var old_row := lobby.dialogs.modal.find_child("PublicRoom_" + OLD_CODE, true, false) as Button if lobby.dialogs.modal else null
	if old_row == null or int(hub.by_code(OLD_CODE).get("sv", 0)) != 1:
		_fail("a 1.10.x host's room should be listed, known as an older version's (%s)" % str(hub.by_code(OLD_CODE)))
	else:
		old_row.pressed.emit()
		await at.wait(0.5)
		if cloud.join_state != "" or not lobby.friends._net_note.contains("UPDATE"):
			_fail("a tap on a 1.10.x host's room should join nothing and say its host must update (state %s, \"%s\")" % [cloud.join_state, lobby.friends._net_note])
	var quick := lobby.dialogs.modal.find_child("RoomsQuick", true, false) as Button if lobby.dialogs.modal else null
	if quick == null:
		_fail("LEAVE should lead back to the list of rooms")
	else:
		quick.pressed.emit()
	if not await _until(func() -> bool: return cloud.join_state == "in" and cloud.group_members().size() == 2, 20.0):
		_fail("QUICK JOIN did not get into the open room (state %s, %d in its group)" % [cloud.join_state, cloud.group_members().size()])
	if not await _until(func() -> bool: return int(hub.by_code(PUB_CODE).get("filled", 0)) == 2, 2.5):
		_fail("the room's count did not follow the QUICK JOIN within about 2 s (%s)" % str(hub.by_code(PUB_CODE)))
	await at.wait(1.0)
	cloud.leave_join()
	lobby.friends.open("rooms")
	if not await _until(func() -> bool: return int(hub.by_code(PUB_CODE).get("filled", 0)) == 1, 2.5):
		_fail("the room's count did not follow the second leave within about 2 s (%s)" % str(hub.by_code(PUB_CODE)))
	# 3d. the 1.10.x host closes its room the only way it can: an empty message
	third.card(PackedByteArray())
	if not await _until(func() -> bool: return hub.by_code(OLD_CODE).is_empty(), float(NetRooms.DOUBT_MS) / 1000.0 + 1.5):
		_fail("a room closed with an empty message (a 1.10.x host's) stayed on the list")
	if hub.by_code(PUB_CODE).is_empty():
		_fail("... and the open room went with it")
	third.close()
	# 3e. JOIN BY ID of a room this phone holds no card of, with no password
	hub.cards.erase(other)
	var typed := lobby.dialogs.modal.find_child("RoomsIdField", true, false) as LineEdit if lobby.dialogs.modal else null
	if typed == null:
		_fail("the list's ID field is missing")
		return
	typed.text = PUB_CODE
	(lobby.dialogs.modal.find_child("RoomsJoin", true, false) as Button).pressed.emit()
	await at.wait(0.5)
	var no_pin := lobby.dialogs.modal.find_child("RoomPinAsk", true, false) as LineEdit if lobby.dialogs.modal else null
	if no_pin == null:
		_fail("a typed ID that is not listed should ask for the password (which may stay empty)")
	else:
		(lobby.dialogs.modal.find_child("RoomPinJoin", true, false) as Button).pressed.emit()
		if not await _until(func() -> bool: return cloud.join_state == "in" and cloud.group_members().size() == 2, 20.0):
			_fail("a typed ID with no password did not get into the open room (state %s)" % cloud.join_state)
		elif String(cloud._join.get("host", "")) != other or String(cloud._grp.get("host_pk", "")) == "":
			_fail("the join by a typed ID is not tied to the host that proved itself")
		await at.wait(1.0)
		cloud.leave_join()
	lobby.friends.open("rooms")
	if not await _until(func() -> bool: return int(hub.by_code(PUB_CODE).get("filled", 0)) == 1, 4.0):
		_fail("the room's count did not follow the third leave (%s)" % str(hub.by_code(PUB_CODE)))
	# 4. the same host's next room has a password: the row changes to it, with the padlock
	var locked_shown := func() -> bool:
		var m := lobby.dialogs.modal
		return bool(hub.by_code(LOCK_CODE).get("pw", false)) and hub.by_code(PUB_CODE).is_empty() and m != null \
			and m.find_child("PublicRoom_" + LOCK_CODE, true, false) != null and m.find_child("PublicRoom_" + PUB_CODE, true, false) == null
	if not await _until(locked_shown, 30.0):
		_fail("the room with a password never replaced the first one on the list (%s)" % str(hub.list()))
		return
	var id_field := lobby.dialogs.modal.find_child("RoomsIdField", true, false) as LineEdit
	id_field.text = LOCK_CODE
	(lobby.dialogs.modal.find_child("RoomsJoin", true, false) as Button).pressed.emit()
	await at.wait(0.5)
	for attempt: Array in [["0000", "wrong"], [LOCK_PIN, "in"]]:
		var ask := lobby.dialogs.modal.find_child("RoomPinAsk", true, false) as LineEdit if lobby.dialogs.modal else null
		if ask == null:
			_fail("a room with a padlock should ask for its password (%s)" % String(attempt[1]))
			return
		ask.text = String(attempt[0])
		(lobby.dialogs.modal.find_child("RoomPinJoin", true, false) as Button).pressed.emit()
		if not await _until(func() -> bool: return cloud.join_state == String(attempt[1]), 20.0):
			_fail("password %s should end as \"%s\" (state %s)" % [String(attempt[0]), String(attempt[1]), cloud.join_state])
			return
		await at.wait(0.5)
		if String(attempt[1]) == "wrong":
			var retry := lobby.dialogs.modal.find_child("JoinRetry", true, false) as Button if lobby.dialogs.modal else null
			if retry == null:
				_fail("a wrong password should offer TRY ANOTHER PASSWORD")
				return
			retry.pressed.emit()
			await at.wait(0.5)
	# 5. the host closes the room: a notice, back on the list, the row gone
	if not await _until(func() -> bool: return cloud.join_state != "in", 20.0):
		_fail("the host's CLOSE ROOM never reached the player in the room")
	if not await _until(func() -> bool: return hub.by_code(LOCK_CODE).is_empty(), 2.5):
		_fail("the closed room stayed on the list for more than about 2 s")
	await at.wait(0.5)
	var ok := lobby.dialogs.modal.find_child("NoticeOk", true, false) as Button if lobby.dialogs.modal else null
	if ok == null:
		_fail("the player of a closed room should get a notice")
	else:
		ok.pressed.emit()
		await at.wait(0.6)
		if lobby.dialogs.modal == null or lobby.dialogs.modal.find_child("RoomsEmpty", true, false) == null:
			_fail("after the notice the player should be back on the (now empty) list of rooms")
	lobby.dialogs.close_modal()
	await at.wait(1.0)
	if not cloud._rooms_wants.is_empty():
		_fail("the room cards are still listened to with the pages closed")


## Both phones host a PUBLIC room at the same moment: each lists the other's, and both go again.
func _both_host(cloud: Cloud, host: bool) -> void:
	var hub := NetRooms.hub()
	var mine := "818181" if host else "828282"
	var theirs := "828282" if host else "818181"
	cloud.start_rooms("check")
	cloud.open_room("", {"name": "MINE"}, mine, 1, true)
	if not await _until(func() -> bool: return not hub.by_code(theirs).is_empty(), 30.0):
		_fail("the other phone's room never showed while this phone hosts its own")
	elif not hub.by_code(mine).is_empty():
		_fail("this phone's own room shows on its own list")
	await at.wait(2.0)
	cloud.close_room()
	if not await _until(func() -> bool: return hub.by_code(theirs).is_empty(), 20.0):
		_fail("the other phone's closed room stayed on the list")
	cloud.stop_rooms("check")
	await at.wait(1.0)


## A friends chat line to the other phone (again while a second has not passed).
func _tell(cloud: Cloud, other: String, text: String) -> void:
	var why := "?"
	for _i in 12:
		why = cloud.send_friend_chat(other, text)
		if why == "":
			return
		await at.wait(0.5)
	_fail("the line \"%s\" could not be sent (%s)" % [text, why])


func _heard(other: String, text: String) -> bool:
	return NetChat.messages(other).any(func(m: Array) -> bool: return not bool(m[1]) and String(m[2]) == text)


## The third player's own link to the relay (the stranger, played by the guest with a key of its
## own): it logs in as that account like any phone (Cloud.connect_packet, Cloud.relay_password) and
## publishes on its own room topic, retained as a host keeps its card there (the relay takes a card
## on "/rm/<id>" only from <id>: mayPublish).
class _Third:
	var key: CryptoKey
	var id := ""
	var ws: WebSocketPeer = null

	func _init(k: CryptoKey) -> void:
		key = k
		id = k.save_to_string(true).sha256_text().left(32)

	## Connects and logs in: true once the relay took this account (CONNACK 0) within 4 s.
	func open(waiter: Node) -> bool:
		ws = WebSocketPeer.new()
		ws.supported_protocols = PackedStringArray(["mqtt"])
		if ws.connect_to_url(Cloud.relay_url()) != OK:
			ws = null
			return false
		var sent := false
		var got := PackedByteArray()
		for _i in 40:
			ws.poll()
			var st := ws.get_ready_state()
			if st == WebSocketPeer.STATE_CLOSED:
				break
			if st == WebSocketPeer.STATE_OPEN:
				if not sent:
					ws.send(Cloud.connect_packet("lwthird", id, Cloud.relay_password(Cloud.unix_ms() + Server.server_offset, key)))
					sent = true
				while ws.get_available_packet_count() > 0:
					got.append_array(ws.get_packet())
				if got.size() >= 4:
					return got[0] == 0x20 and got[3] == 0
			await waiter.wait(0.1)
		ws = null
		return false

	## A retained message on its own room topic (an empty one takes the kept card away).
	func card(payload: PackedByteArray) -> void:
		if ws == null:
			return
		var body := Cloud._str(Cloud.ROOT + "/rm/" + id)
		body.append_array(payload)
		ws.poll()
		ws.send(Cloud._packet(0x31, body))
		ws.poll()

	func close() -> void:
		if ws == null:
			return
		ws.send(PackedByteArray([0xE0, 0x00]))      # DISCONNECT
		ws.poll()
		ws.close()
		ws = null


## The ROOM chat's lines here (mine or theirs).
func _room_lines(cloud: Cloud, mine: bool) -> Array:
	return NetChat.group_messages(String(cloud.group.get("gid", ""))).filter(func(m: Array) -> bool: return bool(m[1]) == mine)


## Sends a ROOM chat line (again while the room is still being joined or a second has not passed).
func _say(cloud: Cloud, text: String) -> void:
	var why := "?"
	for _i in 20:
		why = cloud.send_group_chat(text)
		if why == "":
			return
		await at.wait(0.5)
	_fail("the ROOM chat line could not be sent (%s)" % why)


## Waits (game time) until cond() is true or `seconds` pass; returns whether it came true.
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
	at.log_line("ROOM CHECK DONE bad=%d" % bad)
	return bad

## The other phone takes only real hits (one bullet of the round's gun at most, at most as fast
## as it fires), so the host lands real headshots until the remote player goes down.
func _shoot_down(runner: Node, match_arena: Node, shooter: Fighter, target: Fighter) -> void:
	var d: Dictionary = Weapons.DEFS[String(match_arena.call("_round_gun"))]
	var hit := float(d.damage) * float(d.head_mult) * Weapons.pen_mult(d, "head")
	for _i in 20:
		if not target.alive:
			return
		target.take_damage(hit, "head", shooter, shooter.global_position)
		await runner.wait(maxf(float(d.interval), 0.12))
