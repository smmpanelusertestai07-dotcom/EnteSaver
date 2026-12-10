class_name NetRooms
extends RefCounted
## PUBLIC custom rooms: the LIVE room list of CUSTOM ROOM (LobbyFriends, the "rooms" page) and the
## count on SELECT MODE's CUSTOM ROOM button.
## A new room is PUBLIC unless its host switches that off on the create page (Cloud.room_public).
## A public room's host publishes a signed ROOM CARD every CARD_EVERY_S (and at once when its players
## change) as a retained message on its own topic Cloud.ROOT + "/rm/<host id>"
## (Cloud.publish_room_card). When the room closes, its match starts, the lobby is left or the app
## goes to the background it says so with a signed CLOSING card and then clears the relay's kept copy
## (an empty retained message). Every phone with the CUSTOM ROOM pages or SELECT MODE open listens to
## "/rm/+" (Cloud.start_rooms) and keeps the cards here; the list is emptied whenever that listening
## starts again (`reset`: a room closed while nobody listened here would otherwise stay as a ghost row).
## The card: {"t": "room", "v": 1, "sv": SIGNS, "id": host id, "pk": host's public key (PEM), "host":
## host name, "name": room name, "size": 1 | 2 | 4 (SOLO / DUO / SQUAD), "filled", "total" (2 x size),
## "rules": a short summary, "pw": a password is needed, "code": the 6-digit room ID, "ts": unix
## time, "sig": the host's RSA signature over card_text}. "sv" (not signed, 1.10.x has none) is the
## version of the room's messages its host's game uses: 2 (1.11.0 to 1.13.0) the host signs its
## answers and its room's messages (Cloud: the join is tied to this card's key); 3 (1.14.0 on) also
## its answers and roster carry its gun numbers ("wv", Weapons.NUMBERS_V 2), so a room below SIGNS
## (an older version's: its match would never start with this build's numbers) is not joined, nor
## paid for, from here (UPDATE; its host's answer says it too, Cloud.answer_other_numbers).
## Checked like a player card: every field's type and length, the id is the key's hash and the
## topic's, the signature, never a blocked host's and never this phone's own.
## The closing card: {"t": "rgone", "id", "pk", "code", "ts", "sig" over gone_text}: only the host
## can take its room off the list at once.
## THE CARD'S EXTENSION (this version's hosts; a reader before it ignores these fields, its "sig"
## over the same pinned card_text stays): "rr" the room's full rules (RoomRules.text: the list's
## RULES SHEET), "pl": 1 while the room's match runs (its host is away in it or on its results:
## the row reads PLAYING, nobody joins it, QUICK JOIN skips it; its signed "filled" is then its
## "total", FULL to an older reader, and "pf" the players it has: my_fields), and "xs", the host's
## signature over ext_text (the card's text and these fields). A reader of this version checks "xs" alone
## when it is there (it covers the whole card); a card whose "xs" fails is read as an older one
## (its "sig" checked, the extension dropped), so a copy with fields added on the way changes
## nothing.
## WHAT ANYONE ON THE RELAY CAN SEND, AND WHAT IT COSTS HERE (the game's relay lets only a topic's
## own account publish on "/rm/<id>", mayPublish: what follows also holds against a relay that
## does not, or a player who makes accounts for it):
##  - a flood of cards: a message is only put in a queue (`offer`: one waiting card per host, the
##    newest); `pump` (every frame, Cloud) checks at most CHECKS_PER_FRAME cards (a signature each;
##    one more for a card whose extension's own fails) and one per host in HOST_GAP_MS. A card that
##    is not newer than the one held, or the very same one again, costs no signature check.
##  - an empty message on someone's topic (no proof at all): the room stays listed and goes DOUBT_MS
##    later unless its host says its card again; a host of this version hears its topic cleared and
##    does so at once (`cleared`, the same bytes: no new check anywhere). A 1.10.x host's closed room
##    (it sends only the empty message) so goes after DOUBT_MS.
##  - an old signed card sent again: believed only inside the time window below, never when it is
##    not newer than the host's last card or closing card.
##  - made-up rooms (keys of their own): one card per host; MAX_CARDS kept, a full list takes no
##    host this phone does not know (friends and players seen in the lobby push such a one out);
##    friends' rooms are listed first, then those of players in the lobby, then the rest; QUICK
##    JOIN picks among the first of those groups that has a room.
## LIVE: a card the relay KEPT (handed over when the listening starts) is listed when its time is
## within MAX_AGE_S of this phone's clock (older: its host stopped refreshing it, the room is dead);
## a card its host sends while this phone listens is listed when it is newer than that host's last
## one and within LIVE_AGE_S of this phone's clock. A room leaves the list MAX_AGE_S after its last
## card was heard (a host gone without clearing its card).
## A KEPT card outside that window is a DEAD ROOM's (its host's app died, lost the network, or left
## the card on another relay): it is dropped as it comes, unchecked and uncounted. It says nothing
## about any clock: a relay hands such cards over at every listening, and after a relay's outage
## all of them carry nearly the same old time.
## A WRONG CLOCK: only a signed card its host sends NOW (not a kept one: a dead room sends none, an
## open one says its card again within CARD_EVERY_S) can be evidence. Outside the window it is
## remembered (`_off`, OFF_MAX of them, one per host). When no listed room agrees with this phone's
## clock and two or more hosts' cards are off alike (SKEW_SPREAD_S), this phone's clock is the wrong
## one: `skew` (network time minus this clock) is learned and the window is measured against it.
## It holds for this listening only (`reset` forgets it: each listening proves it again from live
## cards), and a card that agrees with this phone's own clock ends it and takes the rooms listed by
## it off the list. It is used for READING the list only: this phone's own card keeps this phone's
## own time (were it corrected from what others say, two made-up cards could move a host's card out
## of everybody's window), so a host with a wrong clock is told on its room's page that other
## players may not see the room. A card off on its own stays hidden; while no listed room agrees
## with this phone's clock the page says so (`hidden_for_time`).
## What it shows anyone online: the room's name, its host's name and its code (the Privacy Notice
## says so); the password never leaves the host's phone (only whether there is one).

const MAX_CARDS := 200
const MAX_AGE_S := 75              # no card heard for this long: the room is gone (1.10.0 sends one every 30 s)
const CARD_EVERY_S := 20.0
const LIVE_AGE_S := 120            # a card sent just now may be this far behind this phone's clock (a slow clock)
const FUTURE_S := 60               # ... and any card this far ahead of it
const KEPT_WINDOW_MS := 2500       # what comes this soon after the listening started is the relay's kept copy
const FIELD_MAX := 48              # host name, rules summary (the room name: RoomRules.NAME_MAX)
const PK_MAX := 1024
const LIST_MAX := 60               # rows the page draws (the rest: "+ n MORE", the filters narrow it)
const SIGNS := 3                   # "sv": this version's host signs its room answers and messages, with its gun numbers (2: 1.11-1.13)
const CHECKS_PER_FRAME := 4        # signature checks a frame (pump)
const HOST_GAP_MS := 400           # ... and one per host in this time (its newest card waits meanwhile)
const DOUBT_MS := 2500             # an empty message: the room goes this much later unless its host says it again
const RESEND_MS := 1000            # this phone's card cleared by someone else: said again, at most this often
const OFF_MAX := 8                 # signed cards outside the time window that are remembered (the clock)
const SKEW_SPREAD_S := 150         # ... their clocks agree when they are this close

## id -> {"id", "host", "name", "size", "filled", "total", "rules", "pw", "code", "ts", "pk", "sig",
## "sv", "seen" (this phone's tick clock when the card was heard, ms), "first" (the order rooms came
## in: the list's), "rank" (0 a friend's, 1 a player's seen in the lobby, 2 anyone's: when it came)}
var cards := {}
## The room this phone publishes (its code), "" when none.
var hosting := ""
## Network time minus this phone's clock (s), learned in this listening from the cards other hosts
## send now; 0: the clock is right (or nothing says otherwise yet).
var skew := 0
## The tick clock (ms) when the order of the listed rooms last changed (a tap right after is not trusted).
var moved_ms := -100000
var _every := 0.0
var _sent_sig := ""
var _gone := {}                    # id -> ts: the card its host took back (the same one again is no new room)
var _doubt := {}                   # id -> the tick time its card goes (an empty message was heard)
var _order := 0
var _queue: Array[String] = []     # hosts whose newest message waits for its check, in the order they came
var _waiting := {}                 # id -> {"p": payload, "kept", "doubt" (an empty message came after it: ticks)}
var _checked := {}                 # id -> the tick time of its last check
var _off := {}                     # id -> {"off": its time minus this clock, "p", "seen"}: signed, sent just now, outside the window
var _resend_at := 0                # the tick time this phone's own card is said again (0: not asked for)
var _resent_ms := -100000
var _took := false                 # the last `take` accepted a signed card or closing card (pump: the host's turn)
var _frame := -1                   # the frame `process` last ran in (the lobby's and Cloud's calls: once a frame)

## The one list every page reads, kept on the Game autoload (meta "net_rooms"; a static of this
## script holding its own instance would never be freed at exit).
static func hub() -> NetRooms:
	if not Game.has_meta("net_rooms"):
		Game.set_meta("net_rooms", NetRooms.new())
	return Game.get_meta("net_rooms") as NetRooms


## The signed text of a card.
static func card_text(d: Dictionary) -> String:
	return "room|%s|%s|%s|%d|%d|%d|%s|%s|%s|%d" % [String(d.id), String(d.name), String(d.host), int(d.size),
		int(d.filled), int(d.total), String(d.rules), "1" if typeof(d.pw) == TYPE_BOOL and d.pw else "0", String(d.code), int(d.ts)]


## The signed text of a card with its extension: card_text, the playing flag, the players in a
## playing room ("pf", 0 when none) and the full rules (last: the only free text).
static func ext_text(d: Dictionary) -> String:
	return "%s|x|%s|%d|%s" % [card_text(d), "1" if d.has("pl") else "0", int(d.get("pf", 0)), String(d.get("rr", ""))]


## The signed text of a closing card.
static func gone_text(id: String, code: String, ts: int) -> String:
	return "rgone|%s|%s|%d" % [id, code, ts]


## A card as published: `fields` (host, name, size, filled, total, rules, pw, code) signed with `key`
## (the private key of `pk`; tests make cards with their own keys).
static func card_json(fields: Dictionary, id: String, pk: String, ts: int, key: CryptoKey) -> String:
	var d := {"t": "room", "v": 1, "sv": SIGNS, "id": id, "pk": pk, "host": String(fields.get("host", "")), "name": String(fields.get("name", "")),
		"size": int(fields.get("size", 1)), "filled": int(fields.get("filled", 0)), "total": int(fields.get("total", 2)),
		"rules": String(fields.get("rules", "")), "pw": fields.get("pw", false), "code": String(fields.get("code", "")), "ts": ts}
	var c := Crypto.new()
	d.sig = Marshalls.raw_to_base64(c.sign(HashingContext.HASH_SHA256, card_text(d).sha256_buffer(), key))
	if String(fields.get("rr", "")) != "" or bool(fields.get("pl", false)):
		if String(fields.get("rr", "")) != "":
			d.rr = String(fields.rr)
		if bool(fields.get("pl", false)):
			d.pl = 1
			if fields.has("pf"):
				d.pf = int(fields.pf)
		d.xs =Marshalls.raw_to_base64(c.sign(HashingContext.HASH_SHA256, ext_text(d).sha256_buffer(), key))
	return JSON.stringify(d)


## A closing card as published (only its host can make one: the list drops the room at once).
static func gone_json(id: String, pk: String, code: String, ts: int, key: CryptoKey) -> String:
	return JSON.stringify({"t": "rgone", "id": id, "pk": pk, "code": code, "ts": ts,
		"sig": Marshalls.raw_to_base64(Crypto.new().sign(HashingContext.HASH_SHA256, gone_text(id, code, ts).sha256_buffer(), key))})


static func _whole(v: Variant, lo: int, hi: int) -> bool:
	return (v is int or v is float) and float(v) == floorf(float(v)) and float(v) >= lo and float(v) <= hi


## Whether a card's time is one this phone's clock takes for current: at most MAX_AGE_S old, at
## most FUTURE_S ahead.
static func fresh(ts: int, now: int) -> bool:
	return ts <= now + FUTURE_S and now - ts <= MAX_AGE_S


## The time window of `take`: a kept card MAX_AGE_S, one sent just now LIVE_AGE_S behind `now` at most.
static func _in_window(ts: int, now: int, kept: bool) -> bool:
	return ts <= now + FUTURE_S and now - ts <= (MAX_AGE_S if kept else LIVE_AGE_S)


## How well this phone knows a host: 0 a friend, 1 a player seen in the lobby now, 2 anyone else.
static func rank_of(id: String) -> int:
	if Game.is_friend(id):
		return 0
	return 1 if Game.cloud != null and Game.cloud.peers.has(id) else 2


## A card off the relay (any player can publish one) from topic owner `topic_id`: the cleaned entry, or
## {} when anything is wrong (see the header). `me`: this phone's id (its own card is not listed).
## any_age: the card's time is not held against this phone's clock here (`take` has done it).
static func check(payload: PackedByteArray, topic_id: String, now: int, me := "", any_age := false) -> Dictionary:
	if payload.is_empty() or payload.size() > Cloud.MAX_MESSAGE:
		return {}
	var d: Variant = JSON.parse_string(payload.get_string_from_utf8())
	if not d is Dictionary:
		return {}
	return _entry(d as Dictionary, topic_id, now, me, any_age)


## `check` of a parsed card.
static func _entry(d: Dictionary, topic_id: String, now: int, me: String, any_age: bool) -> Dictionary:
	if String(d.get("t", "")) != "room" or not _whole(d.get("v"), 1, 1):
		return {}
	for k in ["id", "pk", "host", "name", "rules", "code", "sig"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return {}
		if k != "pk" and k != "sig" and "|" in String(d.get(k)):
			return {}                # (a "|" would blur where the signed fields part)
	if typeof(d.get("pw")) != TYPE_BOOL or not _whole(d.get("ts"), 0, 4102444800):
		return {}
	if not _whole(d.get("size"), 1, 4) or not int(d.size) in [1, 2, 4] or not _whole(d.get("total"), 2, 8) \
			or int(d.total) != 2 * int(d.size) or not _whole(d.get("filled"), 1, int(d.total)):
		return {}
	var code := String(d.code)
	if not Cloud.is_room_code(code) or String(d.pk).length() > PK_MAX or String(d.host).length() > FIELD_MAX \
			or String(d.rules).length() > FIELD_MAX or String(d.name).length() > RoomRules.NAME_MAX or String(d.sig).length() > 700:
		return {}
	var id := String(d.id)
	var ts := int(d.ts)
	if id != topic_id or id == me or id != String(d.pk).sha256_text().left(32) or (not any_age and not fresh(ts, now)):
		return {}
	if Game.is_blocked(id):
		return {}
	# the extension: believed with its own signature over the whole card (one check), else dropped
	var ext := typeof(d.get("xs")) == TYPE_STRING and String(d.xs).length() <= 700 \
		and (not d.has("pl") or _whole(d.get("pl"), 1, 1)) and (not d.has("pf") or _whole(d.get("pf"), 1, int(d.total))) \
		and (not d.has("rr") or typeof(d.get("rr")) == TYPE_STRING) \
		and String(d.get("rr", "")).length() <= 400 and Cloud.verify_signed(String(d.pk), ext_text(d), String(d.xs))
	if not ext and not Cloud.verify_signed(String(d.pk), card_text(d), String(d.sig)):
		return {}
	var who := Game.clean_name(String(d.host))
	if who == "":
		who = "PLAYER"
	var room := RoomRules.clean_name(String(d.name))
	# a playing room's signed "filled" is its "total" (FULL to a reader before the extension: never
	# joined); the players it has are "pf"
	var filled := int(d.pf) if ext and d.has("pl") and d.has("pf") else int(d.filled)
	return {"id": id, "host": who, "name": room if room != "" else RoomRules.default_name(who),
		"size": int(d.size), "filled": filled, "total": int(d.total), "rules": Game.clean_text(String(d.rules), FIELD_MAX),
		"pw": bool(d.pw), "code": code, "ts": ts, "pk": String(d.pk), "sig": String(d.sig),
		"sv": int(d.sv) if _whole(d.get("sv"), 1, 99) else 1,
		"playing": ext and d.has("pl"), "full_rules": RoomRules.parse(d.get("rr")) if ext else {}}


## What a row shows of a card (its time aside): two cards alike here are the same row.
static func shown(e: Dictionary) -> String:
	return "%s|%s|%s|%d|%d|%d|%s|%s|%d|%s" % [String(e.get("code", "")), String(e.get("name", "")), String(e.get("host", "")), int(e.get("size", 1)),
		int(e.get("filled", 0)), int(e.get("total", 2)), String(e.get("rules", "")), str(bool(e.get("pw", false))), int(e.get("sv", 1)),
		"P" if bool(e.get("playing", false)) else ""]


## A message on "/rm/<topic_id>" as it comes off the relay (Cloud): nothing is checked here. An
## empty one starts the doubt about that host's card; anything else waits for `pump`, the newest of
## a host only. kept: the relay's stored copy (see `take`).
func offer(topic_id: String, payload: PackedByteArray, kept: bool, ticks := Time.get_ticks_msec()) -> void:
	if payload.is_empty():
		if _waiting.has(topic_id):
			_waiting[topic_id]["doubt"] = ticks      # (its card still waits for its check: the doubt starts with it)
		elif cards.has(topic_id) and not _doubt.has(topic_id):
			_doubt[topic_id] = ticks + DOUBT_MS
		return
	if payload.size() > Cloud.MAX_MESSAGE:
		return
	if _waiting.has(topic_id):
		_waiting[topic_id] = {"p": payload, "kept": kept}
		return
	if _queue.size() >= MAX_CARDS and not cards.has(topic_id) and rank_of(topic_id) == 2:
		return                       # (a flood: a host this phone does not know waits for its next card)
	_waiting[topic_id] = {"p": payload, "kept": kept}
	_queue.append(topic_id)


## Every frame while the list is listened to (Cloud): the waiting messages' checks, CHECKS_PER_FRAME
## of them and one per host in HOST_GAP_MS; the rooms whose time is up. True when the list changed.
func pump(now: int, me := "", ticks := Time.get_ticks_msec()) -> bool:
	var changed := _expire(ticks)
	var done := 0
	var i := 0
	while i < _queue.size() and done < CHECKS_PER_FRAME:
		var id := _queue[i]
		if ticks - int(_checked.get(id, -HOST_GAP_MS)) < HOST_GAP_MS:
			i += 1
			continue
		_queue.remove_at(i)
		var q: Dictionary = _waiting.get(id, {})
		_waiting.erase(id)
		if q.is_empty():
			continue
		if _checked.size() > 4 * MAX_CARDS:
			_checked.clear()
		done += 1
		_took = false
		if take(id, q.p, now, me, bool(q.kept), ticks):
			changed = true
		if _took:
			_checked[id] = ticks     # (only a card that passed uses up its host's turn: junk on a host's topic
									 #  does not hold its real card back; CHECKS_PER_FRAME still bounds the work)
		if q.has("doubt") and cards.has(id) and not _doubt.has(id):
			_doubt[id] = int(q.doubt) + DOUBT_MS
	return changed


## A message on "/rm/<topic_id>", checked now (`pump` calls it; tests too): a good card replaces an
## older one of the same host, a closing card takes the room away, an empty message starts the doubt
## about it. True when the list changed (a refreshed card that shows the same is no change). now:
## this phone's clock (unix s); kept: the relay's stored copy, handed over when the listening started
## (false: its host sent it just now); ticks: this phone's tick clock (ms).
func take(topic_id: String, payload: PackedByteArray, now: int, me := "", kept := true, ticks := Time.get_ticks_msec()) -> bool:
	if payload.is_empty():
		if cards.has(topic_id) and not _doubt.has(topic_id):
			_doubt[topic_id] = ticks + DOUBT_MS
		return false
	if payload.size() > Cloud.MAX_MESSAGE:
		return false
	var parsed: Variant = JSON.parse_string(payload.get_string_from_utf8())
	if not parsed is Dictionary or not _whole((parsed as Dictionary).get("ts"), 0, 4102444800):
		return false
	var d := parsed as Dictionary
	var held: Dictionary = cards.get(topic_id, {})
	var ts := int(d.ts)
	if String(d.get("t", "")) == "rgone":
		return _take_gone(topic_id, d, held, ts, me)
	if not held.is_empty() and ts == int(held.ts) and typeof(d.get("sig")) == TYPE_STRING and String(d.sig) == String(held.get("sig", "")):
		_doubt.erase(topic_id)       # the very card held, said again (its host heard its topic cleared): still open
		return false
	var known := maxi(int(held.get("ts", -1)), int(_gone.get(topic_id, -1)))
	if ts < known or (ts == known and (held.is_empty() or kept)):
		return false                 # (not newer than what is known of this host: no signature check spent on it)
	var raw_ok := _in_window(ts, now, kept)
	var net_ok := skew != 0 and _in_window(ts, now + skew, kept)
	if not raw_ok and not net_ok and (kept or (not _off.has(topic_id) and _off.size() >= OFF_MAX)):
		# The relay's kept card of a dead room: gone here, unchecked, and no word about this phone's
		# clock. Or one more card off the clock than are remembered (old cards sent again, a clock far off).
		return false
	var e := _entry(d, topic_id, now, me, true)
	if e.is_empty():
		return false
	_took = true
	if ts == known and shown(held) == shown(e):
		return false                 # (the same second and the same row: the same card again)
	if not raw_ok and not net_ok:
		return _note_off(topic_id, ts - now, payload, now, me, ticks)
	_off.erase(topic_id)
	var unlisted := false
	if raw_ok and not net_ok and skew != 0:
		# A host's clock agrees with this phone's own: the correction was wrong (old cards sent again
		# can teach one while nothing is listed), and so are the rooms that were listed by it.
		skew = 0
		for k: String in cards.keys():
			if bool(cards[k].get("net", false)):
				cards.erase(k)
				_doubt.erase(k)
				unlisted = true
		if bool(held.get("net", false)):
			held = {}
	var same_room := not held.is_empty() and String(held.code) == String(e.code)
	e.rank = int(held.get("rank", 2)) if same_room else rank_of(topic_id)
	if held.is_empty() and cards.size() >= MAX_CARDS and not _make_place(int(e.rank)):
		return unlisted              # the list is full of rooms this phone knows as well
	e.net = not raw_ok
	e.seen = ticks - (clampi(now + (0 if raw_ok else skew) - ts, 0, MAX_AGE_S) * 1000 if kept else 0)
	if same_room:
		e.first = int(held.get("first", 0))
	else:
		_order += 1
		e.first = _order
	var changed := unlisted or held.is_empty() or shown(held) != shown(e)
	cards[topic_id] = e
	_doubt.erase(topic_id)
	return changed


## A full list and a new room of rank `rank`: a room of a host this phone knows less well goes (the
## one that came last). False when there is none: the new room is not taken.
func _make_place(rank: int) -> bool:
	var out := ""
	for k: String in cards:
		var r := int(cards[k].get("rank", 2))
		if r > rank and (out == "" or r > int(cards[out].get("rank", 2))
				or (r == int(cards[out].get("rank", 2)) and int(cards[k].get("first", 0)) > int(cards[out].get("first", 0)))):
			out = k
	if out == "":
		return false
	cards.erase(out)
	_doubt.erase(out)
	return true


## A closing card: its host's signature, and not older than the card held.
func _take_gone(topic_id: String, d: Dictionary, held: Dictionary, ts: int, me: String) -> bool:
	if ts < int(held.get("ts", -1)) or ts <= int(_gone.get(topic_id, -1)) or topic_id == me:
		return false
	for k in ["id", "pk", "code", "sig"]:
		if typeof(d.get(k)) != TYPE_STRING or String(d.get(k)).length() > PK_MAX or (k == "code" and "|" in String(d.code)):
			return false
	if String(d.id) != topic_id or topic_id != String(d.pk).sha256_text().left(32) \
			or not Cloud.verify_signed(String(d.pk), gone_text(topic_id, String(d.code), ts), String(d.sig)):
		return false
	_took = true
	_gone[topic_id] = ts
	if _gone.size() > 2 * MAX_CARDS:
		_gone.clear()
	_doubt.erase(topic_id)
	_off.erase(topic_id)
	return cards.erase(topic_id)


## A signed card its host sent just now, outside the time window: remembered for the clock check
## (the header; never the relay's kept copy of a card, `take` drops that). True when this phone's
## clock turned out to be the wrong one and the rooms heard so far are listed after all.
func _note_off(topic_id: String, off: int, payload: PackedByteArray, now: int, me: String, ticks: int) -> bool:
	_off[topic_id] = {"off": off, "p": payload, "seen": ticks}
	if _off.size() < 2:
		return false                 # (one host's word against this phone's clock: it may be that host's clock)
	for k: String in cards:
		if not bool(cards[k].get("net", false)):
			return false             # a listed room agrees with this phone's clock: those cards are the odd ones
	var lo := off
	var hi := off
	for k: String in _off:
		lo = mini(lo, int(_off[k].off))
		hi = maxi(hi, int(_off[k].off))
	if hi - lo > SKEW_SPREAD_S or hi == skew:
		return false
	skew = hi                        # (the newest card's)
	var late := _off
	_off = {}
	var changed := false
	for k: String in late:
		if take(k, late[k].p, now, me, false, ticks):
			changed = true
	return changed


## Rooms a signed card of which, sent by its host just now, is hidden because its time and this
## phone's clock disagree, while no listed room agrees with this phone's clock (with one that does,
## the hidden room's host is the one whose clock is off: nothing to say here). A dead room's kept
## card is never one of them.
func hidden_for_time(ticks := Time.get_ticks_msec()) -> int:
	for k: String in cards:
		if not bool(cards[k].get("net", false)):
			return 0
	var n := 0
	for k: String in _off:
		if ticks - int(_off[k].seen) <= MAX_AGE_S * 1000 and not cards.has(k):
			n += 1
	return n


## The listening starts again (the page opened, the relay is back, REFRESH): nothing heard before
## counts, the relay hands over what is open now. What was learned of this phone's clock goes too:
## the cards the hosts send in this listening prove it again (a correction kept from before would
## list the dead rooms' kept cards that fit it, at every opening).
func reset() -> void:
	skew = 0
	cards.clear()
	_gone.clear()
	_doubt.clear()
	_queue.clear()
	_waiting.clear()
	_checked.clear()
	_off.clear()


## The rooms whose time is up: no card for MAX_AGE_S, or an empty message DOUBT_MS ago that the
## host did not answer. True when one went.
func _expire(ticks: int) -> bool:
	var changed := false
	for k: String in cards.keys():
		if ticks - int(cards[k].get("seen", ticks)) > MAX_AGE_S * 1000 or (_doubt.has(k) and ticks >= int(_doubt[k])):
			_gone[k] = maxi(int(_gone.get(k, -1)), int(cards[k].ts))     # (only a newer card lists this host's room again)
			if _gone.size() > 2 * MAX_CARDS:
				_gone.clear()
			cards.erase(k)
			_doubt.erase(k)
			changed = true
	for k: String in _off.keys():
		if ticks - int(_off[k].seen) > MAX_AGE_S * 1000:
			_off.erase(k)
	return changed


## The rooms to show: heard within MAX_AGE_S, no blocked host. Rooms with a free place first, full
## ones last; among those a friend's room first, then a room of a player seen in the lobby, then the
## others, each in the order they came (a new room goes under the ones listed: no row moves while
## rooms open or cards are refreshed). size: only that team size (1, 2, 4; 0 = all); open_only: only
## rooms with a free place.
func list(ticks := Time.get_ticks_msec(), size := 0, open_only := false) -> Array:
	_expire(ticks)
	var out: Array = []
	for k: String in cards:
		var e: Dictionary = cards[k]
		if not Game.is_blocked(k) and (size == 0 or int(e.size) == size) and not (open_only and not joinable(e)):
			out.append(e)
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
		var a_out := is_full(a) or bool(a.get("playing", false))
		var b_out := is_full(b) or bool(b.get("playing", false))
		if a_out != b_out:
			return b_out
		if int(a.get("rank", 2)) != int(b.get("rank", 2)):
			return int(a.get("rank", 2)) < int(b.get("rank", 2))
		if int(a.get("first", 0)) != int(b.get("first", 0)):
			return int(a.get("first", 0)) < int(b.get("first", 0))
		return String(a.get("code", "")) < String(b.get("code", "")))
	return out


static func is_full(e: Dictionary) -> bool:
	return int(e.get("filled", 0)) >= int(e.get("total", 2))


## Whether a listed room can be joined from here now: a free place, its match not running, its
## host of a version that proves its answers (SIGNS). The OPEN counts and OPEN ONLY are these.
static func joinable(e: Dictionary) -> bool:
	return not is_full(e) and not bool(e.get("playing", false)) and int(e.get("sv", 1)) >= SIGNS


## How many rooms are listed and how many of them can be joined now (joinable): {"rooms", "open"}.
func count(ticks := Time.get_ticks_msec()) -> Dictionary:
	var all := list(ticks)
	return {"rooms": all.size(), "open": all.filter(joinable).size()}


## QUICK JOIN's room: one with a free place and no password ({} when none), a friend's before a
## room of a player seen in the lobby before anyone's; among those of the first such group one by
## chance (`pick`: a made-up room cannot make itself the one everybody lands in). size: only that
## team size (0 = any).
func quick_pick(ticks := Time.get_ticks_msec(), size := 0, pick := randi()) -> Dictionary:
	var fit: Array = []
	for e: Dictionary in list(ticks, size, true):
		if bool(e.pw) or int(e.get("sv", 1)) < SIGNS:
			continue
		if not fit.is_empty() and int(e.get("rank", 2)) != int(fit[0].get("rank", 2)):
			break
		fit.append(e)
	return fit[absi(pick) % fit.size()] if not fit.is_empty() else {}


## The listed card of a room ID ({} when none): for a TYPED ID only (with_code says whether two
## cards carry it). A row and QUICK JOIN name their room by its host (card_of): anyone can publish a
## card with the ID of a listed room.
func by_code(code: String, ticks := Time.get_ticks_msec()) -> Dictionary:
	for e: Dictionary in list(ticks):
		if String(e.code) == code:
			return e
	return {}


## How many listed cards carry the room ID `code`.
func with_code(code: String, ticks := Time.get_ticks_msec()) -> int:
	return list(ticks).filter(func(e: Dictionary) -> bool: return String(e.code) == code).size()


## The listed card of the host `id` (a row's room; {} when it is gone or its host is blocked).
func card_of(id: String, ticks := Time.get_ticks_msec()) -> Dictionary:
	_expire(ticks)
	return cards.get(id, {}) if id != "" and not Game.is_blocked(id) else {}


## What this phone's public room card says now ({} when it hosts no public room). While the room's
## match runs (its host away in it or on its results: Cloud.room_again) the card stays, PLAYING
## ("pl"), until the room opens again after it (or will not: Cloud._room_away_end clears it). Its
## signed "filled" is then its "total": a 1.10.x / 1.11.0 phone reads none of the extension, and a
## room with a free place would be open to it (listed, QUICK JOIN) while the host answers its ask
## with "rwait" (unknown to 1.11.0) or not at all (1.10.x: no "an"): 15 s of JOINING, then NO ROOM
## FOUND. FULL is never joined there. The players the room has are "pf" (under "xs").
static func my_fields(cloud: Cloud) -> Dictionary:
	if cloud == null:
		return {}
	var was_room: Dictionary = cloud.room_again
	if cloud.room_code == "" and bool(was_room.get("host", false)) and bool(was_room.get("public", false)):
		var a_size := int(was_room.get("size", 1))
		var a_rules := RoomRules.sanitize(was_room.get("rules", {}))
		return {"host": String(Game.profile.name), "name": String(a_rules.name), "size": a_size,
			"filled": 2 * a_size, "pf": clampi(int(was_room.get("filled", 1)), 1, 2 * a_size), "total": 2 * a_size,
			"rules": summary(a_rules, a_size > 1), "pw": String(was_room.get("pin", "")) != "", "code": String(was_room.code),
			"rr": RoomRules.text(a_rules), "pl": true}
	if cloud.room_code == "" or not cloud.room_public or not cloud.in_room() \
			or String(cloud.group.get("leader", "")) != cloud.my_id or cloud.in_match_now():
		return {}
	var size := int(cloud.group.get("size", 1))
	var rules := RoomRules.sanitize(cloud.room_rules)
	return {"host": String(Game.profile.name), "name": String(rules.name), "size": size,
		"filled": clampi((cloud.group.get("members", []) as Array).size(), 1, 2 * size), "total": 2 * size,
		"rules": summary(rules, size > 1), "pw": cloud.room_pin != "", "code": cloud.room_code, "rr": RoomRules.text(rules)}


## The rules in a few words for a list row (the first two of RoomRules.summary).
static func summary(rules: Dictionary, team: bool) -> String:
	var parts: Array = RoomRules.summary(RoomRules.sanitize(rules), team)
	return " - ".join(parts.slice(0, 2)).left(FIELD_MAX)       # (what Game.clean_text keeps)


## Stops publishing and takes the card off the relay (the room closed, the lobby is left).
func stop(cloud: Cloud) -> void:
	if hosting == "" or (cloud and bool(my_fields(cloud).get("pl", false))):
		return                       # (the room's match: its card stays, PLAYING, Cloud keeps it said)
	hosting = ""
	_sent_sig = ""
	_resend_at = 0
	if cloud:
		cloud.publish_room_card({})


## The app goes to the background: nobody can join while it sleeps, so the card leaves the relay;
## `process` publishes it again when the app is back.
func away(cloud: Cloud) -> void:
	if hosting == "" or _sent_sig == "":
		return
	_sent_sig = ""
	_every = 0.0
	_resend_at = 0
	if cloud:
		cloud.publish_room_card({})


## The relay is back (Cloud): this phone's open room says its card again at once.
func again() -> void:
	_every = 0.0


## This phone's own room topic was cleared (an empty message) while its room is open and listed:
## someone else did that. The card is said again (the same bytes), RESEND_MS after the last time at
## the earliest.
func cleared(ticks := Time.get_ticks_msec()) -> void:
	if hosting == "" or _sent_sig == "" or _resend_at != 0:
		return
	_resend_at = maxi(ticks, _resent_ms + RESEND_MS)


## Every frame from the lobby (and from Cloud while the host is away in its room's match: no lobby
## then): this phone's PUBLIC room's card, again every CARD_EVERY_S and at once when what it says
## changed; cleared once the room is closed, private or gone. Once a frame, whoever calls.
func process(delta: float, cloud: Cloud, ticks := Time.get_ticks_msec()) -> void:
	if cloud == null or Engine.get_process_frames() == _frame:
		return
	_frame = Engine.get_process_frames()
	var f := my_fields(cloud)
	if f.is_empty():
		stop(cloud)
		return
	if hosting != String(f.code):
		hosting = String(f.code)
		_every = 0.0
		_sent_sig = ""
	_every -= delta
	var sig := str(f)
	if _every > 0.0 and sig == _sent_sig:
		if _resend_at != 0 and ticks >= _resend_at:
			_resend_at = 0
			_resent_ms = ticks
			cloud.publish_room_card(f, true)
		return
	if cloud.publish_room_card(f):
		_every = CARD_EVERY_S
		_sent_sig = sig
		_resend_at = 0
	else:
		_every = 2.0                 # offline: again soon
