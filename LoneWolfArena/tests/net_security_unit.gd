extends RefCounted
## Unit tests of the online protocol's defences against made-up and replayed messages (run from
## tests/net_feature_check.gd, which tests/run_tests.gd counts). Each case feeds the real Cloud
## code what a hostile phone could publish on the public relay, with no relay at all:
## the lobby announce (signed, a time window, checked a few a frame, friends and known players
## first).

var t: Node

static var _made: Array = []     # RSA keys made once for all cases (a 2048-bit key takes a while)


## A Cloud that keeps what it would publish ([topic, payload, retain]) instead of sending it.
class RecordingCloud extends Cloud:
	var sent := []

	func _publish(topic: String, payload: PackedByteArray, retain := false) -> void:
		sent.append([topic, payload, retain])

	## What it published on `topic` since the last call, as dictionaries.
	func take(topic: String) -> Array:
		var out := []
		var rest := []
		for m: Array in sent:
			if String(m[0]) == topic:
				var d: Variant = JSON.parse_string((m[1] as PackedByteArray).get_string_from_utf8())
				out.append(d if d is Dictionary else {})
			else:
				rest.append(m)
		sent = rest
		return out


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	var saved_at := Game.autotest
	var saved_profile := Game.profile.duplicate(true)
	var saved_settings := Game.settings.duplicate(true)
	Game.autotest = "unit"                  # nothing is saved
	me._lobby_announce()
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


## An id that is the hash of a text that is no key at all (what a made-up announce carries).
func _fake(seed_text: String, below := "") -> Array:
	var i := 0
	while true:
		var pk := "%s-%d" % [seed_text, i]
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
