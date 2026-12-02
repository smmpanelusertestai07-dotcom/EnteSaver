class_name NetRooms
extends RefCounted
## PUBLIC custom rooms: the LIVE room list of CUSTOM ROOM (LobbyFriends, the "rooms" page) and the
## count on SELECT MODE's CUSTOM ROOM button.
## A new room is PUBLIC unless its host switches that off on the create page (Cloud.room_public).
## A public room's host publishes a signed ROOM CARD every CARD_EVERY_S (and at once when its players
## change) as a retained message on its own topic Cloud.ROOT + "/rm/<host id>"
## (Cloud.publish_room_card), and clears it (an empty retained message) when the room closes, its
## match starts, the lobby is left or the app goes to the background. Every phone with the CUSTOM
## ROOM pages or SELECT MODE open listens to "/rm/+" (Cloud.start_rooms) and keeps the cards here
## (`take`); the list is emptied whenever that listening starts again (`reset`: a room closed while
## nobody listened here would otherwise stay as a ghost row).
## The card: {"t": "room", "v": 1, "id": host id, "pk": host's public key (PEM), "host": host
## name, "name": room name, "size": 1 | 2 | 4 (SOLO / DUO / SQUAD), "filled", "total" (2 x size),
## "rules": a short summary, "pw": a password is needed, "code": the 6-digit room ID, "ts": unix
## time, "sig": the host's RSA signature over card_text}. Checked like a player card: every field's
## type and length, the id is the key's hash and the topic's, the signature, one card per host (the
## topic), at most MAX_CARDS kept (the one heard longest ago goes), never a blocked host's and never
## this phone's own.
## LIVE: a card the relay KEPT (handed over when the listening starts) is listed when its time is
## within MAX_AGE_S of this phone's clock (older: its host stopped refreshing it, the room is dead);
## a card its host sends while this phone listens is listed when it is newer than that host's last
## one and within LIVE_AGE_S of this phone's clock (a signed card is believed only for that long: an
## old one sent again by someone else lists nothing). A room leaves the list MAX_AGE_S after its last
## card was heard (a host gone without clearing its card), and at once with its host's empty message.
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

## id -> {"id", "host", "name", "size", "filled", "total", "rules", "pw", "code", "ts", "seen" (this
## phone's tick clock when the card was heard, ms), "first" (the order rooms came in: the list's)}
var cards := {}
## The room this phone publishes (its code), "" when none.
var hosting := ""
var _every := 0.0
var _sent_sig := ""
var _gone := {}                    # id -> ts: the card its host took back (the same one again is no new room)
var _order := 0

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


## A card as published: `fields` (host, name, size, filled, total, rules, pw, code) signed with `key`
## (the private key of `pk`; tests make cards with their own keys).
static func card_json(fields: Dictionary, id: String, pk: String, ts: int, key: CryptoKey) -> String:
	var d := {"t": "room", "v": 1, "id": id, "pk": pk, "host": String(fields.get("host", "")), "name": String(fields.get("name", "")),
		"size": int(fields.get("size", 1)), "filled": int(fields.get("filled", 0)), "total": int(fields.get("total", 2)),
		"rules": String(fields.get("rules", "")), "pw": fields.get("pw", false), "code": String(fields.get("code", "")), "ts": ts}
	d.sig = Marshalls.raw_to_base64(Crypto.new().sign(HashingContext.HASH_SHA256, card_text(d).sha256_buffer(), key))
	return JSON.stringify(d)


static func _whole(v: Variant, lo: int, hi: int) -> bool:
	return (v is int or v is float) and float(v) == floorf(float(v)) and float(v) >= lo and float(v) <= hi


## Whether a card's time is one this phone's clock takes for current: at most MAX_AGE_S old, at
## most FUTURE_S ahead.
static func fresh(ts: int, now: int) -> bool:
	return ts <= now + FUTURE_S and now - ts <= MAX_AGE_S


## A card off the broker (anyone can publish one) from topic owner `topic_id`: the cleaned entry, or
## {} when anything is wrong (see the header). `me`: this phone's id (its own card is not listed).
## any_age: the card's time is not held against this phone's clock here (`take` has done it).
static func check(payload: PackedByteArray, topic_id: String, now: int, me := "", any_age := false) -> Dictionary:
	if payload.is_empty() or payload.size() > Cloud.MAX_MESSAGE:
		return {}
	var d: Variant = JSON.parse_string(payload.get_string_from_utf8())
	if not d is Dictionary or String((d as Dictionary).get("t", "")) != "room" or not _whole(d.get("v"), 1, 1):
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
	if code.length() != 6 or not code.is_valid_int() or String(d.pk).length() > PK_MAX or String(d.host).length() > FIELD_MAX \
			or String(d.rules).length() > FIELD_MAX or String(d.name).length() > RoomRules.NAME_MAX:
		return {}
	var id := String(d.id)
	var ts := int(d.ts)
	if id != topic_id or id == me or id != String(d.pk).sha256_text().left(32) or (not any_age and not fresh(ts, now)):
		return {}
	if Game.is_blocked(id) or not Cloud.verify_signed(String(d.pk), card_text(d), String(d.sig)):
		return {}
	var who := Game.clean_name(String(d.host))
	if who == "":
		who = "PLAYER"
	var room := Game.clean_name(String(d.name)).left(RoomRules.NAME_MAX)
	return {"id": id, "host": who, "name": room if room != "" else "%s'S ROOM" % who,
		"size": int(d.size), "filled": int(d.filled), "total": int(d.total), "rules": Game.clean_text(String(d.rules), FIELD_MAX),
		"pw": bool(d.pw), "code": code, "ts": ts}


## What a row shows of a card (its time aside): two cards alike here are the same row.
static func shown(e: Dictionary) -> String:
	return "%s|%s|%s|%d|%d|%d|%s|%s" % [String(e.get("code", "")), String(e.get("name", "")), String(e.get("host", "")), int(e.get("size", 1)),
		int(e.get("filled", 0)), int(e.get("total", 2)), String(e.get("rules", "")), str(bool(e.get("pw", false)))]


## A message on "/rm/<topic_id>": an empty one takes that host's card away, a good card replaces
## an older one of the same host. True when the list changed (a refreshed card that shows the same
## is no change). now: this phone's clock (unix s); kept: the relay's stored copy, handed over when
## the listening started (false: its host sent it just now); ticks: this phone's tick clock (ms).
func take(topic_id: String, payload: PackedByteArray, now: int, me := "", kept := true, ticks := Time.get_ticks_msec()) -> bool:
	if payload.is_empty():
		if not cards.has(topic_id):
			return false
		_gone[topic_id] = int(cards[topic_id].ts)
		if _gone.size() > 2 * MAX_CARDS:
			_gone.clear()
		cards.erase(topic_id)
		return true
	var held: Dictionary = cards.get(topic_id, {})
	var known := maxi(int(held.get("ts", -1)), int(_gone.get(topic_id, -1)))
	var ts_raw: Variant = _peek_ts(payload)
	if ts_raw == null or int(ts_raw) < known or (int(ts_raw) == known and (held.is_empty() or kept)):
		return false                 # (not newer than what is known of this host: no signature check spent on it)
	var ts := int(ts_raw)
	if ts > now + FUTURE_S or now - ts > (MAX_AGE_S if kept else LIVE_AGE_S):
		return false                 # a dead room's kept card, an old card sent again, a clock far off
	var e := check(payload, topic_id, now, me, true)
	if e.is_empty() or (ts == known and shown(held) == shown(e)):
		return false                 # (the same second and the same row: the same card again)
	e.seen = ticks - (clampi(now - ts, 0, MAX_AGE_S) * 1000 if kept else 0)
	if not held.is_empty() and String(held.code) == String(e.code):
		e.first = int(held.get("first", 0))
	else:
		_order += 1
		e.first = _order
	var changed := held.is_empty() or shown(held) != shown(e)
	cards[topic_id] = e
	while cards.size() > MAX_CARDS:
		var oldest := ""
		for k: String in cards:
			if oldest == "" or int(cards[k].get("seen", 0)) < int(cards[oldest].get("seen", 0)):
				oldest = k
		cards.erase(oldest)
	return changed


## The "ts" of a payload that looks like a card (null when it is none), before anything is checked.
static func _peek_ts(payload: PackedByteArray) -> Variant:
	if payload.size() > Cloud.MAX_MESSAGE:
		return null
	var d: Variant = JSON.parse_string(payload.get_string_from_utf8())
	if not d is Dictionary or not _whole((d as Dictionary).get("ts"), 0, 4102444800):
		return null
	return int((d as Dictionary).ts)


## The listening starts again (the page opened, the relay is back, REFRESH): nothing heard before
## counts, the relay hands over what is open now.
func reset() -> void:
	cards.clear()
	_gone.clear()


## The rooms to show: heard within MAX_AGE_S, no blocked host. Rooms with a free place first, full
## ones last; among those the room that came last on top (the order does not move while cards are
## refreshed). size: only that team size (1, 2, 4; 0 = all); open_only: only rooms with a free place.
func list(ticks := Time.get_ticks_msec(), size := 0, open_only := false) -> Array:
	var out: Array = []
	for k: String in cards.keys():
		var e: Dictionary = cards[k]
		if ticks - int(e.get("seen", ticks)) > MAX_AGE_S * 1000:
			cards.erase(k)
		elif not Game.is_blocked(k) and (size == 0 or int(e.size) == size) and not (open_only and is_full(e)):
			out.append(e)
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
		if is_full(a) != is_full(b):
			return is_full(b)
		if int(a.get("first", 0)) != int(b.get("first", 0)):
			return int(a.get("first", 0)) > int(b.get("first", 0))
		return String(a.get("code", "")) < String(b.get("code", "")))
	return out


static func is_full(e: Dictionary) -> bool:
	return int(e.get("filled", 0)) >= int(e.get("total", 2))


## How many rooms are listed and how many of them have a free place: {"rooms", "open"}.
func count(ticks := Time.get_ticks_msec()) -> Dictionary:
	var all := list(ticks)
	return {"rooms": all.size(), "open": all.filter(func(e: Dictionary) -> bool: return not is_full(e)).size()}


## QUICK JOIN's room: one with a free place and no password, the one nearest to full first (it
## starts soonest), then the newest ({} when none). size: only that team size (0 = any).
func quick_pick(ticks := Time.get_ticks_msec(), size := 0) -> Dictionary:
	var best := {}
	for e: Dictionary in list(ticks, size, true):
		if bool(e.pw):
			continue
		if best.is_empty() or int(e.total) - int(e.filled) < int(best.total) - int(best.filled):
			best = e
	return best


## The listed card of a room ID ({} when none).
func by_code(code: String, ticks := Time.get_ticks_msec()) -> Dictionary:
	for e: Dictionary in list(ticks):
		if String(e.code) == code:
			return e
	return {}


## What this phone's public room card says now ({} when it hosts no public room, or its match runs).
static func my_fields(cloud: Cloud) -> Dictionary:
	if cloud == null or cloud.room_code == "" or not cloud.room_public or not cloud.in_room() \
			or String(cloud.group.get("leader", "")) != cloud.my_id or cloud.in_match_now():
		return {}
	var size := int(cloud.group.get("size", 1))
	var rules := RoomRules.sanitize(cloud.room_rules)
	return {"host": String(Game.profile.name), "name": String(rules.name), "size": size,
		"filled": clampi((cloud.group.get("members", []) as Array).size(), 1, 2 * size), "total": 2 * size,
		"rules": summary(rules, size > 1), "pw": cloud.room_pin != "", "code": cloud.room_code}


## The rules in a few words for a list row (the first two of RoomRules.summary).
static func summary(rules: Dictionary, team: bool) -> String:
	var parts: Array = RoomRules.summary(RoomRules.sanitize(rules), team)
	return " - ".join(parts.slice(0, 2)).left(FIELD_MAX)       # (what Game.clean_text keeps)


## Stops publishing and clears the card from the relay (the room closed, the lobby is left).
func stop(cloud: Cloud) -> void:
	if hosting == "":
		return
	hosting = ""
	_sent_sig = ""
	if cloud:
		cloud.publish_room_card({})


## The app goes to the background: nobody can join while it sleeps, so the card leaves the relay;
## `process` publishes it again when the app is back.
func away(cloud: Cloud) -> void:
	if hosting == "" or _sent_sig == "":
		return
	_sent_sig = ""
	_every = 0.0
	if cloud:
		cloud.publish_room_card({})


## Every frame from the lobby: this phone's PUBLIC room's card, again every CARD_EVERY_S and at once
## when what it says changed; cleared once the room is closed, private or gone.
func process(delta: float, cloud: Cloud) -> void:
	if cloud == null:
		return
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
		return
	if cloud.publish_room_card(f):
		_every = CARD_EVERY_S
		_sent_sig = sig
	else:
		_every = 2.0                 # offline: again soon
