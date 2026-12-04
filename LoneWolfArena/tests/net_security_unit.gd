extends RefCounted
## Unit tests of the online protocol's defences against made-up and replayed messages (run from
## tests/net_feature_check.gd, which tests/run_tests.gd counts). Each case feeds the real Cloud
## code what a hostile phone could publish on the relay (any player can), with no relay at all:
## the lobby announce (signed, a time window, checked a few a frame, friends and known players
## first), the DUO / SQUAD search ("gseek" signed, a fresh word against recorded ones, a silent
## host skipped), the group's room (the leader's and the members' messages signed: no member speaks
## as the leader or as another member; its voice topic: tags of pair keys),
## QUICK MATCH ("seek" signed, a quick challenge's short wait, a silent seeker skipped ever longer),
## friend requests and answers in the inbox (signed, as the ones that wait on the relay), a
## team match's ping answers (a budget per sender), a GROUP CODE ask (always an answer) and a
## key's text (one spelling: one key, one id; a friend found by an ID's start is found with a
## warning), floods (the answer this phone waits for, the table of budgets, the inbox's budgets per
## class and per friend) and a team match's
## senders (pair keys and tags: no member speaks in another's name, in the room or over a direct
## pair, nor ends the match or speaks in another's name in its first second) and a challenge's keys
## (opened only once its sender is proven, answered alike whether they open or not).

var t: Node

static var _made: Array = []     # RSA keys made once for all cases (a 2048-bit key takes a while)


## A Cloud that keeps what it would publish ([topic, payload, retain]) instead of sending it.
class RecordingCloud extends Cloud:
	var sent := []

	func _publish(topic: String, payload: PackedByteArray, retain := false) -> void:
		sent.append([topic, payload, retain])

	## What it published on `topic` since the last call (the payloads).
	func take_raw(topic: String) -> Array:
		var out := []
		var rest := []
		for m: Array in sent:
			if String(m[0]) == topic:
				out.append(m[1])
			else:
				rest.append(m)
		sent = rest
		return out

	## ... as dictionaries.
	func take(topic: String) -> Array:
		var out := []
		for raw: PackedByteArray in take_raw(topic):
			var d: Variant = JSON.parse_string(raw.get_string_from_utf8())
			out.append(d if d is Dictionary else {})
		return out


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	var saved_at := Game.autotest
	var saved_profile := Game.profile.duplicate(true)
	var saved_settings := Game.settings.duplicate(true)
	Game.autotest = "unit"                  # nothing is saved
	me._lobby_announce()
	me._group_search()
	me._group_leader()
	me._group_members()
	me._group_voice()
	me._quick_match()
	me._friend_inbox()
	me._pong_per_sender()
	me._code_ask_answer()
	me._key_texts()
	me._floods()
	me._inbox_classes()
	me._room_answer_flood()
	me._team_senders()
	me._team_voice()
	me._team_first_bye()
	me._team_first_words()
	me._team_direct()
	me._blind_answers()
	me._older_builds()
	Game.profile = saved_profile
	Game.settings = saved_settings
	Game.autotest = saved_at


func _check(cond: bool, what: String) -> void:
	t._check(cond, what)


## The i-th test identity's key (made once).
func _key(i: int) -> CryptoKey:
	while _made.size() <= i:
		_made.append(Crypto.new().generate_rsa(2048))
	return _made[i]


## A phone with the i-th identity, "connected" to nothing (what it publishes is kept).
func _phone(i: int) -> RecordingCloud:
	var c := RecordingCloud.new()
	c._use_key(_key(i))
	c._connected = true
	return c


## An id with a text that reads as a key and is none: a key's fixed start and end around made-up
## bytes (what a made-up announce or search carries; it passes every cheap test, no signature
## check).
func _fake(seed_text: String, below := "") -> Array:
	var i := 0
	while true:
		var der := "30820122300d06092a864886f70d01010105000382010f003082010a0282010100".hex_decode()
		for k in 8:
			der.append_array(("%s-%d-%d" % [seed_text, i, k]).sha256_buffer())
		der[33] = der[33] | 0x80
		der[288] = der[288] | 1
		der.append_array("0203010001".hex_decode())
		var b64 := Marshalls.raw_to_base64(der)
		var pk := "-----BEGIN PUBLIC KEY-----\n"
		for at in range(0, b64.length(), 64):
			pk += b64.substr(at, 64) + "\n"
		pk += "-----END PUBLIC KEY-----\n"
		var id := pk.sha256_text().left(32)
		if below == "" or id < below:
			return [id, pk]
		i += 1
	return []


## Feeds `me` a lobby announce and lets its signature checks run (`frames` of them).
func _hear(me: Cloud, hi: Dictionary, frames := 1) -> void:
	me._on_lobby(hi)
	for i in frames:
		me._tick_hellos()


## S-03: the lobby announce. Made-up announces (an id that is the hash of any text) filled the 40
## places of the list first come first served, and no real player was listed or could be invited.
func _lobby_announce() -> void:
	var me := _phone(0)
	var real := _phone(1)
	var friend := _phone(2)
	var now := Cloud.unix_ms()
	# 1. Forty made-up players, then a real one.
	for i in 40:
		var f := _fake("ghost%d" % i)
		_hear(me, {"t": "hi", "id": f[0], "pk": f[1], "name": "GHOST%d" % i, "bundle": "default"})
		_hear(me, {"t": "hi", "id": f[0], "pk": f[1], "name": "GHOST%d" % i, "bundle": "default", "ts": now, "sig": "AAAA"})
	_check(me.peers.is_empty(), "made-up lobby announces list nobody (%d listed)" % me.peers.size())
	var hi := real.hello_msg()
	_check(hi.has("sig") and hi.has("ts") and Cloud.verify_signed(String(hi.pk),
		Cloud.hello_text(real.my_id, String(hi.name), String(hi.bundle), false, int(hi.ts)), String(hi.sig)),
		"a lobby announce is signed by its sender's key, with its time")
	_hear(me, hi)
	_check(me.peers.has(real.my_id) and me.invite(real.my_id), "the real player is listed and can be challenged")
	me.cancel_invite(false)
	# 2. A signature of another key, a changed name, a changed flag: not this player's announce.
	var other := _phone(3)
	var forged := other.hello_msg()
	forged["id"] = friend.my_id
	forged["pk"] = friend._pk_pem
	_hear(me, forged)
	_check(not me.peers.has(friend.my_id), "an announce signed by another key lists nobody")
	var renamed := real.hello_msg()
	renamed["name"] = "ADMIN"
	_hear(me, renamed)
	_check(String(me.peers[real.my_id].name) != "ADMIN", "a signed announce with another name put in is not taken")
	var flagged := real.hello_msg()
	flagged["im"] = true
	_hear(me, flagged)
	_check(not me.peer_in_match(real.my_id), "nor one with the IN A MATCH flag put in")
	# 3. Played again: the same announce refreshes nothing, an older one neither; one from another
	# day is refused before any signature check.
	var first := real.hello_msg()
	_hear(me, first)
	me.peers[real.my_id]["seen"] = 5
	_hear(me, first)
	_hear(me, hi)
	_check(int(me.peers[real.my_id].seen) == 5, "an announce played again does not keep a player listed")
	var old_ts := now - Cloud.HELLO_WINDOW_MS - 5000
	var old_one := real.hello_msg()
	old_one["ts"] = old_ts
	old_one["sig"] = real._sign(Cloud.hello_text(real.my_id, String(old_one.name), String(old_one.bundle), false, old_ts))
	me.peers.erase(real.my_id)
	me._on_lobby(old_one)
	_check(me._hi_new.is_empty() and me._hi_known.is_empty(), "an announce recorded long ago is refused before its signature is looked at")
	old_one["ts"] = now
	_hear(me, old_one)
	_check(not me.peers.has(real.my_id), "and its time cannot be changed")
	_hear(me, real.hello_msg())
	_check(me.peers.has(real.my_id), "the player's next announce lists them again")
	# 4. A flood of well-formed made-up announces: a few signature checks a frame, a bounded queue,
	# and the real player still gets in.
	me.peers.clear()
	for i in 500:
		var f := _fake("flood%d" % i)
		me._on_lobby({"t": "hi", "id": f[0], "pk": f[1], "name": "F", "bundle": "default", "ts": now, "sig": "A".repeat(344)})
	_check(me._hi_new.size() == Cloud.HELLO_QUEUE_MAX and me._hi_known.is_empty(),
		"a flood of announces waits in a bounded queue (%d)" % me._hi_new.size())
	me._tick_hellos()
	_check(me._hi_new.size() == Cloud.HELLO_QUEUE_MAX - Cloud.HELLO_PER_FRAME, "a frame checks only a few signatures")
	Game.add_friend(friend.my_id, "BESTIE")
	me._on_lobby(friend.hello_msg())
	_check(me._hi_known.size() == 1, "a friend's announce does not wait behind strangers'")
	me._tick_hellos()
	_check(me.peers.has(friend.my_id), "a friend is listed in the middle of a flood")
	for i in 40:
		me._tick_hellos()
	_check(me._hi_new.is_empty() and me.peers.size() == 1, "the flood lists nobody")
	# 5. The places: strangers share MAX_PEERS, a friend always fits, a player with a signed card
	# takes an unknown one's place, an unknown one waits for a free place.
	me.peers.clear()
	for i in Cloud.MAX_PEERS:
		me.peers[("%02d" % i).repeat(16)] = {"name": "S%d" % i, "bundle": "default", "pk": "", "seen": Time.get_ticks_msec() + i, "im": false}
	_hear(me, real.hello_msg())
	_check(not me.peers.has(real.my_id) and me.peers.size() == Cloud.MAX_PEERS, "a full list takes no further stranger")
	me.peers.erase(friend.my_id)
	_hear(me, friend.hello_msg())
	_check(me.peers.has(friend.my_id) and me.peers.size() == Cloud.MAX_PEERS + 1, "a friend is listed on top of a full list")
	me.directory[real.my_id] = {"name": "REAL", "ts": 1}
	_hear(me, real.hello_msg())
	_check(me.peers.has(real.my_id) and not me.peers.has("00".repeat(16)) and me.peers.size() == Cloud.MAX_PEERS + 1,
		"a player this phone holds a card of takes the place of the unknown one heard longest ago")
	me.directory.clear()
	# 6. What an older build sends (no signature) is not listed, and what this one sends an older
	# build reads as before (the fields it knows are unchanged).
	me.peers.clear()
	var old_build := real.hello_msg()
	old_build.erase("sig")
	old_build.erase("ts")
	_hear(me, old_build)
	_check(not me.peers.has(real.my_id), "an announce without a signature (an older build's) is not listed")
	hi = real.hello_msg()
	_check(String(hi.t) == "hi" and String(hi.id) == String(hi.pk).sha256_text().left(32) and hi.has("name") and hi.has("bundle"),
		"an older build finds the fields it reads in a signed announce")
	Game.profile.friends.erase(friend.my_id)
	for c: Cloud in [me, real, friend, other]:
		c.free()


## A solo "gseek" of the phone `p` as it would publish it: `saw` entries are a leader's id followed
## by the word that leader said.
func _gseek(p: Cloud, saw: Array, word: String, ts: int) -> PackedByteArray:
	var m := [[p.my_id, "P", "default"]]
	return JSON.stringify({"t": Cloud.GSEEK_KIND, "id": p.my_id, "pk": p._pk_pem, "m": m, "saw": saw, "c": word, "ts": ts,
		"sig": p._sign(Cloud.gseek_text(p.my_id, 2, m, saw, word, ts))}).to_utf8_buffer()


## One round of the DUO search between `phones`: each says its "gseek" and every other hears it.
func _mm_round(phones: Array) -> void:
	for p: RecordingCloud in phones:
		p._tick_mm(Cloud.MM_SEEK_S + 0.1, Time.get_ticks_msec())
	for p: RecordingCloud in phones:
		for raw: PackedByteArray in p.take_raw(Cloud.ROOT + "/mm/g2"):
			for q: RecordingCloud in phones:
				if q != p:
					q._on_gseek(raw)


## S-04: the DUO / SQUAD search. One made-up "gseek" with an id below the real host's (the hash of
## any text) that named the host in "saw" made every real unit wait for a "gmatch" that never came.
func _group_search() -> void:
	var all: Array = []
	for i in 5:
		all.append(_phone(i))
	all.sort_custom(func(a: Cloud, b: Cloud) -> bool: return a.my_id < b.my_id)
	var low: RecordingCloud = all[0]         # (a real key with the lowest id: the unit that stays silent)
	var me: RecordingCloud = all[1]
	var others: Array = all.slice(2)
	var four: Array = [me] + others
	var topic := Cloud.ROOT + "/mm/g2"
	# 1. Four real solo players search DUO; a made-up unit with a lower id names the host.
	for p: RecordingCloud in four:
		p.group_start(2)
	_mm_round(four)
	me._tick_mm(Cloud.MM_SEEK_S + 0.1, Time.get_ticks_msec())
	var said: Dictionary = me.take(topic)[-1]
	_check(said.has("sig") and said.has("ts") and Cloud.verify_signed(me._pk_pem,
		Cloud.gseek_text(me.my_id, 2, said.m, said.saw, String(said.c), int(said.ts)), String(said.sig)),
		"a searching unit's \"gseek\" is signed by its leader's key")
	# (a build up to 1.11.0 takes only "gseek": it would count this unit's players as found and
	# never be matched with them; under its own kind it does not hear this search at all)
	_check(String(said.t) == Cloud.GSEEK_KIND and Cloud.GSEEK_KIND != "gseek", "and goes out under a kind older builds do not take for theirs")
	var old_kind := said.duplicate()
	old_kind["t"] = "gseek"
	var third: RecordingCloud = others[0]
	var heard_before: int = (third._mm.units as Dictionary).size()
	(third._mm.units as Dictionary).erase(me.my_id)
	(third._mm.last as Dictionary).erase(me.my_id)
	third._on_gseek(JSON.stringify(old_kind).to_utf8_buffer())
	_check(not (third._mm.units as Dictionary).has(me.my_id) and heard_before > 0, "an older build's kind of \"gseek\" is not heard here either")
	third._on_gseek(JSON.stringify(said).to_utf8_buffer())
	var ghost := _fake("lowunit", me.my_id)
	me._on_gseek(JSON.stringify({"t": Cloud.GSEEK_KIND, "id": ghost[0], "pk": ghost[1], "m": [[ghost[0], "X", "default"]],
		"saw": [me.my_id]}).to_utf8_buffer())
	me._on_gseek(JSON.stringify({"t": Cloud.GSEEK_KIND, "id": ghost[0], "pk": ghost[1], "m": [[ghost[0], "X", "default"]],
		"saw": [me.my_id + String(me._mm.c)], "c": "abcd", "ts": Cloud.unix_ms(), "sig": "A".repeat(344)}).to_utf8_buffer())
	_check(not (me._mm.units as Dictionary).has(ghost[0]), "a made-up searching unit is not heard")
	_mm_round(four)
	_mm_round(four)
	_check((me._mm.units as Dictionary).size() == 3 and not (me._mm.pending as Dictionary).is_empty() and me.search_found == 4,
		"the lowest real unit makes the match (units %d, found %d)" % [(me._mm.units as Dictionary).size(), me.search_found])
	_check(me.take(Cloud.ROOT + "/u/" + String(others[0].my_id)).size() == 1, "its \"gmatch\" goes to each other unit")
	# 2. A real unit with a lower id that hears this one and never sends its "gmatch".
	for p: RecordingCloud in four:
		p.group_search_stop()
		p.sent.clear()
		p._buckets.clear()
		p.group_start(2)
	_mm_round(four)
	_mm_round(four)
	(me._mm.pending as Dictionary).clear()   # (the match it offered meanwhile is not what this case is about)
	var ts := Cloud.unix_ms()
	me._on_gseek(_gseek(low, [me.my_id + String(me._mm.c)], "0a0a0a0a", ts))
	_check(me._mm_hears(low.my_id), "a signed \"gseek\" that carries this search's word: that unit hears this one")
	me._tick_mm(0.1, Time.get_ticks_msec())
	_check((me._mm.pending as Dictionary).is_empty() and String(me._mm.wait_id) == low.my_id, "a lower unit that hears this one decides: its \"gmatch\" is waited for")
	me._mm.wait_ms = int(me._mm.wait_ms) - Cloud.MM_DECIDE_MS - 1
	me._tick_mm(0.1, Time.get_ticks_msec())
	_check((me._mm.snub as Dictionary).has(low.my_id), "one that stays silent is skipped")
	me._tick_mm(0.1, Time.get_ticks_msec())
	_check(not (me._mm.pending as Dictionary).is_empty(), "and the next lowest unit makes the match: a silent host does not hold the search")
	var first_end := int(me._mm.snub[low.my_id])
	me._mm_snub(low.my_id, Time.get_ticks_msec())
	_check(int(me._mm.snub[low.my_id]) - first_end >= Cloud.MM_SNUB_MS - 100, "skipped again, it is skipped twice as long")
	# 3. A recorded "gseek" (of the search before, with that search's word) in a new search.
	var recorded := _gseek(low, [me.my_id + String(me._mm.c)], "0a0a0a0a", ts + 5)
	for p: RecordingCloud in four:
		p.group_search_stop()
		p.sent.clear()
		p._buckets.clear()                   # (the searches of this test follow each other within the same second)
		p.group_start(2)
	me._on_gseek(recorded)
	_check((me._mm.units as Dictionary).has(low.my_id) and not me._mm_hears(low.my_id), "a recorded \"gseek\" does not carry the new search's word")
	_mm_round(four)
	_mm_round(four)
	me._tick_mm(0.1, Time.get_ticks_msec())
	_check(not (me._mm.pending as Dictionary).is_empty() and me.search_found == 4, "it neither decides nor is counted: the match is made")
	var word_then := String(me._mm.units[low.my_id].c) if (me._mm.units as Dictionary).has(low.my_id) else ""
	me._on_gseek(_gseek(low, [me.my_id + String(me._mm.c)], "0b0b0b0b", ts + 4))
	_check(word_then == "0a0a0a0a" and String(me._mm.units[low.my_id].c) == "0a0a0a0a", "a \"gseek\" older than the unit's last is not taken")
	# 4. A flood of well-formed made-up units costs a bounded number of signature checks.
	for i in 100:
		var f := _fake("mmflood%d" % i)
		me._on_gseek(JSON.stringify({"t": Cloud.GSEEK_KIND, "id": f[0], "pk": f[1], "m": [[f[0], "F", "default"]], "saw": [], "c": "ffff",
			"ts": ts, "sig": "A".repeat(344)}).to_utf8_buffer())
	_check(float(me._buckets["gseek"][0]) < 1.0 and (me._mm.units as Dictionary).size() <= 4, "a flood of made-up units uses up its own small budget and lists none")
	# 5. A full table: a unit that hears this one takes the place of one that does not.
	(me._mm.pending as Dictionary).clear()
	(me._mm.units as Dictionary).clear()
	for i in Cloud.MM_UNITS_MAX:
		var id := ("%02d" % i).repeat(16)
		me._mm.units[id] = {"m": [{"id": id, "name": "G", "bundle": "default"}], "pk": "", "saw": {}, "c": "", "ms": Time.get_ticks_msec() + i}
	me._buckets.erase("gseek")
	var o: RecordingCloud = others[0]
	ts = Cloud.unix_ms() + 1000              # (later than what that unit said in the rounds above)
	me._on_gseek(_gseek(o, [], "0c0c0c0c", ts))
	_check(not (me._mm.units as Dictionary).has(o.my_id), "a full table takes no unit that does not hear this one")
	me._on_gseek(_gseek(o, [me.my_id + String(me._mm.c)], "0c0c0c0c", ts + 1))
	_check((me._mm.units as Dictionary).has(o.my_id) and (me._mm.units as Dictionary).size() == Cloud.MM_UNITS_MAX
		and not (me._mm.units as Dictionary).has("00".repeat(16)), "one that hears it takes the place of the stalest that does not")
	# 6. A full table of units that all hear this one (made-up ones, each with a real key of its own,
	# can): a stranger's unit still waits outside, a friend's takes the place of one with nobody this
	# phone knows in it.
	(me._mm.units as Dictionary).clear()
	for i in Cloud.MM_UNITS_MAX:
		var id := ("%02d" % (i + 40)).repeat(16)
		me._mm.units[id] = {"m": [{"id": id, "name": "G", "bundle": "default"}], "pk": "", "saw": {me.my_id: String(me._mm.c)},
			"c": "", "ms": Time.get_ticks_msec() + i}
	me._buckets.erase("gseek")
	var stranger: RecordingCloud = others[1]
	var pal: RecordingCloud = others[2]
	Game.add_friend(pal.my_id, "PAL")
	ts = Cloud.unix_ms() + 2000
	me._on_gseek(_gseek(stranger, [me.my_id + String(me._mm.c)], "0d0d0d0d", ts))
	_check(not (me._mm.units as Dictionary).has(stranger.my_id), "a full table of units that hear this one takes no stranger's unit")
	me._on_gseek(_gseek(pal, [me.my_id + String(me._mm.c)], "0e0e0e0e", ts))
	_check((me._mm.units as Dictionary).has(pal.my_id) and (me._mm.units as Dictionary).size() == Cloud.MM_UNITS_MAX,
		"a friend's unit takes the place of one with nobody this phone knows in it")
	Game.profile.friends.erase(pal.my_id)
	for p: RecordingCloud in all:
		p.group_search_stop()
		p.free()


## The leader `lead` invites `who` (a friend, in the lobby), who accepts and is let in.
func _join_group(lead: RecordingCloud, who: RecordingCloud, others: Array) -> void:
	_hear(lead, who.hello_msg())
	lead.group_invite(who.my_id)
	for d: Dictionary in lead.take(Cloud.ROOT + "/u/" + who.my_id):
		who._inbox_budget = 8.0
		who._on_inbox(d)
	who.answer_group_invite(true)
	var room := Cloud.ROOT + "/g/" + String(lead._grp.gid)
	who._tick_group(0.1, Time.get_ticks_msec())
	for raw: PackedByteArray in who.take_raw(room):
		lead._on_group(raw)
	for raw: PackedByteArray in lead.take_raw(room):
		for m: RecordingCloud in [who] + others:
			m._on_group(raw)


## S-07 (groups): the group room's keys are shared by every member and a packet names its own
## sender, so any member could speak as the leader: REMOVE someone, DISBAND, rewrite the roster,
## START a match into keys of its own, or silence the leader with one packet with a huge counter.
func _group_leader() -> void:
	var lead := _phone(0)
	var mate := _phone(1)
	var bad := _phone(2)
	var ring := func(_n: String) -> void: pass
	for c: RecordingCloud in [lead, mate, bad]:
		c.group_invited.connect(ring)
	Game.add_friend(lead.my_id, "LEAD")
	Game.add_friend(mate.my_id, "MATE")
	Game.add_friend(bad.my_id, "BAD")
	Game.team_size = 4
	_join_group(lead, mate, [])
	_join_group(lead, bad, [mate])
	_check(mate.in_group() and (mate.group.members as Array).size() == 3 and String(mate._grp.lpk) == lead._pk_pem
		and (bad.group.members as Array).size() == 3, "a group of three: the members hold the leader's key from its signed invite")
	var gid := String(lead._grp.gid)
	var room := Cloud.ROOT + "/g/" + gid
	var n := Cloud._group_seq0() * 4         # (far above the leader's own counter)
	# 1. The member `bad` speaks as the leader.
	mate._on_group(bad._seal({"k": "gkick", "id": mate.my_id}, lead.my_id, n, bad._grp.aes, bad._grp.mac))
	_check(mate.in_group(), "a REMOVE a member made up in the leader's name removes nobody")
	mate._on_group(bad._seal({"k": "gend"}, lead.my_id, n + 1, bad._grp.aes, bad._grp.mac))
	_check(mate.in_group(), "nor does a made-up DISBAND end the group")
	var fake_roster := lead._roster_msg()
	fake_roster.erase("sg")
	fake_roster["members"] = NetGroup.pack_members([{"id": lead.my_id, "name": "LEAD", "bundle": "default", "team": 0, "slot": 0},
		{"id": mate.my_id, "name": "MATE", "bundle": "default", "team": 0, "slot": 1}])
	mate._on_group(bad._seal(fake_roster, lead.my_id, n + 2, bad._grp.aes, bad._grp.mac))
	_check((mate.group.members as Array).size() == 3, "a made-up roster changes nothing")
	var aes := Marshalls.raw_to_base64(Crypto.new().generate_random_bytes(32))
	mate._on_group(bad._seal({"k": "gstart", "room": "ab".repeat(16), "aes": aes, "mac": aes, "size": 2, "host": bad.my_id,
		"roster": NetGroup.pack_roster(NetGroup.match_roster(mate.group.members))}, lead.my_id, n + 3, bad._grp.aes, bad._grp.mac))
	_check(not mate.session_multi, "a made-up START takes nobody into a match")
	# ... with a real signature of the leader's taken from another message: not this message's.
	lead._group_roster()
	var real_raw: PackedByteArray = lead.take_raw(room)[-1]
	var real: Dictionary = lead._unseal(real_raw, lead._grp.aes, lead._grp.mac)
	mate._on_group(bad._seal({"k": "gend", "sg": String(real.sg)}, lead.my_id, int(real.n), bad._grp.aes, bad._grp.mac))
	_check(mate.in_group(), "the leader's signature of one message does not sign another")
	# 2. The leader's own messages still count after the made-up counters, and only once.
	mate._on_group(real_raw)
	_check(int(mate._grp.their[lead.my_id]) == int(real.n), "the real leader is heard after made-up packets with huge counters")
	lead.set_group_mode("lonewolf", 2)
	var changed: PackedByteArray = lead.take_raw(room)[-1]
	mate._on_group(changed)
	_check(int(mate.group.size) == 2, "the leader's signed roster is taken")
	lead.set_group_mode("lonewolf", 4)
	mate._on_group(lead.take_raw(room)[-1])
	mate._on_group(changed)
	_check(int(mate.group.size) == 4, "a recorded roster of the leader's, played again, is not")
	# 3. The leader's REMOVE, signed, works.
	lead.kick_from_group(bad.my_id)
	for raw: PackedByteArray in lead.take_raw(room):
		if not bad._grp.is_empty():
			bad._on_group(raw)
		mate._on_group(raw)
	_check(not bad.in_group() and mate.in_group() and (mate.group.members as Array).size() == 2, "the leader's own REMOVE removes the member")
	# 4. A group whose leader does not sign (a build up to 1.11.0): its messages count as before.
	mate._grp.lpk = ""
	var plain := lead._roster_msg()
	plain.erase("sg")
	plain["size"] = 2
	mate._on_group(lead._seal(plain, lead.my_id, Cloud._group_seq0() * 8, lead._grp.aes, lead._grp.mac))
	_check(int(mate.group.size) == 2, "an older leader's unsigned roster is still taken by its members")
	for id: String in [lead.my_id, mate.my_id, bad.my_id]:
		Game.profile.friends.erase(id)
	for c: RecordingCloud in [lead, mate, bad]:
		c.free()


## S-07 (groups), the members: every member holds the room's keys and a packet names its own
## sender, so a member could make the leader drop another member (its EXIT GROUP), silence it with
## one packet carrying a huge counter (its real beats then look replayed, and the leader drops it
## as silent), or chat in its name.
func _group_members() -> void:
	var lead := _phone(0)
	var mate := _phone(1)
	var bad := _phone(2)
	var ring := func(_n: String) -> void: pass
	for c: RecordingCloud in [lead, mate, bad]:
		c.group_invited.connect(ring)
	Game.add_friend(lead.my_id, "LEAD")
	Game.add_friend(mate.my_id, "MATE")
	Game.add_friend(bad.my_id, "BAD")
	Game.team_size = 4
	_join_group(lead, mate, [])
	_join_group(lead, bad, [mate])
	for c: RecordingCloud in [lead, mate, bad]:
		for o: RecordingCloud in [lead, mate, bad]:
			if c != o:
				_hear(c, o.hello_msg())          # (all three in the lobby: each one's signed announce)
	var room := Cloud.ROOT + "/g/" + String(lead._grp.gid)
	var aes: PackedByteArray = bad._grp.aes
	var mac: PackedByteArray = bad._grp.mac
	var n := Cloud._group_seq0() * 4         # (far above the members' own counters)
	lead._on_group(bad._seal({"k": "gleave"}, mate.my_id, n, aes, mac))
	_check((lead.group.members as Array).size() == 3, "a member's made-up EXIT GROUP in another member's name drops nobody")
	lead._on_group(bad._seal({"k": "gbeat"}, mate.my_id, n + 1, aes, mac))
	mate._group_send({"k": "gbeat"})
	var beat: PackedByteArray = mate.take_raw(room)[-1]
	lead._on_group(beat)
	var real_n := int(lead._unseal(beat, aes, mac).n)
	_check(int((lead._grp.their as Dictionary).get(mate.my_id, -1)) == real_n,
		"the real member's beat is heard after a made-up one with a huge counter in its name")
	var chats := [0]
	lead.group_chat_changed.connect(func() -> void: chats[0] += 1)
	lead._on_group(bad._seal({"k": "gchat", "x": "HI ITS MATE", "ts": 1}, mate.my_id, n + 3, aes, mac))
	_check(chats[0] == 0 and int((lead._grp.their as Dictionary).get(mate.my_id, -1)) == real_n,
		"nor does a member's made-up chat line in another's name count")
	# The member's own EXIT GROUP, signed, still drops it.
	mate.leave_group()
	for raw: PackedByteArray in mate.take_raw(room):
		lead._on_group(raw)
	_check((lead.group.members as Array).size() == 2, "a member's own EXIT GROUP drops it")
	# A member of an older build signs nothing (and its announce was not listed): it counts as before.
	lead.peers.erase(bad.my_id)
	(lead._grp.get("msk", {}) as Dictionary).erase(bad.my_id)
	lead._on_group(bad._seal({"k": "gbeat"}, bad.my_id, n * 2, aes, mac))
	_check(int((lead._grp.their as Dictionary).get(bad.my_id, -1)) == n * 2, "an older member's unsigned beat still counts")
	# ... nor when it is a FRIEND listed from its unsigned announce (_old_friend_hello): that lists
	# its key, but not as one it signs with.
	var plain_hi := bad.hello_msg()
	plain_hi.erase("ts")
	plain_hi.erase("sig")
	lead._hello_signers.erase(bad.my_id)
	_hear(lead, plain_hi)
	lead._on_group(bad._seal({"k": "gbeat"}, bad.my_id, n * 2 + 1, aes, mac))
	_check(lead.peers.has(bad.my_id) and int((lead._grp.their as Dictionary).get(bad.my_id, -1)) == n * 2 + 1,
		"an older member's unsigned beat still counts when it is a friend listed from its unsigned announce")
	for id: String in [lead.my_id, mate.my_id, bad.my_id]:
		Game.profile.friends.erase(id)
	for c: RecordingCloud in [lead, mate, bad]:
		c.free()


## The group's voice topic: sealed with the group's keys too, a frame naming its own sender, so a
## member could speak there in another member's name, or silence it with one frame carrying a huge
## counter.
func _group_voice() -> void:
	var lead := _phone(0)
	var mate := _phone(1)
	var bad := _phone(2)
	var ring := func(_n: String) -> void: pass
	for c: RecordingCloud in [lead, mate, bad]:
		c.group_invited.connect(ring)
	Game.add_friend(lead.my_id, "LEAD")
	Game.add_friend(mate.my_id, "MATE")
	Game.add_friend(bad.my_id, "BAD")
	Game.team_size = 4
	_join_group(lead, mate, [])
	_join_group(lead, bad, [mate])
	var all := [lead, mate, bad]
	for c: RecordingCloud in all:
		for o: RecordingCloud in all:
			if c != o:
				_hear(c, o.hello_msg())
	var room := Cloud.ROOT + "/g/" + String(lead._grp.gid)
	var now := Time.get_ticks_msec()
	for i in 3:                              # (each one's frame: its voice keys go out, everyone hears them)
		for c: RecordingCloud in all:
			c._tick_group(0.1, now + 700 * i)
		for c: RecordingCloud in all:
			for raw: PackedByteArray in c.take_raw(room):
				for o: RecordingCloud in all:
					if o != c:
						o._on_group(raw)
	_check((lead._grp.get("vi", {}) as Dictionary).has(mate.my_id) and (mate._grp.get("vi", {}) as Dictionary).has(lead.my_id)
			and (bad._grp.get("vi", {}) as Dictionary).has(mate.my_id),
		"the members of a group give each other keys for the voice topic (a signed \"gvk\")")
	var heard := []
	lead.voice_from.connect(func(_fr: PackedByteArray, from: String, _m: bool) -> void: heard.append(from))
	var frame := PackedByteArray([1, 0, 0, 0])
	frame.resize(104)
	var aes: PackedByteArray = bad._grp.aes
	var mac: PackedByteArray = bad._grp.mac
	var n := Cloud._group_seq0() * 4
	lead._on_group_voice(bad._seal({"k": "gv", "a": Marshalls.raw_to_base64(frame)}, mate.my_id, n, aes, mac))
	_check(heard.is_empty(), "a member's made-up voice frame in another member's name is not played")
	var before := heard.size()
	_check(mate.send_group_voice(frame), "a member speaks on the group's voice topic")
	for raw: PackedByteArray in mate.take_raw(room + "/v"):
		lead._on_group_voice(raw)
	_check(heard.size() == before + 1 and heard[-1] == mate.my_id,
		"the real member is heard after a made-up frame with a huge counter in its name (%s)" % str(heard))
	# A member that gave no key (a build up to 1.11.0) is heard as before.
	(lead._grp.get("vi", {}) as Dictionary).erase(bad.my_id)
	lead._on_group_voice(bad._seal({"k": "gv", "a": Marshalls.raw_to_base64(frame)}, bad.my_id, n * 2, aes, mac))
	_check(heard.has(bad.my_id), "an older member's untagged frame is still played")
	for id: String in [lead.my_id, mate.my_id, bad.my_id]:
		Game.profile.friends.erase(id)
	for c: RecordingCloud in all:
		c.free()


## A 1 vs 1 "seek" of the phone `p` as it would publish it.
func _seek(p: Cloud, saw: Array, word: String, ts: int) -> PackedByteArray:
	return JSON.stringify({"t": Cloud.SEEK_KIND, "id": p.my_id, "pk": p._pk_pem, "saw": saw, "c": word, "ts": ts,
		"sig": p._sign(Cloud.seek_text(p.my_id, 0, saw, word, ts))}).to_utf8_buffer()


## S-15: QUICK MATCH. A made-up "seek" (any id above this phone's, naming it in "saw") made this
## phone send a quick challenge and wait 25 s for an answer that never came, over and over.
func _quick_match() -> void:
	var a := _phone(0)
	var b := _phone(1)
	var me: RecordingCloud = a if a.my_id < b.my_id else b       # (the lower id challenges)
	var other: RecordingCloud = b if me == a else a
	var seen := []
	me.seeker_seen.connect(func(id: String, saw: Array) -> void: seen.append([id, saw.has(me.my_id)]))
	me.seek_start()
	me.send_seek([])
	var mine: Dictionary = me.take(Cloud.SEEK_TOPIC)[-1]
	_check(mine.has("sig") and Cloud.verify_signed(me._pk_pem, Cloud.seek_text(me.my_id, 0, mine.saw, String(mine.c), int(mine.ts)), String(mine.sig)),
		"a searching phone's \"seek\" is signed by its key")
	# 1. Made-up seekers that name this phone.
	var ghost := "f".repeat(32)
	me._on_seek(JSON.stringify({"t": Cloud.SEEK_KIND, "id": ghost, "saw": [me.my_id]}).to_utf8_buffer())
	me._on_seek(JSON.stringify({"t": Cloud.SEEK_KIND, "id": ghost, "pk": "x", "saw": [me.my_id + String(mine.c)], "c": "aaaa", "ts": Cloud.unix_ms(),
		"sig": "A".repeat(344)}).to_utf8_buffer())
	_check(seen.is_empty() and me.quick_seen.is_empty(), "a made-up seeker is not heard: nobody is challenged for it")
	# 2. A real seeker: it sees this phone NOW only with this search's word.
	var ts := Cloud.unix_ms()
	me._on_seek(_seek(other, [me.my_id + "00000000"], "0a0a0a0a", ts))
	_check(seen == [[other.my_id, false]], "a recorded \"seek\" (the word of another search) does not say it sees this phone now")
	me._on_seek(_seek(other, [me.my_id + String(mine.c)], "0a0a0a0a", ts + 1))
	_check(seen.size() == 2 and seen[1] == [other.my_id, true], "a signed \"seek\" with this search's word does")
	me._on_seek(_seek(other, [me.my_id + String(mine.c)], "0a0a0a0a", ts + 1))
	_check(seen.size() == 2, "the same \"seek\" played again is not heard twice")
	me.send_seek([other.my_id])
	var named: Dictionary = me.take(Cloud.SEEK_TOPIC)[-1]
	_check(named.saw == [other.my_id + "0a0a0a0a"], "this phone's \"seek\" names the seekers it heard with their words")
	_check(String(named.t) == Cloud.SEEK_KIND and Cloud.SEEK_KIND != "seek", "and goes out under a kind older builds do not take for theirs")
	# 3. A quick challenge waits QUICK_TIMEOUT_MS, a friend's INVITE_TIMEOUT_MS; the search tells
	# no answer from a decline.
	_hear(me, other.hello_msg())
	var answers := []
	me.invite_answered.connect(func(ok: bool, _who: String) -> void: answers.append([ok, me.invite_unanswered]))
	_check(me.invite(other.my_id, {"quick": true}), "the seeker, listed from its signed announce, is challenged")
	me._tick_invites(Time.get_ticks_msec() + Cloud.QUICK_TIMEOUT_MS - 500)
	_check(answers.is_empty(), "a quick challenge waits for its answer")
	me._tick_invites(Time.get_ticks_msec() + Cloud.QUICK_TIMEOUT_MS + 500)
	_check(answers == [[false, true]] and me.waiting_for() == "", "five seconds without an answer: the quick challenge is over (unanswered)")
	me.invite(other.my_id)
	me._tick_invites(Time.get_ticks_msec() + Cloud.QUICK_TIMEOUT_MS + 500)
	_check(answers.size() == 1 and me.waiting_for() != "", "a friend's challenge still waits for the person")
	me.cancel_invite(false)
	# A seeker that took the quick challenge ("acc") is no silent one: the room handshake that
	# follows has the long wait (a slow connection must not read as nobody there).
	me.take(Cloud.ROOT + "/u/" + other.my_id)
	other._buckets.clear()
	_hear(other, me.hello_msg())
	_check(me.invite(other.my_id, {"quick": true}), "challenged again")
	var quick_inv: Dictionary = me.take(Cloud.ROOT + "/u/" + other.my_id)[-1]
	other._inbox_budget = 8.0
	other.seeking = true
	other.quick_seen[me.my_id] = Time.get_ticks_msec()
	other._on_inbox(quick_inv)
	var accs := other.take(Cloud.ROOT + "/u/" + me.my_id)
	_check(accs.size() == 1 and String(accs[0].get("t", "")) == "acc", "the other seeker takes it by itself (%s)" % str(accs.map(func(m: Dictionary) -> String: return String(m.get("t", "")))))
	if not accs.is_empty():
		me._on_inbox(accs[0])
	me._tick_invites(Time.get_ticks_msec() + Cloud.QUICK_TIMEOUT_MS + 500)
	_check(answers.size() == 1 and me.waiting_for() != "", "once its \"acc\" came a quick challenge waits for the room, not five seconds")
	me._tick_invites(Time.get_ticks_msec() + Cloud.INVITE_TIMEOUT_MS + 500)
	_check(answers.size() == 2 and me.waiting_for() == "", "and still ends when the room never comes")
	other._leave_room()
	# A seeker that is not listed (the places for strangers are full, or a clock is off) is still
	# challenged after a while: its signed "seek" proves its key. Never a friend's kind of challenge.
	me.cancel_invite(false)
	me.peers.erase(other.my_id)
	_check(not me.invite(other.my_id, {"quick": true}), "a seeker just heard and not listed yet is not challenged (its announce may be on its way)")
	me._seek_heard[other.my_id]["ms0"] = Time.get_ticks_msec() - Cloud.SEEK_UNLISTED_MS - 1000
	_check(not me.invite(other.my_id), "a player who is not listed gets no ordinary challenge")
	me.take(Cloud.ROOT + "/u/" + other.my_id)
	_check(me.invite(other.my_id, {"quick": true}) and me.waiting_for() == "PLAYER", "heard long enough, it is challenged with its \"seek\"'s key")
	var by_seek := me.take(Cloud.ROOT + "/u/" + other.my_id)
	other._inbox_budget = 8.0
	if not by_seek.is_empty():
		other._on_inbox(by_seek[-1])
	accs = other.take(Cloud.ROOT + "/u/" + me.my_id)
	_check(accs.size() == 1 and String(accs[0].get("t", "")) == "acc", "and that seeker can read the challenge and takes it")
	other._leave_room()
	var nm := NetMatch.new()
	_check(nm.skip_ms(other.my_id, false) == NetMatch.SNUB_MS and nm.skip_ms(other.my_id, true) == NetMatch.SILENT_MS
		and nm.skip_ms(other.my_id, true) == NetMatch.SILENT_AGAIN_MS,
		"a seeker that said no is skipped 15 s; one that did not answer 60 s, then 5 min each time")
	nm.free()
	me.seek_stop()
	a.free()
	b.free()


## S-13: friend requests and answers in the inbox were not signed: an "fra" from anyone turned a
## request this phone had sent into a friendship, and an "frq" listed a request under any id and
## name (a text that is no key at all).
func _friend_inbox() -> void:
	var me := _phone(0)
	var star := _phone(1)
	Game.profile.friends = {}
	Game.profile.friend_out = {}
	Game.profile.friend_in = {}
	Game.settings.friend_requests = true
	# 1. This phone asked `star`; someone else says "yes" in its name.
	_hear(me, star.hello_msg())
	_check(me.request_friend(star.my_id), "a friend request goes out")
	var out := me.take(Cloud.ROOT + "/u/" + star.my_id)
	_check(out.size() == 1 and out[0].has("sig") and String(out[0].get("to", "")) == star.my_id
		and Cloud.verify_signed(me._pk_pem, Cloud.waiting_text("frq", me.my_id, star.my_id, int(out[0].ts)), String(out[0].sig)),
		"the request in the inbox is the signed one")
	me._inbox_budget = 8.0
	me._on_inbox({"t": "fra", "from": star.my_id, "name": "STAR"})
	_check(not Game.is_friend(star.my_id), "an unsigned \"yes\" makes nobody a friend")
	var now := int(Time.get_unix_time_from_system())
	me._on_inbox({"t": "fra", "from": star.my_id, "to": me.my_id, "name": "STAR", "pk": star._pk_pem, "ts": now,
		"sig": me._sign(Cloud.waiting_text("fra", star.my_id, me.my_id, now))})
	_check(not Game.is_friend(star.my_id), "nor one signed by another key")
	# 2. A request under a made-up id.
	var ghost := _fake("ghostfriend")
	me._on_inbox({"t": "frq", "from": ghost[0], "pk": ghost[1], "name": "ADMIN"})
	_check(me.friend_requests.is_empty(), "a request whose key is no key is not listed")
	# 3. The real thing: star's request to this phone, and its answer to this phone's request.
	star._inbox_budget = 8.0
	for d: Dictionary in out:
		star._on_inbox(d)
	_check(star.friend_requests.has(me.my_id), "the signed request is listed on the other phone")
	_hear(star, me.hello_msg())
	Game.profile.friends = {}                # (one profile for both phones here: star's ACCEPT adds its side)
	star.answer_friend(me.my_id, true)
	Game.profile.friends = {}
	Game.profile.friend_out = {star.my_id: {"name": "STAR", "t": now}}
	var yes := star.take(Cloud.ROOT + "/u/" + me.my_id)
	_check(yes.size() == 1 and String(yes[0].t) == "fra" and yes[0].has("sig"), "the answer in the inbox is signed too")
	me._inbox_budget = 8.0
	for d: Dictionary in yes:
		me._on_inbox(d)
	_check(Game.is_friend(star.my_id), "the signed \"yes\" makes them friends")
	Game.profile.friends = {}
	Game.profile.friend_out = {}
	Game.profile.friend_in = {}
	me.free()
	star.free()


## The code audit's finding 12: one shared budget answered every member's ping in a DUO / SQUAD
## match (1 a second, 3 at once): one member's pings used up the answers of all the others.
func _pong_per_sender() -> void:
	var host := RecordingCloud.new()
	host.my_id = "a".repeat(32)
	var noisy := "b".repeat(32)
	var quiet := "c".repeat(32)
	host._aes = Crypto.new().generate_random_bytes(32)
	host._mac = Crypto.new().generate_random_bytes(32)
	host._room = "ab".repeat(16)
	host._connected = true
	host.in_session = true
	host.session_multi = true
	host.is_host = true
	host.session_host_id = host.my_id
	host._multi = {"ids": {host.my_id: 0, noisy: 1, quiet: 2}, "seq": {}, "heard": {}, "live": {}, "ka": {}, "joined": {},
		"left": {}, "state_t": {}, "t0": 0}
	host.event_from.connect(func(_k: String, _d: Array, _f: String) -> void: pass)
	var topic := Cloud.ROOT + "/r/" + host._room
	for i in 20:
		host._on_room(host._seal({"k": "pi", "i": i}, noisy, i + 1, host._aes, host._mac))
	var to_noisy := host.take_raw(topic).size()
	host._on_room(host._seal({"k": "pi", "i": 7}, quiet, 1, host._aes, host._mac))
	var to_quiet: Array = host.take_raw(topic)
	_check(to_noisy == 2, "a member that floods pings gets two answers at once, then one a second (%d)" % to_noisy)
	_check(to_quiet.size() == 1 and String(host._unseal(to_quiet[0], host._aes, host._mac).get("to", "")) == quiet,
		"and the other member's ping is still answered")
	host.in_session = false
	host.session_multi = false
	host.free()


## The code audit's finding 17: a GROUP CODE ask could end in silence. The leader tapped ACCEPT
## after its own state had changed (a search, a room, a match): nothing went out, the leader saw
## nothing happen and the joiner waited out its time.
func _code_ask_answer() -> void:
	var lead := _phone(0)
	var joiner := _phone(1)
	Game.settings.challenges_from = Game.CHALLENGES_EVERYONE
	lead._want_lobby = true
	lead.set_code_join(false)
	var refused := joiner.join_group_code(lead.group_code())
	joiner._tick_code(0.1, Time.get_ticks_msec())
	var asks := joiner.take(Cloud.code_topic(lead.group_code()))
	_check(refused == "" and asks.size() == 1, "a join by code asks on the code's topic (%s)" % refused)
	if asks.is_empty():
		lead.free()
		joiner.free()
		return
	lead._on_code_ask(asks[0])
	_check(lead.code_asks.has(joiner.my_id), "with JOIN BY CODE off the leader is asked")
	lead.take(Cloud.ROOT + "/u/" + joiner.my_id)
	lead.seeking = true                      # (the leader started QUICK MATCH meanwhile)
	var answer := lead.answer_code_ask(joiner.my_id, true)
	var told := lead.take(Cloud.ROOT + "/u/" + joiner.my_id)
	_check(String(answer.get("t", "")) == "gno" and told.size() == 1 and String(told[0].get("t", "")) == "gno",
		"an ACCEPT that cannot go through any more tells the joiner no at once (%s)" % str(answer.get("t", "")))
	_check(LobbySocial.code_refusal_text(answer) == "YOU CANNOT TAKE PLAYERS IN RIGHT NOW" and LobbySocial.code_refusal_text({}) == "THE REQUEST RAN OUT"
		and LobbySocial.code_refusal_text({"t": "gno", "full": true}) == "THE GROUP IS FULL", "and the leader reads why nobody came in")
	joiner._inbox_budget = 8.0
	joiner.code_state = "waiting"
	joiner._on_inbox(told[0])
	_check(joiner.code_state == "said_no", "the joiner reads the answer instead of waiting")
	lead.seeking = false
	# A leader that was asked and then never answers: the joiner's wait ends with its own words.
	refused = joiner.join_group_code(lead.group_code())
	_check(refused == "" and not joiner._cjoin.is_empty(), "after a no the same code can be asked again (%s)" % refused)
	if joiner._cjoin.is_empty():
		lead.free()
		joiner.free()
		return
	joiner.code_state = "waiting"
	joiner._cjoin.t = Time.get_ticks_msec() - Cloud.CODE_ASK_WAIT_MS - 4000
	joiner._tick_code(0.1, Time.get_ticks_msec())
	_check(joiner.code_state == "no_answer" and LobbySocial.pad_text("no_answer") == "THE LEADER DID NOT ANSWER",
		"a leader that never answers: the joiner's keypad says so (%s)" % joiner.code_state)
	lead.free()
	joiner.free()


## S-16: the player id is the hash of the public key's TEXT, and the engine loads one key in many
## spellings: one key pair had as many ids as its owner liked, enough to grind an id that starts
## with somebody's 8-character friend code.
func _key_texts() -> void:
	var strict := Cloud.key_texts_strict
	Cloud.key_texts_strict = true
	var me := _phone(0)
	var real := _phone(1)
	var pk := real._pk_pem
	var body := pk.trim_prefix("-----BEGIN PUBLIC KEY-----\n").trim_suffix("-----END PUBLIC KEY-----\n")
	var one_line := body.replace("\n", "")
	var short_lines := ""
	for i in range(0, one_line.length(), 32):
		short_lines += one_line.substr(i, 32) + "\n"
	var spellings := {
		"text before the header": "note 1\n" + pk,
		"text after the footer": pk + "note 1\n",
		"blank lines at the end": pk + "\n\n",
		"no last newline": pk.trim_suffix("\n"),
		"CRLF line ends": pk.replace("\n", "\r\n"),
		"one long line": "-----BEGIN PUBLIC KEY-----\n" + one_line + "\n-----END PUBLIC KEY-----\n",
		"lines of 32": "-----BEGIN PUBLIC KEY-----\n" + short_lines + "-----END PUBLIC KEY-----\n",
		"spaces at line ends": pk.replace("\n", " \n"),
		"another exponent's end": pk.replace("IDAQAB\n", "IDAQAD\n"),
	}
	var text := "anything"
	var sig := real._sign(text)
	_check(Cloud.key_text_ok(pk) and Cloud.verify_signed(pk, text, sig), "a key's text as the game writes it is taken")
	var taken := []
	for how: String in spellings:
		var other := String(spellings[how])
		if Cloud.key_text_ok(other) or Cloud.verify_signed(other, text, sig):
			taken.append(how)
		# ... and the look-alike identity it would give (its id is the hash of that spelling):
		var hi := real.hello_msg()
		hi["pk"] = other
		hi["id"] = other.sha256_text().left(32)
		hi["sig"] = real._sign(Cloud.hello_text(String(hi.id), String(hi.name), String(hi.bundle), false, int(hi.ts)))
		_hear(me, hi)
		if me.peers.has(String(hi.id)):
			taken.append(how + " (listed)")
	_check(taken.is_empty(), "the same key in any other spelling is nobody's identity (%s)" % ", ".join(PackedStringArray(taken)))
	_check(not Cloud.key_text_ok("x".repeat(451)) and not Cloud.key_text_ok("") and not Cloud.key_text_ok(pk.to_lower()),
		"nor is a text that only has a key's length")
	var made_up := String(_fake("nobody")[1])
	_check(Cloud.key_text_ok(made_up) and not Cloud.verify_signed(made_up, text, sig),
		"a made-up text in a key's form passes the cheap test and no signature check")
	# The search by ID: the whole ID is kept, a start warns, several with one start warn louder.
	var id := real.my_id
	_check(LobbySocial.friend_query(" " + id + " ") == id.to_upper() and LobbySocial.friend_query("#" + Cloud.friend_code(id)) == Cloud.friend_code(id)
		and LobbyFriends._id_matches(id, LobbySocial.friend_query(id)), "the search box takes the whole 32-character ID")
	_check(LobbySocial.friend_query("wolf 7") == "WOLF 7" and not LobbySocial.is_id_query("WOLF 7") and not LobbySocial.is_id_query("ABCDEF1")
		and LobbySocial.id_search_hint("WOLF", 3) == "", "a name is searched as a name")
	_check(LobbySocial.id_search_hint(Cloud.friend_code(id), 1).begins_with("FOUND BY THE START OF THE ID ONLY")
		and LobbySocial.id_search_hint(Cloud.friend_code(id), 2).begins_with("SEVERAL PLAYERS")
		and LobbySocial.id_search_hint(id.to_upper(), 1) == "" and LobbySocial.id_search_hint(Cloud.friend_code(id), 0) == "",
		"a player found by the ID's start only is found with a warning, by the whole ID without")
	# The code and its 2ND PART (16 characters, 64 bits: no look-alike can be made for them) name
	# one player; ADD FRIEND asks first only for a shorter start (LobbyFriends.add_friend).
	var code16 := id.to_upper().left(16)
	_check(LobbySocial.id_part2(id) == id.to_upper().substr(8, 8) and LobbyFriends.part2_text(id) == "2ND PART:  " + id.to_upper().substr(8, 8)
		and LobbyFriends.part2_text("") == "2ND PART:  --------", "the 2ND PART of an ID is its characters 9 to 16")
	_check(LobbySocial.friend_query(Cloud.friend_code(id) + " " + LobbySocial.id_part2(id).to_lower()) == code16
		and LobbySocial.friend_query("dead beef") == "DEAD BEEF" and LobbySocial.id_search_hint(code16, 1) == ""
		and LobbySocial.id_search_hint(code16, 2).begins_with("SEVERAL PLAYERS"),
		"the code and its 2ND PART typed with a space are one ID, found with no warning (a short name stays a name)")
	_check(LobbySocial.id_needs_check(Cloud.friend_code(id), id) and LobbySocial.id_needs_check(id.to_upper().left(12), id)
		and not LobbySocial.id_needs_check(code16, id) and not LobbySocial.id_needs_check(id.to_upper(), id)
		and not LobbySocial.id_needs_check("WOLF", id) and not LobbySocial.id_needs_check("", id)
		and not LobbySocial.id_needs_check(Cloud.friend_code(me.my_id), id),
		"ADD FRIEND asks first for a player found by a start shorter than the code and its 2ND PART, only")
	var question := LobbySocial.id_check_text("NIGHTFOX", id)
	_check(question.begins_with("NIGHTFOX") and question.ends_with(LobbySocial.id_part2(id)), "the question names the player and shows the 2ND PART")
	Cloud.key_texts_strict = strict
	me.free()
	real.free()


## S-11: floods. Anyone can write to a phone's inbox and everything shared one budget, so the
## answer a phone waited for was lost behind strangers' messages; the table of budgets per sender
## only ever grew.
func _floods() -> void:
	var me := _phone(0)
	var real := _phone(1)
	Game.settings.challenges_from = Game.CHALLENGES_EVERYONE
	_hear(me, real.hello_msg())
	_hear(real, me.hello_msg())
	_check(me.invite(real.my_id), "a challenge goes out")
	var inv: Dictionary = me.take(Cloud.ROOT + "/u/" + real.my_id)[-1]
	real._on_inbox(inv)
	real.answer(false)
	var dec: Dictionary = real.take(Cloud.ROOT + "/u/" + me.my_id)[-1]
	# The inbox under a flood: 200 made-up messages, the budget is gone.
	for i in 200:
		me._on_inbox({"t": "inv", "from": String(_fake("flood%d" % (i % 4))[0]), "sec": "AAAA"})
	_check(float((me._buckets.get("in-ci", [9.0]) as Array)[0]) < 1.0,
		"a flood of challenges uses up the challenges' budget (Cloud.INBOX_CLASS)")
	var answered := [false]
	me.invite_answered.connect(func(_yes: bool, _who: String) -> void: answered[0] = true)
	me._on_inbox(dec)
	_check(answered[0] and me._outgoing.is_empty(), "the answer this phone waits for is still heard")
	# The table of budgets stays bounded, and an ask that does not know the code leaves no entry.
	for i in 3000:
		me._bucket("x%d" % i, 1.0, 2.0)
	_check(me._buckets.size() <= Cloud.BUCKETS_MAX, "the table of budgets is bounded (%d)" % me._buckets.size())
	me._buckets.clear()
	me._want_lobby = true
	for i in 6:
		var f := _fake("asker%d" % i)
		me._on_code_ask({"t": "gask", "from": f[0], "pk": f[1], "name": "X", "bundle": "default", "mac": "00".repeat(32)})
	var left := 0
	for k: String in me._buckets:
		left += 1 if k.begins_with("gc") and k != "gc" else 0
	_check(left == 0, "a GROUP CODE ask with a wrong tag leaves no budget of its own behind (%d)" % left)
	# A packet whose length says 300 kB (anyone can publish on the lobby topic) comes in pieces: it
	# is dropped as it comes, never kept whole, and the next packet is read as usual.
	var big := _mqtt_publish(Cloud.ROOT + "/lobby", PackedByteArray(), 300000)
	var most := 0
	me._rx.append_array(big)
	me._parse()
	for i in 3:
		var piece := PackedByteArray()
		piece.resize(100000)
		me._rx.append_array(piece)
		most = maxi(most, me._rx.size())
		me._parse()
		most = maxi(most, me._rx.size())
	me.peers.clear()
	me._rx.append_array(_mqtt_publish(Cloud.ROOT + "/lobby", JSON.stringify(real.hello_msg()).to_utf8_buffer()))
	me._parse()
	me._tick_hellos()
	_check(most <= 100000 + 16 and me.peers.has(real.my_id),
		"an oversized packet is dropped as it comes (at most %d bytes kept), the next one is read" % most)
	me.free()
	real.free()


## S-11: the inbox's budgets. Every kind from every sender shared one budget (4 a second): a flood
## of made-up challenges (an unsigned one costs a stranger nothing) dropped a friend's real
## challenge and every friend request with it. A friend has a budget of its own, and the rest share
## one per class, so the flood only drops made-up challenges.
func _inbox_classes() -> void:
	var me := _phone(0)
	var pal := _phone(1)
	var stranger := _phone(2)
	Game.settings.challenges_from = Game.CHALLENGES_EVERYONE
	Game.settings.friend_requests = true
	Game.profile.friends = {}
	Game.profile.friend_out = {}
	Game.profile.friend_in = {}
	_hear(me, pal.hello_msg())
	_hear(pal, me.hello_msg())
	_hear(stranger, me.hello_msg())
	Game.profile.friends = {pal.my_id: {"name": "PAL", "t": 0}}
	var shown := []
	me.invited.connect(func(who: String) -> void: shown.append(who))     # (a lobby listens: the popup)
	var decs := 0
	for i in 200:
		me._on_inbox({"t": "inv", "from": String(_fake("cflood%d" % (i % 4))[0]), "sec": "AAAA"})
	for m: Array in me.sent:
		decs += 1 if String(m[0]).begins_with(Cloud.ROOT + "/u/") else 0
	me.sent.clear()
	_check(decs <= 7, "made-up challenges are answered at most their budget's worth (%d of 200; 6 at once)" % decs)
	_check(pal.invite(me.my_id), "a friend's challenge goes out")
	me._on_inbox(pal.take(Cloud.ROOT + "/u/" + me.my_id)[-1])
	_check(shown.size() == 1 and String(me._incoming.get("id", "")) == pal.my_id, "a friend's challenge is heard through a flood of made-up ones")
	me.answer(false)
	me.sent.clear()
	_check(stranger.request_friend(me.my_id), "a stranger's friend request goes out")
	for d: Dictionary in stranger.take(Cloud.ROOT + "/u/" + me.my_id):
		me._on_inbox(d)
	_check(me.friend_requests.has(stranger.my_id), "a friend request is heard through a flood of made-up challenges")
	# The other way round: a flood of made-up friend requests leaves a stranger's challenge heard.
	me.friend_requests.clear()
	for i in 200:
		var f := _fake("rflood%d" % (i % 4))
		me._on_inbox({"t": "frq", "from": String(f[0]), "to": me.my_id, "name": "X", "pk": String(f[1]), "ts": 0, "sig": "AAAA"})
	me._buckets.erase("in-ci")     # (a few seconds after the first flood: the challenges' budget is full again)
	_hear(me, stranger.hello_msg())
	_check(stranger.invite(me.my_id), "a stranger's challenge goes out")
	me._on_inbox(stranger.take(Cloud.ROOT + "/u/" + me.my_id)[-1])
	_check(shown.size() == 2 and String(me._incoming.get("id", "")) == stranger.my_id, "a stranger's challenge is heard through a flood of made-up friend requests")
	me.answer(false)
	Game.profile.friends = {}
	Game.profile.friend_out = {}
	Game.profile.friend_in = {}
	me.free()
	pal.free()
	stranger.free()


## S-11 in rooms: a custom room's answers ("rin" / "rno" / "rwait" / "rend") shared the inbox's
## budget of everything else, so a flood of made-up messages lost the word of the host that holds a
## join (its room's match on: "rwait") and the join gave up, NO ROOM FOUND. The answer of the host a
## join is tied to now has a wide budget of its own (Cloud._inbox_waited). And the host away answered
## (and signed for) an ask under any made-up id that knew the password: now only the room's players at
## its START and the first AWAY_NEW others whose key loads, the room's players from a signing budget
## of their own (Cloud._on_room_ask_away).
func _room_answer_flood() -> void:
	var host := _phone(0)
	var guest := _phone(1)
	Game.profile.friends = {}
	Game.profile.friend_out = {}
	var code := host.open_room("2468", {"name": "HELD"}, "654329", 1, false)
	guest.join_room(code, "2468", {"id": host.my_id, "pk": host._pk_pem})      # (tied to its host, as a join from the list is)
	guest.join_state = "in"
	guest._host_reopens = true
	guest._join.started = true
	host.room_keep()                 # (the room's match starts on both: its host away in it)
	host.close_room()
	guest.room_keep()
	guest.leave_join()
	_check(guest.room_resume() and guest.room_waiting_host() and guest._peer_rank(host.my_id) < 2,
		"(the player who left the room's match asks its host, no friend of it, to be let back in)")
	host._on_publish(Cloud.ROOT + "/c/" + code, JSON.stringify({"t": "ask", "from": guest.my_id, "name": "GUEST", "bundle": "default",
		"pk": guest._pk_pem, "mac": guest._room_tag(guest._join.key, "ask", guest.my_id), "rv": RoomRules.TEXT_V, "an": String(guest._join.an)}).to_utf8_buffer())
	var said := host.take(Cloud.ROOT + "/u/" + guest.my_id)
	_check(said.size() == 1 and String(said[0].get("t", "")) == "rwait" and said[0].has("sig"), "the host away in the room's match answers: wait (signed)")
	if said.size() != 1:
		host.free()
		guest.free()
		return
	for i in 200:
		guest._on_inbox({"t": "zz", "from": "%032d" % (i % 8 + 1)})
	_check(guest._inbox_budget < 1.0, "a flood of made-up messages uses up the inbox's shared budget")
	_check(not guest._inbox_waited("rwait", "ab".repeat(16)), "... an answer under another id than the join's host has no budget of its own")
	guest._on_inbox(said[0])
	_check(guest.room_held() and guest.join_state == "asking", "the host's signed wait is still heard: it holds the player's join")
	var room_key := host._room_key(code, "2468")
	var ask_as := func(id: String, pk: String) -> void:
		host._inbox_budget = 8.0
		host._on_publish(Cloud.ROOT + "/c/" + code, JSON.stringify({"t": "ask", "from": id, "name": "X", "bundle": "default", "pk": pk,
			"mac": host._room_tag(room_key, "ask", id), "rv": RoomRules.TEXT_V, "an": "00ff00ff00ff00ff"}).to_utf8_buffer())
	var junk_pk := "-----BEGIN PUBLIC KEY-----\nnot a key\n-----END PUBLIC KEY-----\n"
	ask_as.call(junk_pk.sha256_text().left(32), junk_pk)
	var answered := 0
	for i in Cloud.AWAY_NEW + 2:
		var f := _fake("away%d" % i)
		ask_as.call(String(f[0]), String(f[1]))
		answered += host.take(Cloud.ROOT + "/u/" + String(f[0])).size()
	_check(host.take(Cloud.ROOT + "/u/" + junk_pk.sha256_text().left(32)).is_empty() and answered == Cloud.AWAY_NEW - 1,
		"the host away answers askers its room did not have up to AWAY_NEW (the player above one of them: %d made-up ids answered), none whose key does not load" % answered)
	var mate := _phone(2)
	(host.room_again.ids as Dictionary)[mate.my_id] = true      # (a player of the room at its START)
	host._buckets["rsig"] = [0.0, Time.get_ticks_msec()]        # (made-up asks used up the answers' signatures)
	ask_as.call(mate.my_id, mate._pk_pem)
	var to_mate := host.take(Cloud.ROOT + "/u/" + mate.my_id)
	_check(to_mate.size() == 1 and String(to_mate[0].get("t", "")) == "rwait" and to_mate[0].has("sig"),
		"... a player of the room at its START is answered all the same, signed from a budget of its own")
	mate.free()
	host.free()
	guest.free()


## An MQTT PUBLISH (QoS 0) of `payload` on `topic`; `say_len` > 0: a header that says that length
## (the bytes are the caller's to send).
func _mqtt_publish(topic: String, payload: PackedByteArray, say_len := 0) -> PackedByteArray:
	var tb := topic.to_utf8_buffer()
	var rest := PackedByteArray([tb.size() >> 8, tb.size() & 0xFF])
	rest.append_array(tb)
	rest.append_array(payload)
	var n := say_len if say_len > 0 else rest.size()
	var out := PackedByteArray([0x30])
	while true:
		var b := n % 128
		n /= 128
		out.append(b | (0x80 if n > 0 else 0))
		if n == 0:
			break
	out.append_array(rest)
	return out


## A member of an all-human match in `room` (its keys `aes`, `mac`, the roster `ids`: id -> slot),
## in session, with `got` collecting the events it hears ([event, sender]).
func _member(i: int, ids: Dictionary, host_id: String, room: String, aes: PackedByteArray, mac: PackedByteArray, got: Array) -> RecordingCloud:
	var p := _phone(i)
	p._aes = aes
	p._mac = mac
	p._room = room
	p.in_session = true
	p.session_multi = true
	p.session_host_id = host_id
	p.is_host = p.my_id == host_id
	p._multi = {"ids": ids.duplicate(), "seq": {}, "heard": {}, "live": {}, "ka": {}, "joined": {}, "left": {}, "state_t": {}, "t0": 0}
	p.event_from.connect(func(e: String, _d: Array, f: String) -> void: got.append([e, f]))
	return p


## Each phone's frame (its "mk" when due), then what each published in the match room reaches the others.
func _match_round(phones: Array, now: int) -> void:
	for p: RecordingCloud in phones:
		p._tick_room(0.016, now)
	_match_deliver(phones)


func _match_deliver(phones: Array) -> void:
	for p: RecordingCloud in phones:
		for raw: PackedByteArray in p.take_raw(Cloud.ROOT + "/r/" + p._room):
			for q: RecordingCloud in phones:
				if q != p:
					q._on_room(raw)


## S-07 for team matches: every member of an all-human match holds the same room keys and a packet
## names its own sender, so any member could end the match for all with the host's "bye", or
## silence the host with one packet carrying a huge counter.
func _team_senders() -> void:
	var c := Crypto.new()
	var aes := c.generate_random_bytes(32)
	var mac := c.generate_random_bytes(32)
	var room := c.generate_random_bytes(16).hex_encode()
	var ids := {}
	for i in 3:
		ids[_phone_id(i)] = i
	var host_id := _phone_id(0)
	var got_h := []
	var got_a := []
	var got_m := []
	var host := _member(0, ids, host_id, room, aes, mac, got_h)
	var a := _member(1, ids, host_id, room, aes, mac, got_a)
	var m := _member(2, ids, host_id, room, aes, mac, got_m)      # (the one that cheats)
	var all := [host, a, m]
	var now := Time.get_ticks_msec()
	for i in 4:
		_match_round(all, now + 600 * i)
	_check(a._mk().kin.has(host.my_id) and a._mk().kin.has(m.my_id) and host._mk().kin.has(a.my_id),
		"the members of a team match give each other pair keys (a signed \"mk\")")
	host._room_send({"k": "ev", "e": "hit", "d": [1]})
	_match_deliver(all)
	_check(got_a.has(["hit", host.my_id]) and got_m.has(["hit", host.my_id]), "the host's events still reach every member")
	# The cheat speaks in the host's name: its "bye", then a huge counter, sealed with the room keys.
	a._on_room(m._seal({"k": "ev", "e": "bye", "d": []}, host.my_id, 1 << 40, aes, mac))
	_check(a.in_session and a.session_multi and not (a._multi.left as Dictionary).has(host.my_id),
		"a member's made-up \"bye\" in the host's name does not end the match for another member")
	a._on_room(m._seal({"k": "ev", "e": "fake", "d": []}, host.my_id, 1 << 41, aes, mac))
	host._room_send({"k": "ev", "e": "hit2", "d": [2]})
	_match_deliver(all)
	_check(not got_a.has(["fake", host.my_id]) and got_a.has(["hit2", host.my_id]),
		"a packet with a huge counter in the host's name is not taken, and does not silence the host")
	host._on_room(m._seal({"k": "ev", "e": "bye", "d": []}, a.my_id, 1 << 40, aes, mac))
	_check(not (host._multi.left as Dictionary).has(a.my_id), "nor does a made-up \"bye\" in a member's name make the host drop it")
	# A recorded "mk" again changes nothing; the host comes back with new keys (an app restart).
	var host2 := _member(0, ids, host_id, room, aes, mac, got_h)
	host2._seq = host._seq + 1000        # (a phone that comes back continues from its saved counter)
	host.session_multi = false
	host.in_session = false
	var back := [host2, a, m]
	for p: RecordingCloud in back:
		p._buckets.clear()               # (five seconds later: every budget is full again)
	for i in 6:
		_match_round(back, now + 5000 + 600 * i)
	host2._room_send({"k": "ev", "e": "back", "d": [3]})
	_match_deliver(back)
	_check(got_a.has(["back", host.my_id]) and a._mk().kin.has(host.my_id) and host2._mk().kin.has(a.my_id),
		"a member that comes back with new keys is heard, and the pair keys are given again (%s %s %s)" % [
			got_a.has(["back", host.my_id]), a._mk().kin.has(host.my_id), host2._mk().kin.has(a.my_id)])
	# A member of an older build sends no "mk" and no tags: its packets count as before.
	var old := _member(3, {}, host_id, room, aes, mac, [])
	var ids4 := ids.duplicate()
	ids4[old.my_id] = 3
	var got_b := []
	var b := _member(1, ids4, host_id, room, aes, mac, got_b)
	b._on_room(old._seal({"k": "ev", "e": "old", "d": []}, old.my_id, 5, aes, mac))
	_check(got_b.has(["old", old.my_id]), "a member of an older build (no \"mk\", no tags) is still heard")
	for p: RecordingCloud in [host, host2, a, m, old, b]:
		p.in_session = false
		p.session_multi = false
		p.free()


## An all-human match's MIC ALL through the relay (no pair up): every packet of its room carries the
## member tags under "a" (_mk_tag), which took the place of the voice frame ("vo" "a"), so once the
## pair keys were given nobody heard it (measured: tools/qa/relay_load.sh, about one frame of 400
## came through). The frame is "au" there now: it reaches every other member as sent, under the
## sender's tag; a frame put in another member's name is not played.
func _team_voice() -> void:
	var c := Crypto.new()
	var aes := c.generate_random_bytes(32)
	var mac := c.generate_random_bytes(32)
	var room := c.generate_random_bytes(16).hex_encode()
	var ids := {}
	for i in 3:
		ids[_phone_id(i)] = i
	var host_id := _phone_id(0)
	var host := _member(0, ids, host_id, room, aes, mac, [])
	var a := _member(1, ids, host_id, room, aes, mac, [])
	var m := _member(2, ids, host_id, room, aes, mac, [])
	var all := [host, a, m]
	var heard := []
	for p: RecordingCloud in [host, m]:
		var who := p.my_id
		p.voice_from.connect(func(f: PackedByteArray, from: String, _mate: bool) -> void: heard.append([who, from, f]))
	var now := Time.get_ticks_msec()
	for i in 4:
		_match_round(all, now + 600 * i)
	_check(host._mk().kin.has(a.my_id) and m._mk().kin.has(a.my_id), "the members gave each other pair keys (their packets carry tags)")
	var samples := PackedFloat32Array()
	samples.resize(NetVoice.FRAME_SAMPLES)
	for i in samples.size():
		samples[i] = 0.3 * sin(float(i) * 0.2)
	var frame := NetVoice.encode(samples)
	var saved_speaker: Variant = Game.settings.get("speaker_mode", NetVoice.ALL)
	Game.settings.speaker_mode = NetVoice.ALL
	a.send_voice(frame)
	_match_deliver(all)
	var got := func(to: String) -> int:
		return heard.filter(func(h: Array) -> bool: return h[0] == to and h[1] == a.my_id and h[2] == frame).size()
	_check(got.call(host.my_id) == 1 and got.call(m.my_id) == 1 and heard.size() == 2,
		"MIC ALL through the relay reaches every other member of an all-human match as sent (%d, %d)" % [got.call(host.my_id), got.call(m.my_id)])
	heard.clear()
	host._on_room(m._seal({"k": "vo", "au": Marshalls.raw_to_base64(frame)}, a.my_id, a._seq + 7, aes, mac))
	_check(heard.is_empty(), "a voice frame put in another member's name is not played")
	Game.settings.speaker_mode = saved_speaker
	for p: RecordingCloud in all:
		p.in_session = false
		p.session_multi = false
		p.free()


## S-07, a team match's first second: a member's packets count unproven until its "mk" came, so
## another member could end the match for all with the host's "bye" (or drop any member with its
## "bye") as soon as the match room opened. An unproven "bye" waits for its sender's "mk" now
## (Cloud.BYE_WAIT_MS, 3 s); a member of an older build (never an "mk") is still heard leaving.
func _team_first_bye() -> void:
	var c := Crypto.new()
	var aes := c.generate_random_bytes(32)
	var mac := c.generate_random_bytes(32)
	var room := c.generate_random_bytes(16).hex_encode()
	var ids := {}
	for i in 3:
		ids[_phone_id(i)] = i
	var host_id := _phone_id(0)
	var host := _member(0, ids, host_id, room, aes, mac, [])
	var a := _member(1, ids, host_id, room, aes, mac, [])
	var m := _member(2, ids, host_id, room, aes, mac, [])      # (the one that cheats)
	var all := [host, a, m]
	for p: RecordingCloud in all:
		p._resume_off = true
	var now := Time.get_ticks_msec()
	a._on_room(m._seal({"k": "ev", "e": "bye", "d": []}, host.my_id, 1, aes, mac))
	host._on_room(m._seal({"k": "ev", "e": "bye", "d": []}, a.my_id, 1, aes, mac))
	_check(a.in_session and a.session_multi and not (a._multi.left as Dictionary).has(host.my_id),
		"a made-up \"bye\" in the host's name before the host's keys came does not end the match")
	for i in 3:
		_match_round(all, now + 600 * i)
	for p: RecordingCloud in all:
		p._check_members(now + 3600)
	_check(a.in_session and a.session_multi and not (a._multi.left as Dictionary).has(host.my_id)
			and not (host._multi.left as Dictionary).has(a.my_id) and host.in_session,
		"once the keys came, the made-up \"bye\" in the host's (or a member's) name counts for nothing")
	# A member of an older build sends no "mk": its own "bye" counts, after the wait.
	var old := _member(3, {}, host_id, room, aes, mac, [])
	var ids4 := ids.duplicate()
	ids4[old.my_id] = 3
	var b := _member(1, ids4, host_id, room, aes, mac, [])
	b._resume_off = true
	var t0 := Time.get_ticks_msec()
	b._on_room(old._seal({"k": "ev", "e": "bye", "d": []}, old.my_id, 5, aes, mac))
	b._check_members(t0 + 1000)
	var waited := not (b._multi.left as Dictionary).has(old.my_id)
	b._check_members(t0 + 3000 + 100)
	_check(waited and (b._multi.left as Dictionary).has(old.my_id) and b.in_session,
		"a member of an older build (no \"mk\") is still heard leaving, once the wait is over")
	for p: RecordingCloud in [host, a, m, old, b]:
		p.in_session = false
		p.session_multi = false
		p.free()


## S-07, a team match's first second beyond "bye": a member's events and chat lines counted
## unproven until its pair key for this phone came (its "mk" with a wrap for this phone), so another
## member could speak in its name in that window (the host's referee events, a chat line). From a
## member known to sign (its signed lobby announce, its signed group messages, its "mk"), such a
## packet now waits for that key and counts only with its tag (Cloud._multi_hold); one not known
## to sign (a build up to 1.11.0) is heard at once, as before, and nothing waits longer than
## Cloud.BYE_WAIT_MS.
func _team_first_words() -> void:
	var c := Crypto.new()
	var aes := c.generate_random_bytes(32)
	var mac := c.generate_random_bytes(32)
	var room := c.generate_random_bytes(16).hex_encode()
	var ids := {}
	for i in 4:
		ids[_phone_id(i)] = i
	var host_id := _phone_id(0)
	var got := []
	var host := _member(0, ids, host_id, room, aes, mac, [])
	var a := _member(1, ids, host_id, room, aes, mac, got)
	var m := _member(2, ids, host_id, room, aes, mac, [])      # (the one that cheats)
	var old := _member(3, ids, host_id, room, aes, mac, [])    # (an older build: no "mk", never heard announce)
	var all := [host, a, m]
	for p: RecordingCloud in [host, a, m, old]:
		p._resume_off = true
	_hear(a, host.hello_msg())                # (the host's signed announce: a knows it signs)
	var lines := []
	a.chat_from.connect(func(line: String, f: String, _team: bool) -> void: lines.append([line, f]))
	a._on_room(m._seal({"k": "ev", "e": "round", "d": [9, 0]}, host.my_id, 7, aes, mac))
	a._on_room(m._seal({"k": "chat", "x": "I GIVE UP"}, host.my_id, 8, aes, mac))
	_check(got.is_empty() and lines.is_empty(),
		"a made-up event and chat line in the host's name, before its keys came, are not taken at once")
	var now := Time.get_ticks_msec()
	for i in 3:
		_match_round(all, now + 600 * i)
	a._check_members(now + 3600)
	_check(got.is_empty() and lines.is_empty() and (a._mk().kin as Dictionary).has(host.my_id),
		"once the host's key for this phone came, the made-up event and line count for nothing")
	host.send_event("round", [1, 0])
	_match_deliver(all)
	_check(got.size() == 1 and got[0] == ["round", host.my_id], "the host's own event counts")
	old._seq = 40
	old.send_event("dn", [3])
	for raw: PackedByteArray in old.take_raw(Cloud.ROOT + "/r/" + room):
		a._on_room(raw)
	_check(got.size() == 2 and got[1] == ["dn", old.my_id], "an older member's event (no \"mk\") is heard at once, as before")
	# A member known to sign whose key for this phone never comes: what it said counts after the wait.
	var b := _member(1, ids, host_id, room, aes, mac, [])
	var got_b := []
	b.event_from.connect(func(e: String, _d: Array, f: String) -> void: got_b.append([e, f]))
	b._resume_off = true
	_hear(b, host.hello_msg())
	var t0 := Time.get_ticks_msec()
	b._on_room(m._seal({"k": "ev", "e": "dn", "d": [2]}, host.my_id, 9, aes, mac))
	b._check_members(t0 + 1000)
	var held := got_b.is_empty()
	b._check_members(t0 + 3000 + 100)
	_check(held and got_b.size() == 1, "a held packet whose sender's key never comes counts once the wait is over (nothing hangs)")
	for p: RecordingCloud in [host, a, m, old, b]:
		p.in_session = false
		p.session_multi = false
		p.free()


## S-07 over a team match's direct UDP pairs: a pair's keys come from the room's and the two ids,
## so any member could make another pair's keys and send direct packets (states, voice) in a
## member's name, or one with a huge number that silences the real member's path.
func _team_direct() -> void:
	var c := Crypto.new()
	var aes := c.generate_random_bytes(32)
	var mac := c.generate_random_bytes(32)
	var room := c.generate_random_bytes(16).hex_encode()
	var ids := {}
	for i in 3:
		ids[_phone_id(i)] = i
	var host_id := _phone_id(0)
	var host := _member(0, ids, host_id, room, aes, mac, [])
	var a := _member(1, ids, host_id, room, aes, mac, [])
	var m := _member(2, ids, host_id, room, aes, mac, [])      # (the one that cheats)
	var all := [host, a, m]
	var now := Time.get_ticks_msec()
	for i in 4:
		_match_round(all, now + 600 * i)
	# The host's and a's pair as _pairs_begin opens it (LW_DIRECT=local: loopback), and the cheat's
	# copy of the host's side: it holds the room's keys, so it makes the same pair keys.
	var label := NetDirect.pair_label_for(a.my_id, host.my_id)
	var pa := NetDirect.new(NetDirect.dir_low_for(a.my_id, host.my_id), mac, true, label)
	var ph := NetDirect.new(NetDirect.dir_low_for(host.my_id, a.my_id), mac, true, label)
	var fake := NetDirect.new(NetDirect.dir_low_for(host.my_id, a.my_id), mac, true, label)
	_check(pa.open(now) and ph.open(now) and fake.open(now), "three direct sockets open on this machine")
	a._pairs[host.my_id] = pa
	a._pair_meta[host.my_id] = {"peer": true, "sent": true, "hn": 0, "ht": 0.0}
	host._pairs[a.my_id] = ph
	host._pair_meta[a.my_id] = {"peer": true, "sent": true, "hn": 0, "ht": 0.0}
	a._tick_pairs(0.016)
	host._tick_pairs(0.016)
	fake._send_to({"k": "st", "s": [9, 9, 9], "t": 1}, "127.0.0.1", pa.port, now)
	_check(_drain(pa, now).is_empty(), "a member's made-up direct packet in another member's name is not taken")
	fake._out_seq = 1 << 50
	fake._send_to({"k": "vo", "a": "AAAA"}, "127.0.0.1", pa.port, now)
	_check(_drain(pa, now).is_empty(), "nor is its made-up voice frame with a huge number")
	ph._send_to({"k": "st", "s": [1, 2, 3], "t": 2}, "127.0.0.1", pa.port, now)
	var got := _drain(pa, now)
	_check(got.size() == 1 and got[0].get("s") == [1.0, 2.0, 3.0],
		"the real member's direct packets are taken, the made-up huge number silenced nothing (%s)" % str(got))
	# A member of an older build gives no pair key: its direct packets count as before.
	var old := NetDirect.new(NetDirect.dir_low_for(m.my_id, a.my_id), mac, true, NetDirect.pair_label_for(m.my_id, a.my_id))
	var pm := NetDirect.new(NetDirect.dir_low_for(a.my_id, m.my_id), mac, true, NetDirect.pair_label_for(m.my_id, a.my_id))
	old.open(now)
	pm.open(now)
	old._send_to({"k": "st", "s": [4, 5, 6], "t": 3}, "127.0.0.1", pm.port, now)
	_check(_drain(pm, now).size() == 1, "a pair that holds no key of the other's (an older build) takes its packets as before")
	for p: NetDirect in [pa, ph, fake, old, pm]:
		p.close()
	for p: RecordingCloud in all:
		p._pairs.clear()
		p.in_session = false
		p.session_multi = false
		p.free()


## What a direct path takes within a few ms (its socket's packets read).
func _drain(p: NetDirect, now: int) -> Array:
	var got := []
	for i in 10:
		OS.delay_msec(2)
		got.append_array(p.poll(now, 0.0))
		if not got.is_empty():
			break
	return got


func _phone_id(i: int) -> String:
	return _key(i).save_to_string(true).sha256_text().left(32)


## S-19: a duel challenge was opened (RSA) before its signature was checked, and keys that did not
## open got silence where keys that did got a "dec": the shape of a padding oracle on this phone's key.
func _blind_answers() -> void:
	var me := _phone(0)
	var other := _phone(1)
	Game.settings.challenges_from = Game.CHALLENGES_EVERYONE
	_hear(me, other.hello_msg())
	_hear(other, me.hello_msg())
	_check(other.invite(me.my_id), "a challenge goes out")
	var inv: Dictionary = other.take(Cloud.ROOT + "/u/" + me.my_id)[-1]
	var bad := inv.duplicate()
	bad.sec = Marshalls.raw_to_base64(Crypto.new().generate_random_bytes(256))
	bad.sig = other._sign(Cloud.invite_text(other.my_id, me.my_id, String(bad.sec)))
	me._on_inbox(bad)
	var ans: Array = me.take(Cloud.ROOT + "/u/" + other.my_id)
	_check(ans.size() == 1 and String((ans[0] as Dictionary).get("t", "")) == "dec" and me._incoming.is_empty(),
		"a proven challenge whose keys do not open is answered as a busy phone answers (%d)" % ans.size())
	var unproven := inv.duplicate()
	unproven.erase("sig")
	me._on_inbox(unproven)
	var no: Array = me.take(Cloud.ROOT + "/u/" + other.my_id)
	_check(no.size() == 1 and String((no[0] as Dictionary).get("t", "")) == "dec" and me._incoming.is_empty()
			and String((no[0] as Dictionary).get("mac", "")) != other._tag(other._outgoing, "dec", me.my_id),
		"a challenge that does not prove its sender is declined at once without being opened")
	me.free()
	other.free()


## What a phone of a build up to 1.11.0 still does with this one (signed challenges since 1.10.0,
## friend requests signed on the relay since signatures came): its announce is not listed here
## (a friend's is, under the name saved here), yet its challenge is shown and can be accepted, and
## its friend request arrives by the signed copy it leaves on the relay (its unsigned straight copy
## is ignored). Nothing waits on the other.
func _older_builds() -> void:
	var me := _phone(0)
	var old := _phone(1)
	Game.settings.challenges_from = Game.CHALLENGES_EVERYONE
	Game.settings.friend_requests = true
	Game.profile.friends = {}
	Game.profile.friend_out = {}
	Game.profile.friend_in = {}
	var hi := old.hello_msg()
	hi.erase("ts")
	hi.erase("sig")
	_hear(me, hi)
	_check(not me.peers.has(old.my_id) and not me.invite(old.my_id), "an older build's announce is not listed here (no challenge to it from here)")
	_hear(old, me.hello_msg())
	var shown := []
	me.invited.connect(func(_who: String) -> void: shown.append(1))
	_check(old.invite(me.my_id), "the older phone challenges this one")
	me._on_inbox(old.take(Cloud.ROOT + "/u/" + me.my_id)[-1])
	_check(shown.size() == 1 and String(me._incoming.get("id", "")) == old.my_id, "its challenge is shown here though it is not listed")
	me.answer(true)
	var acc: Array = me.take(Cloud.ROOT + "/u/" + old.my_id)
	_check(acc.size() == 1 and String((acc[0] as Dictionary).get("t", "")) == "acc", "and ACCEPT answers it at once")
	me._leave_room()
	me._on_inbox({"t": "frq", "from": old.my_id, "name": "OLD", "pk": old._pk_pem})
	_check(not me.friend_requests.has(old.my_id), "an older build's unsigned straight friend request is not listed")
	var kept := old.waiting_msg("frq", me.my_id)
	me._on_publish(Cloud.ROOT + "/fr/" + me.my_id + "/" + old.my_id, JSON.stringify(kept).to_utf8_buffer(), true)
	_check(me.friend_requests.has(old.my_id), "its signed copy waiting on the relay is: the request arrives")
	# A FRIEND on an older build is listed from its unsigned announce, under the name saved here (not
	# the one it says), and can be challenged; once its announces came signed, an unsigned one in its
	# name lists nobody (a recorded one played again).
	me.friend_requests.clear()
	Game.profile.friends = {old.my_id: {"name": "OLDPAL"}}
	var says := hi.duplicate()
	says["name"] = "ADMIN"
	_hear(me, says)
	_check(me.peers.has(old.my_id) and String(me.peers[old.my_id].name) == "OLDPAL",
		"a friend on an older build is listed from its unsigned announce, under the name saved here")
	_check(me.invite(old.my_id), "and can be challenged from here")
	me.cancel_invite(false)
	_hear(me, old.hello_msg())
	me.peers.erase(old.my_id)
	_hear(me, says)
	_check(not me.peers.has(old.my_id), "once a friend's announce came signed, an unsigned one in its name lists nobody")
	Game.profile.friends = {}
	Game.profile.friend_out = {}
	Game.profile.friend_in = {}
	me.friend_requests.clear()
	me.free()
	old.free()
