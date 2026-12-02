extends RefCounted
## Unit tests of the screens out of the match (round 8, run from tests/run_tests.gd):
## - HISTORY: a win because the opponent left keeps "left_by_them" through a save and a load; old
##   entries read as false; a loss never carries it.
## - PUBLIC rooms (NetRooms, the live list): a signed card is listed; a wrong signature, another
##   key's id, a card too old or from the future, an old card sent again, a blocked host, this
##   phone's own, malformed or over-long fields are not; one card per host (a newer one replaces
##   it, an empty message takes it away, a refreshed one that shows the same is no change); a room
##   leaves the list MAX_AGE_S after its last card; open rooms first, full ones last; the filters
##   and the count; at most MAX_CARDS kept; QUICK JOIN picks an open room without a password; this
##   phone's own card (PUBLIC rooms only, none while its match runs).
## - CREATE: a new room is PUBLIC with no password; PRIVATE starts with a made-up one; switching
##   back to PUBLIC clears it; a typed password stays.
## - WARDROBE's poses: profile lobby_pose / victory_pose are kept when known, else "" (random).

var t: Node


## A LobbyFriends whose page redraw only counts (the create form is built by hand here).
class DraftFriends extends LobbyFriends:
	var redraws := 0

	func redraw_room() -> void:
		redraws += 1


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._history_left_by_them()
	me._poses()
	me._rooms()
	me._room_again()
	me._room_draft()


func _check(ok: bool, what: String) -> void:
	t._check(ok, what)


func _history_left_by_them() -> void:
	var saved_profile := Game.profile.duplicate(true)
	var saved_result: Dictionary = Game.last_result
	var at := Game.autotest
	Game.autotest = "unit"          # nothing is written to user://
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var rival := "rival-left".sha256_text().left(32)
	Game.record_match({"won": true, "opponent_left": true, "kills": 0, "mode_id": "lonewolf", "enemy": "RIVAL",
		"score_player": 0, "score_bot": 2, "enemy_id": rival})
	Game.record_match({"won": false, "opponent_left": true, "kills": 1, "mode_id": "lonewolf", "enemy": "RIVAL",
		"score_player": 1, "score_bot": 2, "enemy_id": rival})
	Game.record_match({"won": true, "kills": 3, "mode_id": "lonewolf", "enemy": "RIVAL", "score_player": 2, "enemy_id": rival})
	var h: Array = Game.profile.history
	_check(h.size() == 3 and h[2].get("left_by_them", false) == true and not h[1].has("left_by_them")
		and not h[0].has("left_by_them") and (h[0] as Dictionary).size() == 10,
		"HISTORY: only a win because the opponent left is flagged (%s)" % str(h))
	# through the saved file's path: signed, verified, migrated, sanitised
	var raw: Dictionary = JSON.parse_string(JSON.stringify(Guard.sign_dict(Game.profile)))
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	var ok := Game._apply_saved_profile(raw)
	h = Game.profile.history
	_check(ok and h.size() == 3 and h[2].get("left_by_them", false) == true and not h[0].has("left_by_them"),
		"the OPPONENT LEFT flag survives a save and a load")
	# an old entry (1.9.1 and before) has no flag: false; a wrong value is dropped
	Game.profile.history = [{"result": "won", "mode": "lonewolf", "enemy": "OLD", "score": 0, "enemy_score": 2},
		{"result": "won", "mode": "lonewolf", "enemy": "ODD", "left_by_them": "yes"}]
	Game._sanitize_profile()
	h = Game.profile.history
	_check(h.size() == 2 and h[0].get("left_by_them", false) == false and not h[1].has("left_by_them"),
		"old HISTORY entries read as not left; a wrong flag is dropped")
	Game.profile = saved_profile
	Game.last_result = saved_result
	Game.autotest = at


func _poses() -> void:
	var saved_profile := Game.profile.duplicate(true)
	_check(Game.DEFAULT_PROFILE.lobby_pose == "" and Game.DEFAULT_PROFILE.victory_pose == "", "no pose chosen by default (random)")
	Game.profile.lobby_pose = "lobby_hip"
	Game.profile.victory_pose = "victory"
	Game._sanitize_profile()
	_check(Game.profile.lobby_pose == "lobby_hip" and Game.profile.victory_pose == "victory", "known poses are kept")
	for bad: Variant in ["dance", 42, null, ["lobby_hip"], "victory_pose "]:
		Game.profile.lobby_pose = bad
		Game.profile.victory_pose = bad
		Game._sanitize_profile()
		_check(Game.profile.lobby_pose == "" and Game.profile.victory_pose == "", "an unknown pose reads as random (%s)" % str(bad))
	Game.profile.lobby_pose = "victory"         # a victory clip is not a lobby pose
	Game._sanitize_profile()
	_check(Game.profile.lobby_pose == "", "a victory clip is no lobby pose")
	for clip: String in Game.LOBBY_POSES:
		_check(clip == "" or CharacterModel.LOBBY_GESTURES.has(clip), "lobby pose %s is a lobby gesture" % clip)
	Game.profile = saved_profile


func _room_card(key: CryptoKey, f: Dictionary, ts: int, id_override := "") -> PackedByteArray:
	var pk := key.save_to_string(true)
	var id := id_override if id_override != "" else pk.sha256_text().left(32)
	return NetRooms.card_json(f, id, pk, ts, key).to_utf8_buffer()


func _rooms() -> void:
	var saved_blocked: Variant = Game.profile.blocked.duplicate(true)
	var key := Crypto.new().generate_rsa(2048)       # (Cloud.verify_signed takes 2048-bit keys, as the phones make)
	var other := Crypto.new().generate_rsa(2048)
	var id := key.save_to_string(true).sha256_text().left(32)
	var oid := other.save_to_string(true).sha256_text().left(32)
	var now := int(Time.get_unix_time_from_system())
	var tk := 5000000                                # this phone's tick clock (ms), moved by hand below
	var age := NetRooms.MAX_AGE_S
	var f := {"host": "HOSTY", "name": "FRIDAY FIGHTS", "size": 2, "filled": 1, "total": 4, "rules": "FIRST TO 4 - HP 200",
		"pw": false, "code": "123456"}
	var r := NetRooms.new()
	_check(r.take(id, _room_card(key, f, now), now, "", true, tk) and r.list(tk).size() == 1 and String(r.list(tk)[0].name) == "FRIDAY FIGHTS"
		and int(r.list(tk)[0].total) == 4, "a signed public room card is listed")
	# one per host: a newer card replaces it, an older one does not, an empty message removes it
	var f2 := f.duplicate()
	f2.filled = 3
	_check(r.take(id, _room_card(key, f2, now + 1), now + 1, "", false, tk) and r.cards.size() == 1 and int(r.cards[id].filled) == 3, "a newer card replaces the host's card")
	_check(not r.take(id, _room_card(key, f, now - 5), now + 1, "", false, tk) and int(r.cards[id].filled) == 3, "an older card does not")
	# LIVE: the count follows a second change within the same second (an older version's host stamps both alike)
	var f3 := f.duplicate()
	f3.filled = 4
	_check(r.take(id, _room_card(key, f3, now + 1), now + 1, "", false, tk) and int(r.cards[id].filled) == 4,
		"a card of the same second that shows another count replaces it when its host sent it just now")
	_check(not r.take(id, _room_card(key, f3, now + 1), now + 1, "", false, tk), "the same card again changes nothing")
	_check(not r.take(id, _room_card(key, f2, now + 1), now + 1, "", true, tk) and int(r.cards[id].filled) == 4, "the relay's kept card of the same second does not replace it")
	_check(not r.take(id, _room_card(key, f3, now + 20), now + 20, "", false, tk + 20000) and int(r.cards[id].seen) == tk + 20000,
		"a refreshed card that shows the same is no change to draw, and keeps the room listed")
	_check(r.take(id, PackedByteArray(), now + 20) and r.cards.is_empty(), "an empty message takes the card away")
	_check(not r.take(id, PackedByteArray(), now + 20), "an empty message for no card changes nothing")
	_check(not r.take(id, _room_card(key, f3, now + 20), now + 21, "", false, tk + 21000) and r.cards.is_empty(),
		"the card its host took back, sent again by anyone, lists nothing")
	_check(r.take(id, _room_card(key, f, now + 22), now + 22, "", false, tk + 22000) and r.list(tk + 22000).size() == 1, "the host's next card lists the room again")
	r.reset()
	_check(r.cards.is_empty() and r.list(tk).is_empty(), "the list starts from nothing when the listening starts again")
	# the signature, the key and the topic must agree
	var bad_sig: Dictionary = JSON.parse_string(_room_card(key, f, now).get_string_from_utf8())
	bad_sig.name = "CHANGED"
	_check(NetRooms.check(JSON.stringify(bad_sig).to_utf8_buffer(), id, now).is_empty(), "a changed field breaks the signature")
	_check(not r.take(id, JSON.stringify(bad_sig).to_utf8_buffer(), now, "", false, tk) and r.cards.is_empty(), "... and lists nothing")
	_check(NetRooms.check(_room_card(other, f, now, id), id, now).is_empty(), "a card for another key's id is refused")
	_check(NetRooms.check(_room_card(key, f, now), oid, now).is_empty(), "a card on another host's topic is refused")
	_check(NetRooms.check(_room_card(key, f, now), id, now, id).is_empty(), "this phone's own card is not listed")
	# the time: a signed card is believed only for a while (MAX_AGE_S was 120 and CARD_EVERY_S 30 before the live list)
	_check(NetRooms.check(_room_card(key, f, now - age - 1), id, now).is_empty(), "a card older than MAX_AGE_S is dropped")
	_check(NetRooms.check(_room_card(key, f, now + 600), id, now).is_empty(), "a card from the future is dropped")
	_check(not r.take(id, _room_card(key, f, now - age - 1), now, "", true, tk) and r.cards.is_empty(),
		"the relay's kept card older than MAX_AGE_S is a dead room's: not listed")
	_check(not r.take(id, _room_card(key, f, now - NetRooms.LIVE_AGE_S - 1), now, "", false, tk) and r.cards.is_empty(), "an old card sent again lists nothing")
	_check(not r.take(id, _room_card(key, f, now + 600), now, "", false, tk) and r.cards.is_empty(), "a card from the future lists nothing")
	_check(r.take(id, _room_card(key, f, now - 100), now, "", false, tk) and r.list(tk + (age - 1) * 1000).size() == 1,
		"a card its host sends now is listed though that host's clock is 100 s slow")
	r.reset()
	r.take(id, _room_card(key, f, now - 50), now, "", true, tk)
	_check(r.list(tk + (age - 51) * 1000).size() == 1 and r.list(tk + (age - 49) * 1000).is_empty(),
		"a kept card 50 s old leaves the list once no card came for MAX_AGE_S (a host whose app died)")
	r.take(id, _room_card(key, f, now), now, "", false, tk)
	_check(r.list(tk + age * 1000).size() == 1 and r.list(tk + age * 1000 + 1).is_empty(), "a room leaves the list MAX_AGE_S after its last card was heard")
	_check(NetRooms.CARD_EVERY_S * 3.0 <= float(age) and 30.0 * 2.0 <= float(age), "MAX_AGE_S outlasts three cards of this version and two of the last one")
	# blocked hosts never show
	Game.profile.blocked = [{"id": id, "name": "HOSTY", "t": now}]
	_check(NetRooms.check(_room_card(key, f, now), id, now).is_empty(), "a blocked host's card is refused")
	r.cards[id] = {"id": id, "ts": now, "seen": tk, "first": 1, "size": 1, "filled": 1, "total": 2, "pw": false, "code": "123456"}
	_check(r.list(tk).is_empty() and int(r.count(tk).rooms) == 0, "a host blocked later leaves the list (and the count)")
	Game.profile.blocked = saved_blocked
	r.cards.clear()
	# malformed and over-long fields
	for m: Array in [["size", 3], ["total", 6], ["filled", 0], ["filled", 9], ["code", "12345"], ["code", "12a456"], ["pw", "no"],
			["name", "X".repeat(RoomRules.NAME_MAX + 1)], ["host", "H".repeat(NetRooms.FIELD_MAX + 1)], ["rules", "a|b"],
			["rules", "R".repeat(NetRooms.FIELD_MAX + 1)]]:
		var g := f.duplicate()
		g[m[0]] = m[1]
		var raw := _room_card(key, g, now)
		_check(NetRooms.check(raw, id, now).is_empty(), "a card with %s = %s is refused" % [m[0], str(m[1])])
	var big := PackedByteArray()
	big.resize(Cloud.MAX_MESSAGE + 1)
	_check(NetRooms.check(big, id, now).is_empty() and NetRooms.check("[1,2]".to_utf8_buffer(), id, now).is_empty(), "junk is refused")
	# the order: rooms with a free place first (the one that came last on top), full ones last; the filters; the count
	var mk := func(n: int, size: int, filled: int, pw: bool) -> void:
		r.cards["h%d" % n] = {"id": "h%d" % n, "ts": now, "seen": tk, "first": n, "name": "R%d" % n, "host": "H", "rules": "", "size": size,
			"filled": filled, "total": 2 * size, "pw": pw, "code": "%06d" % n}
	mk.call(1, 1, 1, false)
	mk.call(2, 2, 4, false)          # full
	mk.call(3, 4, 7, true)
	mk.call(4, 2, 1, false)
	var codes := func(l: Array) -> Array: return l.map(func(e: Dictionary) -> String: return String(e.code))
	_check(codes.call(r.list(tk)) == ["000004", "000003", "000001", "000002"], "the list: open rooms first, the newest on top, a full room last (%s)" % str(codes.call(r.list(tk))))
	_check(codes.call(r.list(tk, 2)) == ["000004", "000002"] and codes.call(r.list(tk, 2, true)) == ["000004"] and r.list(tk, 4, true).size() == 1,
		"the team-size tab and OPEN ONLY narrow the list")
	_check(r.count(tk) == {"rooms": 4, "open": 3}, "the count: 4 rooms, 3 with a free place (%s)" % str(r.count(tk)))
	_check(String(r.quick_pick(tk).get("code", "")) == "000001" and String(r.quick_pick(tk, 2).get("code", "")) == "000004" and r.quick_pick(tk, 4).is_empty(),
		"QUICK JOIN: a room with a free place and no password, the one nearest to full first; the tab's size only")
	_check(NetRooms.shown(r.cards["h1"]) != NetRooms.shown(r.cards["h4"]) and not "ts" in NetRooms.shown(r.cards["h1"]), "a row is its visible fields")
	r.cards.clear()
	# the list keeps MAX_CARDS at most (the card heard longest ago goes)
	for i in NetRooms.MAX_CARDS + 5:
		r.cards["h%03d" % i] = {"id": "h%03d" % i, "ts": now - 60 + i % 50, "seen": tk - 60000 + i * 10, "first": i, "size": 1, "filled": 2, "total": 2,
			"pw": false, "code": "%06d" % i}
	r.take(id, _room_card(key, f, now), now, "", false, tk)
	_check(r.cards.size() == NetRooms.MAX_CARDS and r.cards.has(id) and not r.cards.has("h000") and r.cards.has("h%03d" % (NetRooms.MAX_CARDS + 4)),
		"at most %d room cards are kept" % NetRooms.MAX_CARDS)
	_check(String(r.quick_pick(tk).get("code", "")) == "123456", "QUICK JOIN: the room with a free place among full ones")
	var locked := f.duplicate()
	locked.pw = true
	r.take(id, _room_card(key, locked, now + 1), now + 1, "", false, tk)
	_check(r.quick_pick(tk).is_empty() and bool(r.by_code("123456", tk).pw), "QUICK JOIN skips a room with a password")
	# what this phone lists of its own room: PUBLIC rooms only, and not while its match runs
	var host := Cloud.new()
	host._use_key(Crypto.new().generate_rsa(1024))
	host.open_room("", {"name": "MINE"}, "654321", 2)
	_check(NetRooms.my_fields(host).is_empty(), "a room opened as private has no card")
	host.open_room("2468", {"name": "MINE"}, "654321", 2, true)
	var mine := NetRooms.my_fields(host)
	_check(String(mine.get("code", "")) == "654321" and bool(mine.get("pw", false)) and int(mine.get("filled", 0)) == 1 and int(mine.get("total", 0)) == 4
		and String(mine.get("name", "")) == "MINE" and not mine.has("pin"), "a PUBLIC room's card: its ID, name, 1 / 4 and that it has a password (never the password)")
	host.in_session = true
	_check(NetRooms.my_fields(host).is_empty(), "a room whose match runs has no card (nobody can join it now)")
	host.in_session = false
	host.close_room()
	_check(not host.room_public and NetRooms.my_fields(host).is_empty(), "a closed room has no card")
	host.free()


## After a room's match: the host's room opens again as it was, a player asks to be let in again.
func _room_again() -> void:
	var host := Cloud.new()
	host._use_key(Crypto.new().generate_rsa(1024))
	var code := host.open_room("2468", {"name": "MINE", "hp": 100}, "654321", 2, true)
	_check((host._roster_msg() as Dictionary).has("ra"), "a room's roster says its host opens the room again after the match")
	host.room_keep()
	host.close_room()
	_check(host.room_code == "" and not host.in_room() and bool(host.room_again.get("host", false)), "a room's match starts: the room closes and is remembered")
	_check(host.room_resume() and host.room_code == code and host.room_pin == "2468" and host.room_public and host.in_room()
		and int(host.group.size) == 2 and int(host.room_rules.hp) == 100 and String(host.room_rules.name) == "MINE" and host.room_again.is_empty(),
		"back from the match the host's room is open again: same ID, password, rules, size, still PUBLIC")
	host.close_room()
	_check(not host.room_resume() and host.room_code == "", "a room is brought back once only")
	host.room_keep()
	_check(host.room_again.is_empty() and not host.room_resume(), "a match that no room started brings no room back")
	var guest := Cloud.new()
	guest._use_key(Crypto.new().generate_rsa(1024))
	guest.join_room(code, "2468")
	guest.join_state = "in"
	guest._host_reopens = true
	guest.room_keep()
	guest.leave_join()
	_check(guest.join_state == "" and guest.room_again.get("host", true) == false, "a player's room is remembered when its match starts")
	_check(guest.room_resume() and guest.join_state == "asking" and guest.joining_code() == code and guest.room_waiting_host(),
		"back from the match a player asks to be let into the same room again")
	var t0 := Time.get_ticks_msec()
	guest._tick_room(0.1, t0 + Cloud.JOIN_TIMEOUT_MS + 2000)
	_check(guest.join_state == "asking", "... and still waits for its host after the 15 s of a first join")
	guest._tick_room(0.1, t0 + Cloud.REJOIN_TIMEOUT_MS + 2000)
	_check(guest.join_state == "none" and not guest.room_waiting_host(), "... until REJOIN_TIMEOUT_MS: NO ROOM FOUND")
	guest.leave_join()
	# a host of an older version does not open its room again: its players are not sent to wait
	guest.join_room(code, "2468")
	guest.join_state = "in"
	guest.room_keep()
	_check(guest.room_again.is_empty(), "a player of an older host's room is not sent back to wait for it")
	# the host's "room closed" overtook this phone's own match start: the room is remembered all the same
	guest._host_reopens = true
	guest._room_gone("ROOM %s WAS CLOSED")
	guest.room_notice = ""
	guest.room_keep()
	_check(String(guest.room_again.get("code", "")) == code, "a room that closed a moment before this phone's match start is remembered too")
	guest.room_again = {}
	guest.join_room(code, "2468")
	guest.join_state = "in"
	guest._host_reopens = true
	guest._room_gone("THE HOST REMOVED YOU FROM ROOM %s")
	guest.room_notice = ""
	guest.room_keep()
	_check(guest.room_again.is_empty(), "a kicked player is not sent back to the room")
	guest.join_room(code, "2468")
	_check(not guest.room_waiting_host(), "a first join is not a wait for the host")
	host.free()
	guest.free()


func _room_draft() -> void:
	var saved_cloud := Game.cloud
	var cl := Cloud.new()
	Game.cloud = cl
	var lf := DraftFriends.new(null)
	var d: Dictionary = lf.room_draft
	var v := VBoxContainer.new()
	lf._build_room_tab(v)
	_check(bool(d.public) and String(d.pin) == "" and (v.find_child("RoomPin", true, false) as LineEdit).placeholder_text == "OPTIONAL"
		and (v.find_child("RoomTypeLine", true, false) as Label).text.contains("EVERY PLAYER ONLINE"),
		"a new room is PUBLIC, says who sees it, and has no password (OPTIONAL)")
	(v.find_child("RoomPublic_no", true, false) as Button).pressed.emit()
	v.free()
	v = VBoxContainer.new()
	lf._build_room_tab(v)
	var auto_pin := String(d.pin)
	_check(not bool(d.public) and auto_pin.length() == 4 and bool(d.pin_auto) and lf.redraws == 1
		and not (v.find_child("RoomTypeLine", true, false) as Label).text.contains("EVERY PLAYER ONLINE"),
		"a PRIVATE room starts with a made-up password (%s)" % auto_pin)
	(v.find_child("RoomPublic_yes", true, false) as Button).pressed.emit()
	_check(bool(d.public) and String(d.pin) == "" and lf.redraws == 2, "switching back to PUBLIC clears the made-up password")
	v.free()
	v = VBoxContainer.new()
	lf._build_room_tab(v)
	(v.find_child("RoomPin", true, false) as LineEdit).text_changed.emit("2468")
	(v.find_child("RoomPublic_no", true, false) as Button).pressed.emit()
	(v.find_child("RoomPublic_yes", true, false) as Button).pressed.emit()
	_check(String(d.pin) == "2468" and not bool(d.pin_auto), "a password the player typed stays when the room type is switched")
	v.free()
	lf.lan = null
	Game.cloud = saved_cloud
	cl.free()
