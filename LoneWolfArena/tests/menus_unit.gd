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
## - WARDROBE's poses: profile lobby_pose / victory_pose are kept when known, else "" (the game's own:
##   STAND TALL in the lobby, Game.lobby_pose_clip; "random" the random gestures).

var t: Node


## A LobbyFriends whose page redraw only counts (the create form is built by hand here).
class DraftFriends extends LobbyFriends:
	var redraws := 0
	var opened := ""

	func redraw_room() -> void:
		redraws += 1

	func open(kind := "online", back := false, _refresh := true) -> void:
		opened = kind + (" (back)" if back else "")


## A Cloud "on line" that keeps what it would say ([topic, message]) and the topics it leaves,
## instead of sending anything.
class SpyCloud extends Cloud:
	var said: Array = []
	var left: Array = []

	func _publish_json(topic: String, d: Dictionary) -> void:
		said.append([topic, d.duplicate(true)])

	func _unsubscribe(topic: String) -> void:
		left.append(topic)

	func _send_packet(_p: PackedByteArray) -> void:
		pass


## A Cloud that keeps what it publishes ([topic, payload, retain]).
class PubSpy extends Cloud:
	var sent: Array = []

	func _publish(topic: String, payload: PackedByteArray, retain := false) -> void:
		sent.append([topic, payload, retain])


## A Cloud whose START sends nothing: SOLO's 1 vs 1 goes when a player joined, DUO / SQUAD's launch
## is only counted (RoomPage.status against Cloud.room_start).
class StartSpy extends Cloud:
	var launched := 0

	func start_room_match() -> bool:
		return not room_guest.is_empty()

	func _group_launch(_size: int) -> void:
		launched += 1

	func _publish_json(_topic: String, _d: Dictionary) -> void:
		pass

	func _send_packet(_p: PackedByteArray) -> void:
		pass


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._history_left_by_them()
	me._poses()
	me._rooms()
	me._rooms_guard()
	me._room_signed()
	me._room_replay_window()
	me._room_player_signed()
	me._room_again()
	me._room_held()
	me._room_card_relay_back()
	me._room_looks()
	me._room_page()
	me._room_chat_live()
	me._room_card_ext()
	me._room_draft()
	me._room_tap_host()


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
	# (changed on purpose in 1.14: the lobby's "" is the game's own pose, STAND TALL; RANDOM is "random")
	_check(Game.DEFAULT_PROFILE.lobby_pose == "" and Game.DEFAULT_PROFILE.victory_pose == "",
		"no pose chosen by default: the game's own")
	_check(Game.lobby_pose_clip("") == CharacterModel.STANCE and Game.lobby_pose_clip("random") == ""
		and Game.lobby_pose_clip("lobby_hip") == "lobby_hip", "the lobby's own pose is STAND TALL, RANDOM the random gestures")
	for v: String in ["", "random", "lobby_hip", "lobby_look"]:
		Game.profile.lobby_pose = v
		Game.profile.victory_pose = "victory"
		Game._sanitize_profile()
		_check(Game.profile.lobby_pose == v and Game.profile.victory_pose == "victory", "known poses are kept (%s)" % v)
	for bad: Variant in ["dance", 42, null, ["lobby_hip"], "victory_pose ", CharacterModel.STANCE]:
		Game.profile.lobby_pose = bad
		Game.profile.victory_pose = bad
		Game._sanitize_profile()
		_check(Game.profile.lobby_pose == "" and Game.profile.victory_pose == "", "an unknown pose reads as the game's own (%s)" % str(bad))
	Game.profile.lobby_pose = "victory"         # a victory clip is not a lobby pose
	Game._sanitize_profile()
	_check(Game.profile.lobby_pose == "", "a victory clip is no lobby pose")
	for clip: String in Game.LOBBY_POSES:
		_check(clip in ["", "random"] or CharacterModel.LOBBY_GESTURES.has(clip), "lobby pose %s is a lobby gesture" % clip)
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
	var t20 := tk + 20000
	var c20 := _room_card(key, f3, now + 20)
	_check(not r.take(id, c20, now + 20, "", false, t20) and int(r.cards[id].seen) == t20,
		"a refreshed card that shows the same is no change to draw, and keeps the room listed")
	# An empty message proves nothing (anyone on the relay can send one on any host's topic): it no
	# longer takes a room away at once (1.10.x: it did). The room goes DOUBT_MS later unless its host
	# says its card again; only the host's signed closing card takes it away at once.
	_check(not r.take(id, PackedByteArray(), now + 20, "", false, t20) and r.cards.size() == 1, "an empty message alone takes no room away at once")
	_check(not r.take(id, c20, now + 20, "", false, t20 + 500) and r.list(t20 + NetRooms.DOUBT_MS + 1).size() == 1,
		"the host's same card again (it heard its topic cleared) keeps the room listed")
	r.take(id, PackedByteArray(), now + 21, "", false, t20 + 1000)
	_check(r.list(t20 + 1000 + NetRooms.DOUBT_MS - 1).size() == 1 and r.list(t20 + 1000 + NetRooms.DOUBT_MS).is_empty(),
		"an empty message its host does not answer takes the room away DOUBT_MS later (a closed room of a 1.10.x host)")
	_check(not r.take(id, PackedByteArray(), now + 24, "", false, t20 + 4000) and r.cards.is_empty(), "an empty message for no card changes nothing")
	_check(not r.take(id, c20, now + 24, "", false, t20 + 4000) and r.cards.is_empty(), "the card of a room that went, sent again by anyone, lists nothing")
	_check(r.take(id, _room_card(key, f, now + 25), now + 25, "", false, t20 + 5000) and r.list(t20 + 5000).size() == 1, "the host's next card lists the room again")
	var pem := key.save_to_string(true)
	_check(not r.take(id, NetRooms.gone_json(id, pem, "123456", now + 26, other).to_utf8_buffer(), now + 26, "", false, t20 + 6000) and r.cards.size() == 1,
		"a closing card signed with another key takes nothing away")
	_check(r.take(id, NetRooms.gone_json(id, pem, "123456", now + 26, key).to_utf8_buffer(), now + 26, "", false, t20 + 6000) and r.cards.is_empty(),
		"the host's signed closing card takes the room away at once")
	_check(not r.take(id, _room_card(key, f, now + 25), now + 26, "", false, t20 + 6500) and r.cards.is_empty(), "the card from before the closing card lists nothing")
	_check(r.take(id, _room_card(key, f, now + 27), now + 27, "", false, t20 + 7000) and r.list(t20 + 7000).size() == 1, "a card after the closing card lists the room again")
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
	# The order: rooms with a free place first, full ones last; among those in the order they CAME
	# (changed on purpose: the newest used to go on top, which moved every row under a finger each
	# time a room opened; now a new room goes under the listed ones). The filters; the count.
	var mk := func(n: int, size: int, filled: int, pw: bool) -> void:
		r.cards["h%d" % n] = {"id": "h%d" % n, "ts": now, "seen": tk, "first": n, "name": "R%d" % n, "host": "H", "rules": "", "size": size,
			"filled": filled, "total": 2 * size, "pw": pw, "code": "%06d" % n, "sv": NetRooms.SIGNS, "rank": 2}
	mk.call(1, 1, 1, false)
	mk.call(2, 2, 4, false)          # full
	mk.call(3, 4, 7, true)
	mk.call(4, 2, 1, false)
	var codes := func(l: Array) -> Array: return l.map(func(e: Dictionary) -> String: return String(e.code))
	_check(codes.call(r.list(tk)) == ["000001", "000003", "000004", "000002"], "the list: open rooms first in the order they came, a full room last (%s)" % str(codes.call(r.list(tk))))
	_check(codes.call(r.list(tk, 2)) == ["000004", "000002"] and codes.call(r.list(tk, 2, true)) == ["000004"] and r.list(tk, 4, true).size() == 1,
		"the team-size tab and OPEN ONLY narrow the list")
	_check(r.count(tk) == {"rooms": 4, "open": 3}, "the count: 4 rooms, 3 with a free place (%s)" % str(r.count(tk)))
	# QUICK JOIN (changed on purpose: it took the room nearest to full, which a made-up room could
	# always be): one by chance among the rooms with a free place and no password.
	_check(String(r.quick_pick(tk, 0, 0).get("code", "")) == "000001" and String(r.quick_pick(tk, 0, 1).get("code", "")) == "000004"
		and String(r.quick_pick(tk, 2, 7).get("code", "")) == "000004" and r.quick_pick(tk, 4).is_empty(),
		"QUICK JOIN: one by chance among the rooms with a free place and no password; the tab's size only")
	r.cards["h4"].rank = 1           # (its host is a player seen in the lobby)
	_check(codes.call(r.list(tk)) == ["000004", "000001", "000003", "000002"] and String(r.quick_pick(tk, 0, 0).get("code", "")) == "000004"
		and String(r.quick_pick(tk, 0, 1).get("code", "")) == "000004", "a room of a host this phone knows is listed first, and QUICK JOIN takes it")
	r.cards["h4"].sv = 1             # (a 1.10.x host: it cannot prove its answers)
	_check(String(r.quick_pick(tk, 0, 0).get("code", "")) == "000001" and r.quick_pick(tk, 2, 0).is_empty() and r.list(tk).size() == 4,
		"a room of a host on an older version stays listed, QUICK JOIN never takes it")
	_check(NetRooms.shown(r.cards["h1"]) != NetRooms.shown(r.cards["h4"]) and not "ts" in NetRooms.shown(r.cards["h1"]), "a row is its visible fields")
	r.cards.clear()
	# The list keeps MAX_CARDS at most. Changed on purpose: a full list used to drop the card heard
	# longest ago for any new one (made-up rooms pushed real ones out); now it takes no room of a host
	# this phone does not know, and a friend's room takes the place of the unknown one that came last.
	var saved_friends: Dictionary = (Game.profile.friends as Dictionary).duplicate(true)
	(Game.profile.friends as Dictionary).erase(id)
	for i in NetRooms.MAX_CARDS:
		r.cards["h%03d" % i] = {"id": "h%03d" % i, "ts": now - 60 + i % 50, "seen": tk - 60000 + i * 10, "first": i + 1, "size": 1, "filled": 2, "total": 2,
			"pw": false, "code": "%06d" % i, "sv": NetRooms.SIGNS, "rank": 2}
	_check(r._make_place(2) == false and not r.take(id, _room_card(key, f, now + 30), now + 30, "", false, tk) and r.cards.size() == NetRooms.MAX_CARDS
		and not r.cards.has(id), "a full list (%d rooms) takes no room of a host this phone does not know" % NetRooms.MAX_CARDS)
	Game.profile.friends[id] = {"name": "HOSTY"}
	_check(r.take(id, _room_card(key, f, now + 30), now + 30, "", false, tk) and r.cards.size() == NetRooms.MAX_CARDS and r.cards.has(id)
		and not r.cards.has("h%03d" % (NetRooms.MAX_CARDS - 1)) and r.cards.has("h000") and int(r.cards[id].rank) == 0,
		"a friend's room takes the place of the unknown room that came last")
	Game.profile.friends = saved_friends
	_check(String(r.quick_pick(tk).get("code", "")) == "123456", "QUICK JOIN: the room with a free place among full ones")
	var locked := f.duplicate()
	locked.pw = true
	r.take(id, _room_card(key, locked, now + 31), now + 31, "", false, tk)
	_check(r.quick_pick(tk).is_empty() and bool(r.by_code("123456", tk).get("pw", false)), "QUICK JOIN skips a room with a password")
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


## The room list against what anyone on the relay can send: the queue and its budget, the same card
## again, a wrong clock, a 1.10.x card, room names.
func _rooms_guard() -> void:
	var now := int(Time.get_unix_time_from_system())
	var tk := 9000000
	var f := {"host": "HOSTY", "name": "FRIDAY FIGHTS", "size": 2, "filled": 1, "total": 4, "rules": "FIRST TO 4", "pw": false, "code": "123456"}
	var keys: Array[CryptoKey] = []
	var ids: Array[String] = []
	for i in 3:
		keys.append(Crypto.new().generate_rsa(2048))
		ids.append(keys[i].save_to_string(true).sha256_text().left(32))
	# the queue: nothing is checked when a message comes; a frame checks CHECKS_PER_FRAME at most, a host once in HOST_GAP_MS
	var r := NetRooms.new()
	var junk := "{\"t\":\"room\",\"ts\":%d}" % now
	for i in 50:
		r.offer("f%031d" % i, junk.to_utf8_buffer(), false, tk)
	r.offer(ids[0], _room_card(keys[0], f, now), false, tk)
	_check(r.cards.is_empty() and r._queue.size() == 51, "a flood of room cards only waits in a queue (nothing is checked as it comes)")
	r.pump(now, "", tk)
	# (changed on purpose, review of 1.11.0: a message that fails its check no longer uses up its host's turn)
	_check(r._queue.size() == 51 - NetRooms.CHECKS_PER_FRAME and r._checked.is_empty(),
		"a frame checks %d waiting cards at most (%d left), junk uses up no host's turn" % [NetRooms.CHECKS_PER_FRAME, r._queue.size()])
	var frames := 1
	while not r._queue.is_empty() and frames < 100:
		r.pump(now, "", tk + frames * 16)
		frames += 1
	_check(r.cards.size() == 1 and r.cards.has(ids[0]) and frames <= 14, "the real room behind the flood is listed %d frames later" % frames)
	var f2 := f.duplicate()
	for i in 20:
		f2.filled = 1 + i % 4
		r.offer(ids[0], _room_card(keys[0], f2, now + 1 + i), false, tk + 300)      # (one host, many cards: only its newest waits)
	_check(r._queue.size() == 1, "one host's cards wait as one, the newest")
	r.pump(now + 20, "", tk + 300)
	_check(r._queue.size() == 1 and int(r.cards[ids[0]].filled) == 1, "a host is checked once in HOST_GAP_MS (its newest card waits)")
	_check(r.pump(now + 20, "", tk + 300 + NetRooms.HOST_GAP_MS) and int(r.cards[ids[0]].filled) == 4 and r._queue.is_empty(), "... and then its newest card counts")
	# Review of 1.11.0: other bytes on a host's topic (here another host's card) fail their check and use up
	# no turn of that host: its real card that comes next is checked in the next frame
	r.reset()
	r.offer(ids[0], _room_card(keys[1], f, now), false, tk)
	r.pump(now, "", tk)
	r.offer(ids[0], _room_card(keys[0], f, now), false, tk + 16)
	_check(r.pump(now, "", tk + 16) and r.cards.has(ids[0]), "junk on a host's topic does not hold its real card back for HOST_GAP_MS")
	# ... and the host: anything but its own card on its topic (not only an empty message) is someone
	# covering it (new openers would get no row): its card is said again
	var hub0 := NetRooms.hub()
	var own := Cloud.new()
	own._use_key(keys[0])
	own._room_card_body = _room_card(keys[0], f, now)
	hub0.hosting = "123456"
	hub0._sent_sig = "sent"
	hub0._resend_at = 0
	hub0._resent_ms = -100000
	own._on_room_card(own.my_id, own._room_card_body, false)
	_check(hub0._resend_at == 0, "the host hears its own card back: nothing to do")
	own._on_room_card(own.my_id, _room_card(keys[0], f, now - 30), false)
	_check(hub0._resend_at != 0, "an older card of its own (or any other bytes) on the host's topic: its card is said again")
	hub0.hosting = ""
	hub0._sent_sig = ""
	hub0._resend_at = 0
	own.free()
	# an empty message that overtakes the card's check starts the doubt with it; the queue's order is kept
	r.reset()
	r.offer(ids[1], _room_card(keys[1], f, now), true, tk)
	r.offer(ids[1], PackedByteArray(), false, tk + 10)
	r.pump(now, "", tk + 20)
	_check(r.list(tk + 10 + NetRooms.DOUBT_MS - 1).size() == 1 and r.list(tk + 10 + NetRooms.DOUBT_MS).is_empty(),
		"an empty message that came while the card waited takes the room away DOUBT_MS after it")
	# a card of a 1.10.x host (no "sv"): the same signed text, listed, marked as an older version's
	var old: Dictionary = JSON.parse_string(_room_card(keys[2], f, now).get_string_from_utf8())
	_check(int(old.v) == 1 and int(old.sv) == NetRooms.SIGNS, "this version's card is a v 1 card that says it signs (sv %d)" % NetRooms.SIGNS)
	_check(NetRooms.card_text({"id": "i", "name": "N", "host": "H", "size": 2, "filled": 1, "total": 4, "rules": "R", "pw": true, "code": "123456", "ts": 7})
		== "room|i|N|H|2|1|4|R|1|123456|7", "the signed text of a card is 1.10's: a 1.10.x phone checks this version's cards with it")
	old.erase("sv")
	var e := NetRooms.check(JSON.stringify(old).to_utf8_buffer(), ids[2], now)
	_check(not e.is_empty() and int(e.sv) == 1 and int(NetRooms.check(_room_card(keys[2], f, now), ids[2], now).sv) == NetRooms.SIGNS,
		"a 1.10.x host's card (no sv) is listed as before, known as an older version's")
	# a wrong clock on THIS phone: one card that is off stays hidden and is counted; two hosts off alike teach the clock
	r.reset()
	var ahead := now + 3 * 3600
	_check(not r.take(ids[0], _room_card(keys[0], f, ahead), now, "", false, tk) and r.cards.is_empty() and r.hidden_for_time(tk) == 1 and r.skew == 0,
		"a room whose time is 3 h off this phone's clock is not listed, the page can say one is hidden")
	_check(r.take(ids[1], _room_card(keys[1], f, ahead + 4), now, "", false, tk) and r.cards.size() == 2 and absi(r.skew - 3 * 3600) <= 4
		and r.hidden_for_time(tk) == 0, "two hosts off alike: this phone's clock is the wrong one, both rooms are listed (skew %d s)" % r.skew)
	_check(r.take(ids[2], _room_card(keys[2], f, ahead + 9), now, "", true, tk) and r.cards.size() == 3, "... and the next room of the network's time is listed at once")
	_check(not r.take(ids[2], _room_card(keys[2], f2, ahead - 400), now, "", false, tk) and int(r.cards[ids[2]].filled) == 1, "an old card of it sent again changes nothing")
	# Changed on purpose (the review of 1.11.0): what was learned of the clock held across listenings, so
	# the dead rooms' kept cards that fitted it came back at every opening. It holds for one listening
	# now, and a card that agrees with this phone's clock takes the rooms listed by it off the list.
	r.reset()
	_check(r.skew == 0 and r.cards.is_empty(), "the listening starts again: what was learned of the clock goes too (the live cards prove it again)")
	r.take(ids[0], _room_card(keys[0], f, ahead), now, "", false, tk)
	r.take(ids[1], _room_card(keys[1], f, ahead + 4), now, "", false, tk)
	_check(r.skew != 0 and r.cards.size() == 2, "... two hosts off alike teach it again (skew %d s)" % r.skew)
	_check(r.take(ids[2], _room_card(keys[2], f, now), now, "", false, tk) and r.skew == 0 and r.cards.size() == 1 and r.cards.has(ids[2]),
		"a room whose time agrees with this phone's clock ends the correction and takes the rooms listed by it off the list")
	# DEAD rooms (review of 1.11.0): the relay's KEPT card of a room whose host is gone is outside the
	# window; it is dropped as it comes and says nothing about this phone's clock (after a relay's outage
	# all of them carry nearly the same old time: they once taught a false correction and ghost rows)
	r.reset()
	var dead := now - 3 * 3600
	_check(not r.take(ids[0], _room_card(keys[0], f, dead), now, "", true, tk) and r.cards.is_empty() and r.hidden_for_time(tk) == 0
		and r.skew == 0 and r._off.is_empty(), "a dead room's kept card (3 h old) is dropped: no row, no RoomsClock line")
	_check(not r.take(ids[1], _room_card(keys[1], f, dead + 40), now, "", true, tk) and r.cards.is_empty() and r.skew == 0
		and r.hidden_for_time(tk) == 0 and r.quick_pick(tk).is_empty(), "two dead rooms' kept cards 40 s apart list nothing and teach no clock")
	r.reset()
	r.take(ids[0], _room_card(keys[0], f, now), now, "", false, tk)
	r.take(ids[1], _room_card(keys[1], f, ahead), now, "", false, tk)
	_check(not r.take(ids[2], _room_card(keys[2], f, ahead + 2), now, "", false, tk) and r.skew == 0 and r.cards.size() == 1 and r.hidden_for_time(tk) == 0,
		"while a listed room agrees with this phone's clock, cards that are off teach nothing and nothing is said (made-up times move no clock)")
	# this phone's own card keeps this phone's own time, whatever the others' cards taught (they could be made up)
	var mine := Cloud.new()
	mine._use_key(keys[0])
	mine._connected = true
	var hub := NetRooms.hub()
	var hub_skew := hub.skew
	hub.skew = 3 * 3600
	mine.publish_room_card(f)
	hub.skew = hub_skew
	var said: Dictionary = JSON.parse_string(mine._room_card_body.get_string_from_utf8())
	_check(absi(int(said.ts) - int(Time.get_unix_time_from_system())) <= 2, "this phone's own room card carries its own clock's time, not a learned correction")
	mine._connected = false
	mine.free()
	# the relay comes back while the list is open: the list starts from nothing and its page is told at once; the
	# relay's kept cards then list the rooms that are open now (a room that closed meanwhile has none)
	var back := Cloud.new()
	back._use_key(keys[0])
	back._rooms_wants["check"] = true
	hub.reset()
	hub.take(ids[1], _room_card(keys[1], f, now), now, ids[0], false, tk)
	hub.take(ids[2], _room_card(keys[2], f, now), now, ids[0], false, tk)
	var told := [0]
	back.rooms_changed.connect(func() -> void: told[0] += 1)
	back._rx = PackedByteArray([0x20, 0x02, 0x00, 0x00])           # CONNACK: the relay answers again
	back._parse()
	_check(back._connected and hub.cards.is_empty() and told[0] == 1, "the relay is back: the room list starts from nothing and the open page is told (%d)" % told[0])
	back._on_room_card(ids[1], _room_card(keys[1], f, now), true)
	back._pump_rooms(Time.get_ticks_msec())
	_check(hub.cards.size() == 1 and hub.cards.has(ids[1]) and told[0] == 2, "... the room that is still open comes back from the relay's kept card, the closed one does not")
	back._rooms_wants.clear()
	back._connected = false
	back.free()
	hub.reset()
	# room names: 24 characters, an apostrophe kept (the default "<NAME>'S ROOM" of a long name is whole)
	var long_name := RoomRules.default_name("ABCDEFGHIJKL")
	_check(RoomRules.NAME_MAX == 24 and RoomRules.clean_name(long_name) == long_name and long_name == "ABCDEFGHIJKL'S ROOM"
		and RoomRules.clean_name("X".repeat(40)).length() == RoomRules.NAME_MAX and String(RoomRules.sanitize({"name": long_name}).name) == long_name,
		"a room name keeps %d characters and its apostrophe (%s)" % [RoomRules.NAME_MAX, RoomRules.clean_name(long_name)])
	var named := f.duplicate()
	named.name = long_name
	_check(String(NetRooms.check(_room_card(keys[0], named, now), ids[0], now).get("name", "")) == long_name, "... and the list shows it whole")


## Custom rooms: only the room's host can answer a join and say what a host says (the roster, KICK,
## CLOSE, START), though every player in the room holds the same room keys.
func _room_signed() -> void:
	var host := Cloud.new()
	host._use_key(Crypto.new().generate_rsa(2048))
	var guest := Cloud.new()
	guest._use_key(Crypto.new().generate_rsa(2048))
	var thief := Cloud.new()
	thief._use_key(Crypto.new().generate_rsa(2048))
	var code := host.open_room("", {"name": "MINE"}, "654321", 2, true)
	thief.open_room("", {"name": "MINE"}, code, 2, true)          # (a second "room" with the same ID, to answer in the host's place)
	var key := host._room_key(code, "")
	# the answer a host gives to a join ask, as _on_room_ask makes it (with the host's gun numbers,
	# "wv", signed: this build's ask says its own; without them it is another version's YES)
	var bare := func(from: Cloud, nonce: String) -> Dictionary:     # (a 1.10.x host's: no gun numbers)
		var sec := from._room_sec(guest._pk_pem)
		var msg := {"t": "rin", "from": from.my_id, "code": code, "sec": sec, "rt": from._room_tag(key, "rin" + sec, from.my_id)}
		from._room_answer(guest.my_id, msg, nonce)
		return msg
	var rin := func(from: Cloud, nonce: String) -> Dictionary:
		var sec := from._room_sec(guest._pk_pem)
		var msg := {"t": "rin", "from": from.my_id, "code": code, "sec": sec, "rt": from._room_tag(key, "rin" + sec, from.my_id),
			"wv": Weapons.NUMBERS_V}
		from._room_answer(guest.my_id, msg, nonce)
		return msg
	var late := func() -> int: return Time.get_ticks_msec() + Cloud.ANSWER_WAIT_MS + 50
	# a join from the list is tied to the host its card names
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	var an := String(guest._join.an)
	guest._on_room_answer(thief.my_id, {"t": "rno", "from": thief.my_id, "code": code})
	guest._room_answer_late(late.call())
	_check(guest.join_state == "asking", "an unsigned NO from anyone does not end a join from the list")
	guest._on_room_answer(thief.my_id, rin.call(thief, an))
	guest._on_room_answer(host.my_id, rin.call(thief, an))
	guest._room_answer_late(late.call())
	_check(guest.join_state == "asking" and not guest.in_room(), "another host's signed YES (even in the host's name) does not let it into another room")
	guest._on_room_answer(host.my_id, rin.call(host, "00ff00ff00ff00ff"))
	_check(guest.join_state == "asking" and not guest.in_room(), "the host's answer to another ask (an old one sent again) does not count")
	host._room_let_in(guest.my_id)
	guest._on_room_answer(host.my_id, rin.call(host, an))
	_check(guest.join_state == "in" and guest.in_room() and String(guest.group.leader) == host.my_id and String(guest._grp.host_pk) == host._pk_pem,
		"the host's signed YES lets it in, tied to the host's key")
	# in the room: the host's roster counts with its signature only
	host._on_group(guest._group_packet({"k": "gjoin", "name": "GUEST", "bundle": "default"}))
	var roster := host._group_packet(host._roster_msg())
	guest._on_group(roster)
	_check((host.group.members as Array).size() == 2 and (guest.group.members as Array).size() == 2 and not bool(guest._grp.joining),
		"the host's signed roster puts the player in the room")
	var hs := String(host._grp.hs)
	var forge := func(msg: Dictionary) -> PackedByteArray:       # (what any player in the room could send in the host's name)
		return guest._seal(msg, host.my_id, int(Time.get_unix_time_from_system() * 1000.0) + 500000, guest._grp.aes, guest._grp.mac)
	guest._on_group(forge.call({"k": "gkick", "id": guest.my_id}))
	guest._on_group(forge.call({"k": "gend"}))
	guest._on_group(forge.call({"k": "groster", "members": [[host.my_id, "HOST", "default", 0, 0]], "mode": "lonewolf", "size": 2, "status": "idle", "found": 0}))
	guest._on_group(forge.call({"k": "gstart", "room": "ab".repeat(16), "aes": "", "mac": "", "size": 2, "roster": []}))
	_check(guest.in_room() and (guest.group.members as Array).size() == 2 and guest.join_state == "in" and not guest.session_multi,
		"a KICK, CLOSE, roster or START in the host's name without its signature changes nothing")
	guest._grp.leader_ms = 0
	guest._on_group(forge.call({"k": "gbeat"}))
	_check(int(guest._grp.leader_ms) == 0, "... and does not pass for a sign of life of the host")
	guest._on_group(host._group_packet(host._roster_msg()))
	_check(int(guest._grp.leader_ms) > 0 and String(host._grp.hs) == hs, "the roster's beat (the same roster again) costs the host no new signature and counts")
	host.group.status = "searching"
	guest._on_group(host._group_packet(host._roster_msg()))
	_check(String(guest.group.status) == "searching" and String(host._grp.hs) != hs, "a changed roster is signed anew and counts")
	guest._on_group(roster)
	_check(String(guest.group.status) == "searching", "an old signed roster sent again changes nothing")
	var packet := host._group_packet(host._roster_msg())
	_check(packet.size() <= Cloud.MAX_MESSAGE, "the signed roster of a DUO room fits a message (%d bytes)" % packet.size())
	guest._on_group(host._group_packet({"k": "gkick", "id": guest.my_id}))
	_check(not guest.in_room() and guest.join_state == "" and guest.room_notice.contains("REMOVED"), "the host's signed KICK puts the player out")
	guest.room_notice = ""
	# the 1 vs 1 START of a room: only from the host the join is tied to, with its signed challenge
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	var proven := {"pk": host._pk_pem, "sec": "c2Vj", "sig": host._sign(Cloud.invite_text(host.my_id, guest.my_id, "c2Vj"))}
	_check(guest._room_host_says(host.my_id, proven) and not guest._room_host_says(host.my_id, {"sec": "c2Vj"})
		and not guest._room_host_says(thief.my_id, {"pk": thief._pk_pem, "sec": "c2Vj", "sig": thief._sign(Cloud.invite_text(thief.my_id, guest.my_id, "c2Vj"))}),
		"a room's START counts from its host only, with the host's signature")
	guest.leave_join()
	# a typed ID (no card): the first host that proves itself is the join's host; an unsigned answer waits for a signed one
	guest.join_room(code, "")
	an = String(guest._join.an)
	guest._on_room_answer(thief.my_id, {"t": "rno", "from": thief.my_id, "code": code})
	_check(guest.join_state == "asking", "a typed ID: an unsigned NO is held back (ANSWER_WAIT_MS)")
	guest._on_room_answer(host.my_id, rin.call(host, an))
	guest._room_answer_late(late.call())
	_check(guest.join_state == "in" and guest.in_room() and String(guest._grp.host_pk) == host._pk_pem and String(guest._join.host) == host.my_id,
		"... and the host's signed YES that comes meanwhile wins: the join is tied to that host")
	guest.leave_join()
	# Review of 1.11.0: a typed ID's join was tied to the first SIGNED YES before the password's proof, so
	# anyone who heard the ask could hold every private room's joins with a YES signed by a key of its
	# own. Now only a YES whose keys open the room (the password's tag) ties it; any other changes nothing.
	var ph := Cloud.new()
	ph._use_key(Crypto.new().generate_rsa(2048))
	var pcode := ph.open_room("4821", {"name": "PRIV"}, "", 2, false)
	thief.close_room()
	thief.open_room("", {"name": "PRIV"}, pcode, 2, false)     # (it does not know the password)
	guest.join_room(pcode, "4821")
	an = String(guest._join.an)
	guest._join.t = 1000                                        # (a forged answer must not renew the join's patience)
	var no_keys := {"t": "rin", "from": thief.my_id, "code": pcode}
	thief._room_answer(guest.my_id, no_keys, an)
	var tsec := thief._room_sec(guest._pk_pem)
	var bad_tag := {"t": "rin", "from": thief.my_id, "code": pcode, "sec": tsec, "rt": thief._room_tag(thief._room_key(pcode, ""), "rin" + tsec, thief.my_id)}
	thief._room_answer(guest.my_id, bad_tag, an)
	guest._on_room_answer(thief.my_id, no_keys)
	guest._on_room_answer(thief.my_id, bad_tag)
	_check(no_keys.has("sig") and bad_tag.has("sig") and String(guest._join.get("host", "")) == "" and guest.join_state == "asking"
		and not guest.in_room() and int(guest._join.t) == 1000,
		"a typed ID: a YES signed by another key without the password's proof ties nothing, lets nobody in, renews no patience")
	var psec := ph._room_sec(guest._pk_pem)
	var real := {"t": "rin", "from": ph.my_id, "code": pcode, "sec": psec, "rt": ph._room_tag(ph._room_key(pcode, "4821"), "rin" + psec, ph.my_id),
		"wv": Weapons.NUMBERS_V}
	ph._room_answer(guest.my_id, real, an)
	guest._on_room_answer(ph.my_id, real)
	_check(guest.join_state == "in" and guest.in_room() and String(guest._join.host) == ph.my_id and String(guest._grp.host_pk) == ph._pk_pem,
		"... and the real host's answer, with the password's proof, still lets the player in, tied to that host")
	guest.leave_join()
	ph.close_room()
	ph.free()
	thief.close_room()
	thief.open_room("", {"name": "MINE"}, code, 2, true)
	# An unsigned answer (an answer over the host's signing budget; a 1.10.x host's) counts after the wait
	# (nothing is provable there). Changed on purpose (1.14, the guns' numbers): a 1.10.x host's YES says no
	# gun numbers, so its room is not joined any more (ANOTHER VERSION: its match would never start here);
	# an unsigned YES with this build's numbers is joined by its ID as before.
	guest.join_room(code, "")
	var plain: Dictionary = rin.call(host, "")
	_check(not plain.has("sig"), "an ask without a nonce (a 1.10.x player's) is answered as before, unsigned")
	guest._on_room_answer(host.my_id, plain)
	_check(guest.join_state == "asking", "an unsigned YES waits for a signed one")
	guest._room_answer_late(late.call())
	_check(guest.join_state == "in" and guest.in_room() and String(guest._grp.host_pk) == "", "... then counts: the room is joined by its ID as before")
	guest._on_group(forge.call({"k": "gend"}))
	_check(not guest.in_room() and guest.room_notice.contains("CLOSED"), "(in such a room the host's messages are not provable: as in 1.10.x)")
	guest.room_notice = ""
	guest.join_room(code, "")
	guest._on_room_answer(host.my_id, bare.call(host, ""))
	guest._room_answer_late(late.call())
	_check(guest.join_state == "version" and not guest.in_room(), "a 1.10.x host's unsigned YES (no gun numbers): ANOTHER VERSION, not joined")
	guest.leave_join()
	# the biggest roster (a full SQUAD room, long names, CUSTOM rules) signed still fits a message
	var big := Cloud.new()
	big._use_key(Crypto.new().generate_rsa(2048))
	big.open_room("2468", {"name": "W".repeat(RoomRules.NAME_MAX), "hp": 150, "speed": 120, "zone": false}, "111111", 4, true)
	var long_avatar := ""
	for a: String in Game.avatar_ids():
		long_avatar = a if a.length() > long_avatar.length() else long_avatar
	var long_banner := ""
	for b: String in Game.BANNERS:
		long_banner = b if b.length() > long_banner.length() else long_banner
	for i in range(1, 8):
		(big.group.members as Array).append({"id": ("%02x" % i).repeat(16), "name": "W".repeat(16), "bundle": "W".repeat(16), "team": i % 2, "slot": i,
			"lk": [long_avatar, long_banner, Cloud.CARD_LEVEL_MAX]})       # (each seat's look too, 1.12)
	var big_packet := big._group_packet(big._roster_msg())
	_check((big.group.members as Array).size() == 8 and big_packet.size() <= Cloud.MAX_MESSAGE * 3 / 4,
		"the signed roster of a full SQUAD room fits a message with room to spare (%d of %d bytes)" % [big_packet.size(), Cloud.MAX_MESSAGE])
	for c: Cloud in [host, guest, thief, big]:
		c.free()


## After a room's match: the host's room opens again as it was, a player asks to be let in again.
func _room_again() -> void:
	var host := Cloud.new()
	host._use_key(Crypto.new().generate_rsa(1024))
	var code := host.open_room("2468", {"name": "MINE", "hp": 100}, "654321", 2, true)
	_check((host._roster_msg() as Dictionary).has("ra"), "a room's roster says its host opens the room again after the match")
	(host.group.members[0] as Dictionary).team = 1          # (the host sat on ORANGE)
	host.room_keep()
	host.close_room()
	_check(host.room_code == "" and not host.in_room() and bool(host.room_again.get("host", false)), "a room's match starts: the room closes and is remembered")
	_check(int(host.room_again.get("team", -1)) == 1, "... with the host's side in it (its results name the sides as the room did: ORANGE)")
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
	# the host's "room closed" overtook this phone's own match start: the room is remembered all the same.
	# Changed on purpose (review of 1.11.0): only when the room's START came before the close. A room its
	# host closed with CLOSE ROOM was taken for the room of any match that started within 10 s after it.
	guest._host_reopens = true
	guest._room_gone("ROOM %s WAS CLOSED")
	guest.room_notice = ""
	guest.room_keep()
	_check(guest.room_again.is_empty(), "a room its host closed (no START came) is not come back to after an unrelated match")
	guest.join_room(code, "2468")
	guest.join_state = "in"
	guest._host_reopens = true
	guest._join.started = true          # (the room's START came: the "inv" with the room's tag, or "gstart")
	guest._room_gone("ROOM %s WAS CLOSED")
	guest.room_notice = ""
	guest.room_keep()
	_check(String(guest.room_again.get("code", "")) == code, "a room that closed after its START, a moment before this phone's match start, is remembered")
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


## Phone test of 1.11.0: the player who QUIT a room's match waited on "WAITING FOR ITS HOST" and gave up
## (NO ROOM FOUND) while its host was still on the match's results, the room about to open again. Now
## the host, away in the room's match or on its results, still answers the room's asks: "rwait",
## signed for that ask; the player's join then waits for as long as the host keeps saying so (HELD_GAP_MS
## after the last word), and the host's "rend" (the room will not open again) ends it at once.
func _room_held() -> void:
	var host := SpyCloud.new()
	host._use_key(Crypto.new().generate_rsa(2048))
	host._connected = true
	var guest := Cloud.new()
	guest._use_key(Crypto.new().generate_rsa(2048))
	var thief := Cloud.new()
	thief._use_key(Crypto.new().generate_rsa(2048))
	var code := host.open_room("2468", {"name": "MINE"}, "654322", 1, false)
	var kicked_id := "ab".repeat(16)
	host._room_kicked[kicked_id] = true
	var topic := Cloud.ROOT + "/c/" + code
	guest.join_room(code, "2468", {"id": host.my_id, "pk": host._pk_pem})      # (tied to its host, as a join from the list is)
	guest.join_state = "in"
	guest._host_reopens = true
	guest._join.started = true
	# the room's match starts on both
	host.room_keep()
	host.close_room()
	_check(host.away_code() == code and not host.left.has(topic) and host.room_code == "",
		"the room's match starts: the room closes, but its host still hears the room's asks")
	guest.room_keep()
	guest.leave_join()
	# the player quits the match: back in the lobby it asks to be let in again
	_check(guest.room_resume() and guest.room_waiting_host() and not guest.room_held(), "the player who left the match asks to be let back in")
	var ask_of := func(c: Cloud, key: PackedByteArray, an: String) -> PackedByteArray:
		return JSON.stringify({"t": "ask", "from": c.my_id, "name": "GUEST", "bundle": "default", "pk": c._pk_pem,
			"mac": c._room_tag(key, "ask", c.my_id), "rv": RoomRules.TEXT_V, "an": an}).to_utf8_buffer()
	var answers := func(to: String) -> Array:
		return host.said.filter(func(s: Array) -> bool: return String(s[0]) == Cloud.ROOT + "/u/" + to)
	host._on_publish(topic, ask_of.call(guest, guest._join.key, String(guest._join.an)))
	var said: Array = answers.call(guest.my_id)
	_check(said.size() == 1 and String(said[0][1].t) == "rwait" and said[0][1].has("sig") and String(said[0][1].code) == code,
		"the host away in the room's match answers its player's ask: wait (signed)")
	host._on_publish(topic, ask_of.call(thief, host._room_key(code, "0000"), "00ff00ff00ff00ff"))
	host._on_publish(topic, ask_of.call(thief, host._room_key(code, "2468"), ""))
	_check((answers.call(thief.my_id) as Array).is_empty(), "... a wrong password, or an ask that could not check a signature, is not answered meanwhile")
	var kicked := Cloud.new()
	kicked._use_key(Crypto.new().generate_rsa(1024))
	kicked_id = kicked.my_id
	host.room_again.kicked[kicked_id] = true
	host._on_publish(topic, ask_of.call(kicked, host._room_key(code, "2468"), "00ff00ff00ff00ff"))
	_check((answers.call(kicked_id) as Array).is_empty(), "... nor a player its host KICKed from the room")
	if said.is_empty():
		for c: Cloud in [host, guest, thief, kicked]:
			c.free()
		return
	var wait: Dictionary = said[0][1]
	# a wait in the host's name signed by another key, or without a signature: nothing
	var forged := {"t": "rwait", "from": host.my_id, "code": code}
	thief._room_answer(guest.my_id, forged, String(guest._join.an), code)
	guest._on_inbox(forged)
	guest._on_inbox({"t": "rwait", "from": host.my_id, "code": code})
	guest._room_answer_late(Time.get_ticks_msec() + Cloud.ANSWER_WAIT_MS + 50)
	_check(not guest.room_held() and guest.join_state == "asking", "a wait in the host's name that its key did not sign holds nothing")
	var t0 := Time.get_ticks_msec()
	guest._on_inbox(wait)
	_check(guest.room_held() and guest.room_waiting_host() and guest.join_state == "asking", "the host's signed wait holds the player's join")
	guest._tick_room(0.1, t0 + Cloud.HELD_GAP_MS - 1000)
	guest._join.t = t0 + Cloud.REJOIN_TIMEOUT_MS                 # (its host kept saying so, every ask, for a minute)
	guest._tick_room(0.1, t0 + Cloud.REJOIN_TIMEOUT_MS + Cloud.HELD_GAP_MS - 1000)
	_check(guest.join_state == "asking", "... past REJOIN_TIMEOUT_MS for as long as its host keeps saying so")
	guest._tick_room(0.1, t0 + Cloud.REJOIN_TIMEOUT_MS + Cloud.HELD_GAP_MS + 1000)
	_check(guest.join_state == "none", "... and gives up HELD_GAP_MS after the host's last word (the host's phone gone): NO ROOM FOUND")
	# the host back in the lobby: the same room opens again, its KICKs kept; its asks go to the open room
	_check(host.room_resume() and host.room_code == code and host._room_kicked.has(kicked_id) and host.away_code() == "",
		"back in the lobby the host opens the same room again, its KICKs still kept")
	# the room will not open again (another match starts on the host first): every player who asked hears it
	host.close_room()
	host.room_again = {}
	host.open_room("2468", {"name": "MINE"}, code, 1, false)
	host.room_keep()
	host.close_room()
	guest.leave_join()
	guest.room_again = {"host": false, "code": code, "key": host._room_key(code, "2468"), "hid": host.my_id, "pk": host._pk_pem}
	guest.room_resume()
	host._on_publish(topic, ask_of.call(guest, guest._join.key, String(guest._join.an)))
	guest._on_inbox((answers.call(guest.my_id) as Array).back()[1])
	_check(guest.room_held(), "(a player waits for the room's host again)")
	host.said.clear()
	host.left.clear()
	host.room_keep()                    # (a match that no room started)
	var ends: Array = answers.call(guest.my_id)
	_check(host.away_code() == "" and host.left.has(topic) and ends.size() == 1 and String(ends[0][1].t) == "rend" and ends[0][1].has("sig"),
		"the room will not open again: its host leaves its asks and tells the player who asked (signed)")
	if not ends.is_empty():
		guest._on_inbox(ends[0][1])
	_check(guest.join_state == "closed" and not guest.room_held(), "... whose join ends at once: ROOM WAS CLOSED BY ITS HOST")
	for c: Cloud in [host, guest, thief, kicked]:
		c.free()


## Review of the room lane: the relay came back (CONNACK) while the host played its PUBLIC room's
## match: its PLAYING card was cleared off the relay (an empty retained message) and the room left the
## list until the card's next CARD_EVERY_S. Now it is said again at once; with no room, a card a
## killed app left is still cleared.
func _room_card_relay_back() -> void:
	var c := PubSpy.new()
	c.my_id = "c4".repeat(16)
	c.room_again = {"host": true, "public": true, "code": "135799", "pin": "", "size": 1, "filled": 2,
		"rules": RoomRules.classic(1, "AWAY ROOM")}
	var hub := NetRooms.hub()
	var was_every := hub._every
	var clears := func() -> int:
		return c.sent.filter(func(m: Array) -> bool:
			return String(m[0]) == Cloud.ROOT + "/rm/" + c.my_id and (m[1] as PackedByteArray).is_empty()).size()
	hub._every = 15.0
	c._room_card_back()
	_check(c.away_code() == "135799" and clears.call() == 0 and is_zero_approx(hub._every),
		"the relay back while the host plays its room's match: its PLAYING card is said again at once, never cleared")
	c.room_again = {}
	c._room_card_back()
	_check(clears.call() == 1, "... with no room open or playing, a card a killed app left on the relay is cleared")
	hub._every = was_every
	c.free()


## A room's seats show each player's banner, picture and level (1.12): a player's "gjoin" says its
## look, the host's roster carries the looks in its signed text only (the plain copy for 1.10.x
## stays as small as before); a roster without them (a 1.11.0 host's) shows the defaults; anything
## that is not one of the game's own pictures and banners with a level in range is dropped.
## PlayerBanner shows a missing or unknown banner or picture as the defaults.
## The window right after a player enters a room: a message its host signed before (a roster of the
## player's earlier stay, sent again off the relay) counted once there. The host's message counter
## now rides in its signed YES ("hn", room_yes) and nothing older counts; a copy without it is not the
## host's answer; an older host's YES (no "hn") still lets the player in, as before.
func _room_replay_window() -> void:
	var host := SpyCloud.new()
	host._use_key(Crypto.new().generate_rsa(2048))
	var guest := Cloud.new()
	guest._use_key(Crypto.new().generate_rsa(2048))
	var code := host.open_room("", {"name": "WINDOW"}, "654325", 2, true)
	var ask := func() -> Dictionary:     # (this version's ask, as the joiner sends it in _tick_room, with its gun numbers "wv")
		return {"t": "ask", "from": guest.my_id, "name": "GUEST", "bundle": "default", "pk": guest._pk_pem,
			"mac": guest._room_tag(guest._join.key, "ask", guest.my_id), "rv": RoomRules.TEXT_V, "an": String(guest._join.an), "hv": 1,
			"wv": Weapons.NUMBERS_V}
	var answer := func() -> Dictionary:
		host._inbox_budget = 8.0
		host.said.clear()
		host._on_room_ask(ask.call())
		return host.said[host.said.size() - 1][1] if not host.said.is_empty() else {}
	# the player's first stay: in, seated by the host's signed roster (recorded off the relay)
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	var yes: Dictionary = answer.call()
	_check(String(yes.get("t", "")) == "rin" and yes.has("sig") and yes.has("sec") and Cloud.answer_counter(yes.get("hn")) == int(host._grp.seq),
		"the host's YES to a player of this version carries the host's message counter, signed with it")
	var stripped := yes.duplicate()
	stripped.erase("hn")
	guest._on_room_answer(host.my_id, stripped)
	var odd := yes.duplicate()
	odd.hn = int(yes.hn) - 5
	guest._on_room_answer(host.my_id, odd)
	_check(not guest.in_room() and guest.join_state == "asking", "... a copy without it, or with another number, is not the host's answer")
	guest._on_room_answer(host.my_id, yes)
	_check(guest.in_room() and int(guest._grp.get("ctl_n", -1)) == int(yes.hn) and int((guest._grp.their as Dictionary).get(host.my_id, -1)) == int(yes.hn),
		"the player enters with the host's counter: nothing older of the host counts")
	host._on_group(guest._group_packet({"k": "gjoin", "name": "GUEST", "bundle": "default"}))
	var first_stay := host._group_packet(host._roster_msg())
	guest._on_group(first_stay)
	_check(not bool(guest._grp.joining) and (guest.group.members as Array).size() == 2, "the host's newer signed roster seats the player")
	# the player leaves; the room goes on (a third player's place, a new roster), then the player comes back
	var bye := guest._group_packet({"k": "gleave"})
	guest.leave_join()
	host._on_group(bye)
	host.group.status = "searching"
	host._group_packet(host._roster_msg())
	host.group.status = "idle"
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	var again: Dictionary = answer.call()
	guest._on_room_answer(host.my_id, again)
	_check(guest.in_room() and bool(guest._grp.joining), "the player is let in again")
	guest._on_group(first_stay)
	_check(bool(guest._grp.joining) and (guest.group.members as Array).size() == 1,
		"a roster of its earlier stay, sent again right after it came back, counts for nothing (the window is shut)")
	host._on_group(guest._group_packet({"k": "gjoin", "name": "GUEST", "bundle": "default"}))
	guest._on_group(host._group_packet(host._roster_msg()))
	_check(not bool(guest._grp.joining) and (guest.group.members as Array).size() == 2, "... and the host's new roster counts")
	bye = guest._group_packet({"k": "gleave"})
	guest.leave_join()
	host._on_group(bye)
	# an older host (1.11.0) signs the YES without a counter, and without gun numbers ("wv", 1.14.0 on):
	# changed on purpose in 1.14.0, such a YES is ANOTHER VERSION (the room's match would never start
	# there). A signed YES with this version's numbers but no counter still lets the player in (no floor).
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	var key := host._room_key(code, "")
	var sec := host._room_sec(guest._pk_pem)
	var old_yes := {"t": "rin", "from": host.my_id, "code": code, "sec": sec, "rt": host._room_tag(key, "rin" + sec, host.my_id)}
	host._room_answer(guest.my_id, old_yes, String(guest._join.an))
	guest._on_room_answer(host.my_id, old_yes)
	_check(not guest.in_room() and guest.join_state == "version", "an older host's signed YES (no gun numbers) is ANOTHER VERSION, no way in")
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	sec = host._room_sec(guest._pk_pem)
	var bare_yes := {"t": "rin", "from": host.my_id, "code": code, "sec": sec, "rt": host._room_tag(key, "rin" + sec, host.my_id), "wv": Weapons.NUMBERS_V}
	host._room_answer(guest.my_id, bare_yes, String(guest._join.an))
	guest._on_room_answer(host.my_id, bare_yes)
	_check(guest.in_room() and int(guest._grp.get("ctl_n", -1)) == -1, "a signed YES without a counter still lets the player in (no floor)")
	_check(Cloud.answer_counter(12) == 12 and Cloud.answer_counter(12.0) == 12 and [null, "12", -1, 2.5, 1.0e17, true].all(
		func(v: Variant) -> bool: return Cloud.answer_counter(v) == -1), "the counter off the wire: a whole number >= 0, else none")
	# S-12 (d): a new room never takes an ID a listed room says (anyone can publish a card with any ID)
	var hub := NetRooms.hub()
	var kept := hub.cards.duplicate(true)
	hub.cards.clear()
	hub.cards["cd".repeat(16)] = {"id": "cd".repeat(16), "code": "111111", "size": 1, "filled": 1, "total": 2, "seen": Time.get_ticks_msec(), "ts": 1}
	var fresh := host.new_room_code(["111111", "222222"])
	var any := host.new_room_code()
	_check(fresh == "222222" and any.length() == 6 and any.is_valid_int() and any != "111111",
		"a new room's ID is not one a listed room already says (%s, %s)" % [fresh, any])
	hub.cards = kept
	for c: Cloud in [host, guest]:
		c.free()


## S-07 in rooms, players to host: every player holds the same room keys, so any of them could say a
## player's leave, place change or chat line in its name to the host, or silence it there with one
## message of a huge counter. This version's player (its ask said "hv") signs what it says once
## ("sg" over Cloud.group_msg_text, as every member); the host takes it only signed by that player's
## key, before its counter moves. An older player's (no "hv") counts as before.
func _room_player_signed() -> void:
	var host := SpyCloud.new()
	host._use_key(Crypto.new().generate_rsa(2048))
	var guest := Cloud.new()
	guest._use_key(Crypto.new().generate_rsa(2048))
	var code := host.open_room("", {"name": "SIGNED"}, "654327", 2, true)
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	host._on_room_ask({"t": "ask", "from": guest.my_id, "name": "GUEST", "bundle": "default", "pk": guest._pk_pem,
		"mac": guest._room_tag(guest._join.key, "ask", guest.my_id), "rv": RoomRules.TEXT_V, "an": String(guest._join.an), "hv": 1,
		"wv": Weapons.NUMBERS_V})
	guest._on_room_answer(host.my_id, host.said[host.said.size() - 1][1])
	_check(guest.in_room() and String((host._grp.get("signers", {}) as Dictionary).get(guest.my_id, "")) == guest._pk_pem,
		"the host keeps the key of a player of this version it let in")
	var gj := guest._group_packet({"k": "gjoin", "name": "GUEST", "bundle": "default"})
	var gj_open := guest._unseal(gj, guest._grp.aes, guest._grp.mac)
	_check(typeof(gj_open.get("sg")) == TYPE_STRING and not gj_open.has("ps") and not gj_open.has("ct") and String(gj_open.get("name", "")) == "GUEST",
		"a player's message carries one signature (\"sg\", as every member's) and no second copy of itself as text")
	host._on_group(gj)
	_check(host._group_has(guest.my_id), "the player's signed join seats it")
	# what another player in the room could send in the guest's name (it holds the room keys too)
	var forge := func(msg: Dictionary, n: int) -> PackedByteArray:
		return host._seal(msg, guest.my_id, n, host._grp.aes, host._grp.mac)
	var huge := int(Time.get_unix_time_from_system() * 1000.0) + 900000000
	host._on_group(forge.call({"k": "gslot", "t": 1, "s": 3}, huge))
	host._on_group(forge.call({"k": "gleave"}, huge + 1))
	host._on_group(forge.call({"k": "gchat", "x": "FORGED", "ts": 1}, huge + 2))
	var seat: Array = (host.group.members as Array).filter(func(m: Dictionary) -> bool: return String(m.id) == guest.my_id)
	_check(host._group_has(guest.my_id) and seat.size() == 1 and not (int(seat[0].team) == 1 and int(seat[0].slot) == 3),
		"a leave or a place change in the player's name without its signature changes nothing")
	_check(int((host._grp.their as Dictionary).get(guest.my_id, -1)) < huge, "... and does not move the player's counter (it is not silenced)")
	var signed_copy := guest._unseal(guest._group_packet({"k": "gslot", "t": 1, "s": 3}), guest._grp.aes, guest._grp.mac)
	var swapped := signed_copy.duplicate()
	swapped.t = 0
	swapped.erase("f")
	swapped.erase("n")
	host._on_group(forge.call(swapped, huge + 3))
	_check(int((host._grp.their as Dictionary).get(guest.my_id, -1)) < huge, "... nor does a signed message sent again with another counter")
	host._on_group(guest._group_packet({"k": "gslot", "t": 1, "s": 3}))
	seat = (host.group.members as Array).filter(func(m: Dictionary) -> bool: return String(m.id) == guest.my_id)
	_check(seat.size() == 1 and int(seat[0].team) == 1 and int(seat[0].slot) == 3, "the player's own signed place change counts")
	var plain := {"k": "gleave"}
	host._on_group(host._seal(plain, guest.my_id, int(guest._grp.seq) + 5, host._grp.aes, host._grp.mac))
	_check(host._group_has(guest.my_id), "an unsigned message of a player of this version is refused")
	host._on_group(guest._group_packet({"k": "gleave"}))
	_check(not host._group_has(guest.my_id), "... its own signed leave counts")
	# an older player (its ask without "hv"): as before. (With this build's gun numbers, "wv": the
	# signing branch alone; a real build without "hv" has no "wv" either and is never let in at all,
	# tests/weapons_unit.gd.)
	var old := Cloud.new()
	old._use_key(Crypto.new().generate_rsa(2048))
	old.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	host._inbox_budget = 8.0
	host._on_room_ask({"t": "ask", "from": old.my_id, "name": "OLD", "bundle": "default", "pk": old._pk_pem,
		"mac": old._room_tag(old._join.key, "ask", old.my_id), "rv": RoomRules.TEXT_V, "an": String(old._join.an), "wv": Weapons.NUMBERS_V})
	old._on_room_answer(host.my_id, host.said[host.said.size() - 1][1])
	host._on_group(host._seal({"k": "gjoin", "name": "OLD", "bundle": "default"}, old.my_id, int(old._grp.seq) + 1, host._grp.aes, host._grp.mac))
	_check(old.in_room() and not (host._grp.get("signers", {}) as Dictionary).has(old.my_id) and host._group_has(old.my_id),
		"an older player's unsigned messages count as before")
	var big := guest._group_packet({"k": "gjoin", "name": "W".repeat(16), "bundle": "W".repeat(16), "lk": [Game.avatar_ids()[0], "hive", Cloud.CARD_LEVEL_MAX]})
	_check(big.size() <= Cloud.MAX_MESSAGE / 2, "a player's signed join fits a message (%d bytes)" % big.size())
	for c: Cloud in [host, guest, old]:
		c.free()


func _room_looks() -> void:
	var def_banner := String(Game.DEFAULT_PROFILE.banner)
	var def_avatar := String(Game.DEFAULT_PROFILE.avatar)
	var pic := String(Game.avatar_ids()[Game.avatar_ids().size() - 1])
	var none := PlayerBanner.look({})
	_check(String(none.name) == "PLAYER" and String(none.banner) == def_banner and String(none.avatar) == def_avatar and int(none.level) == 0
		and float(none.progress) < 0.0, "PlayerBanner: no info at all shows the default banner and picture, no level")
	var odd := PlayerBanner.look({"name": "  <b>wolf</b> ", "banner": "../../secret", "avatar": 7, "level": 100000})
	_check(String(odd.banner) == def_banner and String(odd.avatar) == def_avatar and int(odd.level) == Cloud.CARD_LEVEL_MAX
		and not String(odd.name).contains("<"), "... an unknown banner or picture shows the defaults, a level is kept in range, the name is cleaned")
	var good := PlayerBanner.look({"name": "Wolf", "banner": "hive", "avatar": pic, "xp": Game.XP_PER_LEVEL * 3 + Game.XP_PER_LEVEL / 2})
	_check(String(good.banner) == "hive" and String(good.avatar) == pic and int(good.level) == 4 and is_equal_approx(float(good.progress), 0.5),
		"... a known banner and picture are shown, the level and the XP line come from the xp")
	var strip := PlayerBanner.make({"name": "", "banner": "nope", "avatar": "nope"}, 320.0, 60.0)
	var seat := PlayerBanner.make(PlayerBanner.from_member({"id": "ab".repeat(16), "name": "OLD PHONE", "leader": true}), 310.0, 56.0)
	_check(strip.size == Vector2(320, 60) and (strip.find_child("PlayerBannerName", true, false) as Label).text == "PLAYER"
		and (seat.find_child("PlayerBannerName", true, false) as Label).text == "OLD PHONE" and seat.find_child("HostTag", true, false) != null
		and PlayerBanner.look(seat.info).banner == def_banner and int(PlayerBanner.look(seat.info).level) == 0,
		"PlayerBanner.make: a strip and a seat; a member whose phone said no look (an older one) sits with the defaults")
	strip.free()
	seat.free()
	_check(Cloud.look_from([pic, "hive", 12]) == [pic, "hive", 12], "a look off the wire: [picture, banner, level]")
	var bad_looks: Array = [null, "x", [], [pic, "hive"], [pic, "hive", 0], [pic, "hive", 1000],
		[pic, "hive", 2.5], [pic, "hive", "3"], [pic, 5, 3], [7, "hive", 3], [pic, "hive", 3, "more"]]
	_check(bad_looks.all(func(v: Variant) -> bool: return Cloud.look_from(v).is_empty()), "... anything else is dropped")
	_check(Cloud.look_from([pic, "nope", 3]) == [pic, def_banner, 3] and Cloud.look_from(["../x", "hive", 3]) == [def_avatar, "hive", 3]
		and Cloud.look_from(["a_newer_picture", "a_newer_card", 9]) == [def_avatar, def_banner, 9]
		and Cloud.look_from(["toxic", "champion", 2]) == ["toxic", "champion", 2],
		"... a picture or banner this game does not know (a newer game's) shows the default one, the rest is kept; the drawn ones are known")
	# a host and a player in a DUO room
	var host := Cloud.new()
	host._use_key(Crypto.new().generate_rsa(2048))
	var guest := Cloud.new()
	guest._use_key(Crypto.new().generate_rsa(2048))
	var code := host.open_room("", {"name": "LOOKS"}, "654323", 2, true)
	var key := host._room_key(code, "")
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	var sec := host._room_sec(guest._pk_pem)
	var yes := {"t": "rin", "from": host.my_id, "code": code, "sec": sec, "rt": host._room_tag(key, "rin" + sec, host.my_id), "wv": Weapons.NUMBERS_V}
	host._room_answer(guest.my_id, yes, String(guest._join.an))
	host._room_let_in(guest.my_id)
	guest._on_room_answer(host.my_id, yes)
	host._on_group(guest._group_packet({"k": "gjoin", "name": "GUEST", "bundle": "default", "lk": [pic, "hive", 7]}))
	var mine: Dictionary = host.group_members().filter(func(m: Dictionary) -> bool: return bool(m.me))[0]
	var theirs: Array = host.group_members().filter(func(m: Dictionary) -> bool: return String(m.id) == guest.my_id)
	_check(theirs.size() == 1 and theirs[0].lk == [pic, "hive", 7] and mine.lk == Cloud.my_look(), "the host seats the player with the look its \"gjoin\" said")
	var packet := host._group_packet(host._roster_msg())
	var plain := guest._unseal(packet, guest._grp.aes, guest._grp.mac)
	var inner: Variant = JSON.parse_string(String(plain.get("ct", "")))
	_check(not plain.has("lk") and inner is Dictionary and ((inner as Dictionary).get("lk", {}) as Dictionary).has(guest.my_id),
		"the roster carries the looks in its signed text only")
	guest._on_group(packet)
	var host_seat: Array = guest.group_members().filter(func(m: Dictionary) -> bool: return bool(m.leader))
	_check(host_seat.size() == 1 and host_seat[0].lk == Cloud.my_look() and PlayerBanner.look(PlayerBanner.from_member(host_seat[0])).banner == String(Cloud.my_look()[1]),
		"the player's seats show the host's look from the signed roster")
	# a roster as a 1.11.0 host sends it (no looks), and one with a look that is not the game's own
	var older := host._roster_msg()
	older.erase("lk")
	guest._on_groster(older)
	host_seat = guest.group_members().filter(func(m: Dictionary) -> bool: return bool(m.leader))
	var odd_roster := host._roster_msg()
	odd_roster.lk = {host.my_id: ["evil", "hive", 3]}
	guest._on_groster(odd_roster)
	var odd_seat: Array = guest.group_members().filter(func(m: Dictionary) -> bool: return bool(m.leader))
	_check(host_seat.size() == 1 and (host_seat[0].lk as Array).is_empty() and PlayerBanner.look(PlayerBanner.from_member(host_seat[0])).avatar == def_avatar
		and odd_seat.size() == 1 and odd_seat[0].lk == [def_avatar, "hive", 3] and guest.group_members().size() == 2,
		"a roster without looks (an older host's): the seat shows the defaults; a picture not the game's own: the default picture, the rest of the look kept; the room works as before")
	for c: Cloud in [host, guest]:
		c.free()


## The room's page: its one status line and START come from one rule (RoomPage.status), and that
## rule agrees with what Cloud.room_start does, for every roster (SOLO, DUO, SQUAD; any split of the
## places; host or player; the SOLO player joined or not; online or not; a match already starting).
## The rule table shows in yellow exactly the values off CLASSIC.
func _room_page() -> void:
	var c := StartSpy.new()
	c.my_id = "a1".repeat(16)
	var others := ["b2", "c3", "d4", "e5", "f6", "a7", "b8", "c9"].map(func(h: String) -> String: return h.repeat(16))
	var wrong := []
	var tried := 0
	var texts := {}
	for size: int in [1, 2, 4]:
		var places := NetGroup.places(size, true)
		var per := NetGroup.per_team(size)
		for a in range(places + 1):
			for b in range(places + 1):
				for hosting: bool in [true, false]:
					if a + b < (1 if hosting else 2):
						continue
					for guest: bool in [true, false]:
						for online: bool in [true, false]:
							for busy: bool in [false, true]:
								# the members: a on side 0, b on side 1; this phone first (the host's seat when hosting)
								var ids: Array = [c.my_id] + others
								var members := []
								for k in range(a + b):
									var side := 0 if k < a else 1
									var i := k if k < a else k - a
									members.append({"id": ids[k], "name": "P%d" % k, "bundle": "default", "team": side, "slot": side * per + i})
								var leader := c.my_id if hosting else String(members[1].id if members.size() > 1 else others[0])
								c._grp = {"gid": "ab".repeat(16)}
								c.group = {"gid": "ab".repeat(16), "room": "135791", "size": size, "leader": leader, "members": members, "status": "idle"}
								c.room_code = "135791" if hosting else ""
								c.room_guest = {"id": others[0], "name": "P1"} if guest and hosting else {}
								c._connected = online
								c.status = "online" if online else "offline"
								c._outgoing = {"id": others[0]} if busy else {}
								var st := RoomPage.status(c)
								var went := c.room_start() == ""
								tried += 1
								texts[String(st.text).get_slice(" (", 0)] = true
								if bool(st.ok) != went:
									wrong.append("%s %dv%d host=%s guest=%s online=%s busy=%s: \"%s\" but START %s" % [
										RoomList.SIZE_WORD.get(size, "?"), a, b, hosting, guest, online, busy, st.text, "goes" if went else "is refused"])
	c._outgoing = {}
	_check(wrong.is_empty() and tried > 200, "the room's status line and START agree for every roster (%d tried)%s" % [
		tried, "" if wrong.is_empty() else ": " + str(wrong.slice(0, 3))])
	_check(texts.has("NOT ENOUGH PLAYERS") and texts.has("A PLAYER IS JOINING...") and texts.has("EACH SIDE NEEDS A PLAYER")
		and texts.has("WAITING FOR THE HOST TO START") and texts.has("THE SIDES ARE UNEVEN") and texts.has("READY: TAP START")
		and texts.has("STARTING...") and texts.has("OFFLINE: RECONNECTING..."), "... and it says every one of its lines somewhere (%s)" % str(texts.keys()))
	c.group = {}
	c._grp = {}
	c.room_code = ""
	c.free()
	# the rule table: yellow is off CLASSIC (a team room's CLASSIC is first to 4)
	var yellow := func(g: GridContainer) -> Array:
		var out := []
		for n: Node in g.get_children():
			if n.name.begins_with("RuleValue_") and (n as Label).get_theme_color("font_color") == UI.ACCENT:
				out.append(n.name.trim_prefix("RuleValue_"))
		return out
	var solo := RoomPage.rule_grid(RoomRules.classic(1), false)
	var duo := RoomPage.rule_grid(RoomRules.classic(2), true)
	var odd_rules := RoomRules.classic(1)
	odd_rules.hp = 150
	odd_rules.zone = false
	odd_rules.rounds = 4
	var odd := RoomPage.rule_grid(odd_rules, false)
	var four := RoomPage.rule_grid(odd_rules, false, 4)
	var rest := RoomPage.rule_grid(odd_rules, false, -1, 4)
	_check(yellow.call(solo).is_empty() and yellow.call(duo).is_empty(), "a CLASSIC room's rule table has no yellow value (SOLO and DUO)")
	_check(yellow.call(odd) == ["rounds", "hp", "zone"] and (odd.find_child("RuleValue_hp", false, false) as Label).text == "150"
		and (odd.find_child("RuleValue_jump", false, false) as Label).get_theme_color("font_color") == UI.TEXT,
		"... a CUSTOM room's values off CLASSIC are yellow, the rest white (%s)" % str(yellow.call(odd)))
	_check(four.get_child_count() == 4 * 2 and rest.get_child_count() == (RoomRules.table(odd_rules).size() - 4) * 2
		and four.find_child("RuleValue_jump", false, false) != null and rest.find_child("RuleValue_jump", false, false) == null,
		"... folded it shows its first four rows, unfolded the rest under them")
	for g: Node in [solo, duo, odd, four, rest]:
		g.free()


## Review of the room page: its chat box follows the room chat after the page is built again (a
## player joins, back from TAP TO REPLY). Its connection was a bound static callable, and Godot
## takes two of those for equal whatever they bind: the new box was never connected, and the old
## one's call failed on its freed lines at every TEAM / ROOM line, for the rest of the session.
func _room_chat_live() -> void:
	var cl := Cloud.new()
	cl.my_id = "a1".repeat(16)
	var gid := "cd".repeat(16)
	cl._grp = {"gid": gid}
	cl.group = {"gid": gid, "room": "135791", "size": 1, "leader": cl.my_id, "status": "idle",
		"members": [{"id": cl.my_id, "name": "HOSTA", "bundle": "default", "team": 0, "slot": 0}]}
	NetChat.reset_for_test()
	var pages: Array[Control] = []
	var boxes: Array = []
	for i in 2:                         # the page, then the page built again
		var root := Control.new()
		t.add_child(root)
		pages.append(root)
		boxes.append(RoomPage._chat_box(null, root, cl))
	pages[0].free()                      # (the first page's modal is gone)
	NetChat.group_add(gid, 0, false, "KITE", "HELLO ROOM")
	NetChat.group_add(gid, 0, false, "HOSTA", "NOT THE HOST", "ef".repeat(16))      # (another player under the host's name)
	NetChat.group_add(gid, 0, true, "HOSTA", "THE HOST SAYS", cl.my_id)
	cl.group_chat_changed.emit()
	var lines := boxes[1][1] as VBoxContainer
	var said := ""
	var tagged := []
	for n: Node in lines.get_children():
		if n is RichTextLabel:
			said += (n as RichTextLabel).text
			if (n as RichTextLabel).text.contains("[HOST]"):
				tagged.append((n as RichTextLabel).text)
	_check(tagged.size() == 1 and String(tagged[0]).contains("THE HOST SAYS"),
		"the room chat tags [HOST] by the sender's id: a player who takes the host's name is not tagged (%d tagged)" % tagged.size())
	_check(said.contains("HELLO ROOM") and lines.find_child("RoomChatNone", false, false) == null
		and cl.group_chat_changed.get_connections().size() == 1,
		"the room page's chat box shows a new line after the page was built again; the old page's connection went with it (%d left)" % cl.group_chat_changed.get_connections().size())
	pages[1].free()
	_check(cl.group_chat_changed.get_connections().is_empty(), "... and the page's own goes with the page")
	NetChat.reset_for_test()
	cl.free()


## The room card's extension (this version): PLAYING and the full rules, signed once more over the
## whole card. A reader before it verifies the same pinned text; a copy with fields added or changed
## on the way is read as an older card (listed, no extension). The row states and the OPEN counts:
## only a room that can be joined now is OPEN; QUICK JOIN skips a room whose match runs.
func _room_card_ext() -> void:
	var key := Crypto.new().generate_rsa(2048)
	var pk := key.save_to_string(true)
	var id := pk.sha256_text().left(32)
	var now := int(Time.get_unix_time_from_system())
	var rules := RoomRules.classic(2, "EXT ROOM")
	rules.hp = 150
	var base := {"host": "HOSTA", "name": "EXT ROOM", "size": 2, "filled": 2, "total": 4, "rules": "FIRST TO 4 - HP 150", "pw": false, "code": "135799"}
	var f := base.duplicate()
	f.rr = RoomRules.text(rules)
	f.pl = true
	var js := NetRooms.card_json(f, id, pk, now, key)
	var d: Dictionary = JSON.parse_string(js)
	var e := NetRooms.check(js.to_utf8_buffer(), id, now)
	_check(not e.is_empty() and bool(e.playing) and int((e.full_rules as Dictionary).get("hp", 0)) == 150 and not NetRooms.joinable(e)
		and js.length() < Cloud.MAX_MESSAGE, "a card that says PLAYING and its full rules (signed over the whole card) is read so (%d bytes)" % js.length())
	_check(Cloud.verify_signed(pk, NetRooms.card_text(d), String(d.sig)) and NetRooms.card_text(d) == NetRooms.card_text(JSON.parse_string(NetRooms.card_json(base, id, pk, now, key))),
		"... and a reader before the extension still checks the same pinned text with the card's \"sig\"")
	var plain: Dictionary = JSON.parse_string(NetRooms.card_json(base, id, pk, now, key))
	var e_plain := NetRooms.check(JSON.stringify(plain).to_utf8_buffer(), id, now)
	var forged := plain.duplicate()
	forged.pl = 1
	forged.xs = d.xs
	var e_forged := NetRooms.check(JSON.stringify(forged).to_utf8_buffer(), id, now)
	var changed := d.duplicate()
	changed.rr = RoomRules.text(RoomRules.classic(2))
	var e_changed := NetRooms.check(JSON.stringify(changed).to_utf8_buffer(), id, now)
	var bad_type := d.duplicate()
	bad_type.pl = "yes"
	var e_bad := NetRooms.check(JSON.stringify(bad_type).to_utf8_buffer(), id, now)
	_check(not e_plain.is_empty() and not bool(e_plain.playing) and (e_plain.full_rules as Dictionary).is_empty()
		and not e_forged.is_empty() and not bool(e_forged.playing) and not e_changed.is_empty() and not bool(e_changed.playing)
		and (e_changed.full_rules as Dictionary).is_empty() and not e_bad.is_empty() and not bool(e_bad.playing),
		"a card without the extension, or with PLAYING or rules added or changed on the way: listed as an older card, no PLAYING, no rules")
	# Review: the PLAYING card of a host away in its uneven room's match (3 of 4), read by a 1.10.x /
	# 1.11.0 phone. Its signed base fields say FULL (filled = total): such a phone never lists it as open,
	# never QUICK JOINs it and never asks the host (who answers only "rwait": 15 s, then NO ROOM FOUND).
	var away := Cloud.new()
	away.room_again = {"host": true, "public": true, "code": "135798", "pin": "", "size": 2, "filled": 3,
		"rules": RoomRules.classic(2, "AWAY ROOM")}
	var away_f := NetRooms.my_fields(away)
	away.free()
	var pjs := NetRooms.card_json(away_f, id, pk, now, key)
	var pd: Dictionary = JSON.parse_string(pjs)
	var pe := NetRooms.check(pjs.to_utf8_buffer(), id, now)
	_check(bool(away_f.get("pl", false)) and Cloud.verify_signed(pk, NetRooms.card_text(pd), String(pd.sig))
		and int(pd.filled) == 4 and int(pd.total) == 4,
		"a PLAYING card's signed base fields say FULL (4 / 4) to a phone before the extension: it never joins it")
	_check(not pe.is_empty() and bool(pe.playing) and int(pe.filled) == 3 and int(pe.total) == 4 and not NetRooms.is_full(pe)
		and not NetRooms.joinable(pe), "... this version reads it PLAYING with the players it has (3 / 4), not joinable")
	var stripped := pd.duplicate()
	stripped.erase("xs")
	var lied := pd.duplicate()
	lied.pf = 1
	var too_many := pd.duplicate()
	too_many.pf = 5
	var reads := [stripped, lied, too_many].map(func(x: Dictionary) -> Dictionary: return NetRooms.check(JSON.stringify(x).to_utf8_buffer(), id, now))
	_check(reads.all(func(r: Dictionary) -> bool: return not r.is_empty() and NetRooms.is_full(r) and not bool(r.playing) and not NetRooms.joinable(r)),
		"... a copy without its extension, or with its count changed on the way: an older card, FULL, never joinable")
	# the row states and the counts
	var hub := NetRooms.new()
	var tk := Time.get_ticks_msec()
	var mk := func(code: String, filled: int, playing: bool, sv: int) -> Dictionary:
		return {"id": code.sha256_text().left(32), "name": "R" + code, "host": "H", "size": 1, "filled": filled, "total": 2, "rules": "", "pw": false,
			"code": code, "ts": now, "seen": tk + 600000, "first": int(code), "sv": sv, "rank": 2, "playing": playing}
	for c: Dictionary in [mk.call("100001", 1, false, NetRooms.SIGNS), mk.call("100002", 2, false, NetRooms.SIGNS),
			mk.call("100003", 1, true, NetRooms.SIGNS), mk.call("100004", 1, false, 1)]:
		hub.cards[String(c.id)] = c
	var all := hub.list(tk)
	var open_only := hub.list(tk, 0, true)
	var picks := {}
	for i in 30:
		picks[String(hub.quick_pick(tk, 0, i).get("code", ""))] = true
	_check(int(hub.count(tk).open) == 1 and open_only.size() == 1 and String(open_only[0].code) == "100001" and picks.keys() == ["100001"]
		and RoomList.count_text(all) == "1 OPEN  ·  1 FULL  ·  1 PLAYING" and RoomList.count_text([]) == ""
		and String(all[all.size() - 1].code) in ["100002", "100003"] and String(all[all.size() - 2].code) in ["100002", "100003"],
		"row states: OPEN counts the rooms that can be joined now (not full, not playing, a host that proves its answers); QUICK JOIN and OPEN ONLY too; full and playing rooms sort last (%s)" % RoomList.count_text(all))
	_check(NetRooms.shown(mk.call("100003", 1, true, 2)) != NetRooms.shown(mk.call("100003", 1, false, 2)), "a room that starts or ends its match is drawn again (its row's text changes)")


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
	_check(not bool(d.public) and auto_pin.length() == 6 and auto_pin.is_valid_int() and bool(d.pin_auto) and lf.redraws == 1
		and not (v.find_child("RoomTypeLine", true, false) as Label).text.contains("EVERY PLAYER ONLINE"),
		"a PRIVATE room starts with a made-up password of six digits (%s)" % auto_pin)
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


## Review of 1.11.0: a tapped row was joined by its 6-digit ID (the first listed card with that ID),
## so a made-up card carrying a listed room's ID took the join. A row is joined at ITS host now, QUICK
## JOIN at the host of the room it picked; a typed ID that two listed cards carry picks neither.
func _room_tap_host() -> void:
	var saved_cloud := Game.cloud
	var cl := Cloud.new()
	cl._use_key(Crypto.new().generate_rsa(1024))
	Game.cloud = cl
	var hub := NetRooms.hub()
	hub.reset()
	var now := int(Time.get_unix_time_from_system())
	var tk := Time.get_ticks_msec()
	var keys: Array[CryptoKey] = [Crypto.new().generate_rsa(2048), Crypto.new().generate_rsa(2048)]
	var ids: Array[String] = []
	for k: CryptoKey in keys:
		ids.append(k.save_to_string(true).sha256_text().left(32))
	var f := {"host": "REAL", "name": "REAL ROOM", "size": 1, "filled": 1, "total": 2, "rules": "", "pw": false, "code": "777777"}
	var copy := f.duplicate()
	copy.host = "COPY"
	copy.name = "COPY ROOM"
	hub.take(ids[0], _room_card(keys[0], copy, now), now, cl.my_id, false, tk)       # (the made-up card came first: by_code finds it)
	hub.take(ids[1], _room_card(keys[1], f, now), now, cl.my_id, false, tk)
	_check(hub.with_code("777777") == 2 and String(hub.by_code("777777").id) == ids[0], "two listed cards carry one room ID (%d)" % hub.with_code("777777"))
	hub.moved_ms = -100000
	var lf := DraftFriends.new(null)
	lf.room_tapped(hub.card_of(ids[1]))
	_check(lf.opened == "room" and cl.join_state == "asking" and String(cl._join.host) == ids[1] and String(cl._join.pk) == keys[1].save_to_string(true),
		"a tap on the second row is tied to that row's host, its id and key, not the first card with the same ID")
	cl.leave_join()
	lf.opened = ""
	lf.join_by_id("777777")
	_check(lf.opened == "" and cl.join_state == "" and lf._net_note.contains("TAP THE ONE YOU MEAN"),
		"a typed ID that two listed cards carry picks neither: the player taps the room in the list (%s)" % lf._net_note)
	hub.cards.erase(ids[0])
	lf.quick_join()
	_check(cl.join_state == "asking" and String(cl._join.host) == ids[1], "QUICK JOIN is tied to the host of the room it picked")
	cl.leave_join()
	lf.room_tapped({"id": ids[0], "code": "777777"})
	_check(lf._net_note.contains("JUST CLOSED") and cl.join_state == "", "a row whose host's card is gone says so, whatever other card carries its ID")
	hub.reset()
	lf.lan = null
	Game.cloud = saved_cloud
	cl.free()
