class_name RoomRules
extends RefCounted
## A CUSTOM ROOM's rules: the one object every arena plays them by (arena.gd 1 vs 1, team_arena.gd
## DUO / SQUAD). The host sets them on the room's create page (GAME tab, LobbyFriends); they travel
## to every phone in the room with the room's own messages, tagged by the host (Cloud: "rin" / the
## room group's roster carry `text()`, the 1 vs 1's start carries it too), and each phone reads them
## back with `parse()`. A match that is not a room's (training, QUICK MATCH, a duel, a group's own
## match, PLAY WITHOUT INTERNET) has none: `active()` is then DEFAULTS, today's rules exactly.
##
## Keys (DEFAULTS = today's rules):
##   rounds  the rounds a side needs to win (1-7; 5 = the 1 vs 1's own, a team room starts on 4)
##   ammo    unlimited reserve ammo           walls / frags  unlimited walls / frags (up to a cap)
##   throw   walls and frags at all (false: none in the round)
##   hp      every fighter's health (200 = today's; 150, 100 or 50 = lower, heals stop there)
##   speed   movement speed, % (100 = today's)        jump  jump height, % (100 = today's)
##   gun     "pick" (today's: the pick panel), "fixed" (`gun_id` the whole match) or "random"
##           (a gun drawn for every pick, alike on every phone: Cloud.match_seed)
##   gun_id  the gun of "fixed"                       zone  the safe zone closes (false: never)
##   aim     aim assist allowed (false: manual aim for everyone, whatever their setting)
##   name    the room's name (shown in the room's lobby)
## Older builds (1.8.0) read only rounds / ammo / walls / frags (Cloud.rules_from) and play a DUO /
## SQUAD room by today's rules whatever the room's: a SOLO room whose other rules are not the
## defaults (`needs_new()`), and a team room whose rules are not CLASSIC (`is_classic(r, true)`), do
## not let such a phone in (Cloud._on_room_ask).

const DEFAULTS := {"rounds": 5, "ammo": false, "walls": false, "frags": false, "throw": true, "hp": 200, "speed": 100,
	"jump": 100, "gun": "pick", "gun_id": "ar", "zone": true, "aim": true, "name": ""}
const ROUNDS := [1, 3, 4, 5, 7]
const HP := [200, 150, 100, 50]
const SPEED := [100, 50, 75, 125, 150]
const JUMP := [100, 150, 200]
const GUNS := ["pick", "fixed", "random"]
const TEXT_V := 1                        # the first field of text(): its layout
const NAME_MAX := 24
## The keys an older build does not know: any of them off its default needs this build.
const NEW_KEYS := ["throw", "hp", "speed", "jump", "gun", "zone", "aim"]

var rules: Dictionary = DEFAULTS.duplicate()
var custom := false                      # a room's rules (false: a normal match, DEFAULTS)


func _init(from: Variant = null) -> void:
	if from is Dictionary and not (from as Dictionary).is_empty():
		rules = sanitize(from)
		custom = true


## The rules the match being played goes by: the room's (Game.room_rules, set when a room's
## session starts) online, else today's.
static func active() -> RoomRules:
	if Game.online and Game.room_rules is Dictionary and not Game.room_rules.is_empty():
		return RoomRules.new(Game.room_rules)
	return RoomRules.new()


## Rules from untrusted data: known keys only, each value one of its choices (else the default).
static func sanitize(v: Variant) -> Dictionary:
	var out := DEFAULTS.duplicate()
	if not v is Dictionary:
		return out
	var d := v as Dictionary
	var r: Variant = d.get("rounds", 5)
	if typeof(r) == TYPE_INT or typeof(r) == TYPE_FLOAT:
		out.rounds = clampi(int(r), 1, 7)
	for k in ["ammo", "walls", "frags"]:
		out[k] = d.get(k, false) == true
	for k in ["throw", "zone", "aim"]:
		out[k] = not (typeof(d.get(k)) == TYPE_BOOL and d.get(k) == false)
	out.hp = _choice(d.get("hp"), HP, 200)
	out.speed = _choice(d.get("speed"), SPEED, 100)
	out.jump = _choice(d.get("jump"), JUMP, 100)
	out.gun = String(d.gun) if typeof(d.get("gun")) == TYPE_STRING and String(d.gun) in GUNS else "pick"
	out.gun_id = String(d.gun_id) if typeof(d.get("gun_id")) == TYPE_STRING and String(d.gun_id) in Weapons.PICKABLE else Weapons.DEFAULT_PICK
	out.name = clean_name(String(d.name)) if typeof(d.get("name")) == TYPE_STRING else ""
	return out


## A room's name as every phone shows it: the letters Game.clean_text keeps and the apostrophe,
## NAME_MAX characters at most (a player's name is cut at Game.NAME_MAX, a room's is not: before
## this, "NIGHTFOX21'S ROOM" read "NIGHTFOX21S RO").
static func clean_name(t: String) -> String:
	var out := PackedStringArray()
	for part: String in t.replace("\u2019", "'").split("'"):
		out.append(Game.clean_text(part, NAME_MAX))
	var joined := "'".join(out).left(NAME_MAX)
	while joined.begins_with("'") or joined.ends_with("'") or joined.ends_with(" "):
		joined = joined.trim_prefix("'").trim_suffix("'").strip_edges()
	return joined


## The name of a room its host left unnamed.
static func default_name(who: String) -> String:
	return "%s'S ROOM" % who


static func _choice(v: Variant, choices: Array, fallback: int) -> int:
	if (typeof(v) == TYPE_INT or typeof(v) == TYPE_FLOAT) and int(v) in choices and float(v) == float(int(v)):
		return int(v)
	return fallback


## The rules as one line of text (what the host tags and the room's messages carry).
static func text(r: Dictionary) -> String:
	var s := sanitize(r)
	return JSON.stringify([TEXT_V, s.rounds, s.ammo, s.walls, s.frags, s.throw, s.hp, s.speed, s.jump, s.gun, s.gun_id,
		s.zone, s.aim, s.name])


## text() read back ({} when it is not one: too long, another layout, wrong types).
static func parse(t: Variant) -> Dictionary:
	if typeof(t) != TYPE_STRING or String(t).length() > 400 or not String(t).begins_with("["):
		return {}                    # (a free text, a paid card's rules typed by hand: not ours)
	var a: Variant = JSON.parse_string(String(t))
	if not a is Array or (a as Array).size() < 14 or not (a[0] is float or a[0] is int) or int(a[0]) != TEXT_V:
		return {}
	var keys := ["rounds", "ammo", "walls", "frags", "throw", "hp", "speed", "jump", "gun", "gun_id", "zone", "aim", "name"]
	var d := {}
	for i in keys.size():
		d[keys[i]] = a[i + 1]
	return sanitize(d)


## Whether an older build (which knows only rounds / ammo / walls / frags) would play these
## differently.
static func needs_new(r: Dictionary) -> bool:
	var s := sanitize(r)
	for k: String in NEW_KEYS:
		if s[k] != DEFAULTS[k]:
			return true
	return false


## Whether these are today's rules (rounds aside: `team` picks the default it is compared with).
static func is_classic(r: Dictionary, team := false) -> bool:
	var s := sanitize(r)
	for k: String in DEFAULTS:
		if k == "name":
			continue
		var want: Variant = (4 if team else 5) if k == "rounds" else DEFAULTS[k]
		if s[k] != want:
			return false
	return true


## The CLASSIC preset (today's rules) for a room of `size` (SOLO 1, DUO 2, SQUAD 4), keeping its name.
static func classic(size: int, room_name := "") -> Dictionary:
	var d := DEFAULTS.duplicate()
	d.rounds = 5 if size <= 1 else 4
	d.name = room_name
	return d


# ---------------------------------------------------------------- what the arenas read

func get_rounds() -> int:
	return int(rules.rounds)


## Movement speed factor (Fighter.rule_speed).
func speed_mult() -> float:
	return float(rules.speed) / 100.0


## Jump take-off speed factor (Fighter.rule_jump): the height grows with its square.
func jump_mult() -> float:
	return sqrt(float(rules.jump) / 100.0)


## Every fighter's health at a round's start and the most a heal brings back (Fighter.hp_max).
func hp() -> float:
	return float(rules.hp)


func throwables() -> bool:
	return bool(rules.throw)


func zone() -> bool:
	return bool(rules.zone)


func aim_assist() -> bool:
	return bool(rules.aim)


func unlimited_ammo() -> bool:
	return bool(rules.ammo)


## The walls ("wall") or frags ("grenade") one fighter may use in a round: `start` normally, none
## without throwables, `cap` when they are unlimited.
func throw_cap(kind: String, start: int, cap: int) -> int:
	if not throwables():
		return 0
	if bool(rules.get("walls" if kind == "wall" else "frags", false)):
		return cap
	return start


## Whether a pick round gives a gun without the pick panel (ONE GUN or RANDOM).
func gun_forced() -> bool:
	return custom and String(rules.gun) != "pick"


## The gun the round's pick gives without the pick panel: "fixed" its gun, "random" one drawn from
## `draw` (the same on every phone), "" = the pick panel as today.
func forced_gun(draw: int) -> String:
	match String(rules.gun):
		"fixed":
			return String(rules.gun_id)
		"random":
			var rng := RandomNumberGenerator.new()
			rng.seed = draw
			return String(Weapons.PICKABLE[rng.randi() % Weapons.PICKABLE.size()])
	return ""


## The rules as the room's RULE TABLE shows them (RoomPage, the list's rules sheet): rows [key,
## label, value, differs] in the table's order (ROUNDS TO WIN, HP, MOVEMENT SPEED, JUMP HEIGHT first:
## the four the folded table shows); `differs` = the value is not the CLASSIC preset's (yellow).
## WALLS AND FRAGS off: WALLS and FRAGS say NONE too (what the match gives, whatever their own
## switches hold).
static func table(r: Dictionary, team := false) -> Array:
	var s := sanitize(r)
	var c := classic(2 if team else 1)
	var gun := "YOUR PICK"
	match String(s.gun):
		"fixed":
			gun = String(Weapons.DEFS[String(s.gun_id)].name).to_upper() if Weapons.DEFS.has(String(s.gun_id)) else "ONE GUN"
		"random":
			gun = "RANDOM"
	var thrown := bool(s.throw)
	var rows := [
		["rounds", "ROUNDS TO WIN", str(int(s.rounds)), int(s.rounds) != int(c.rounds)],
		["hp", "HP", str(int(s.hp)), int(s.hp) != int(c.hp)],
		["speed", "MOVEMENT SPEED", "%d%%" % int(s.speed), int(s.speed) != int(c.speed)],
		["jump", "JUMP HEIGHT", "%d%%" % int(s.jump), int(s.jump) != int(c.jump)],
		["gun", "GUNS", gun, String(s.gun) != String(c.gun)],
		["throw", "WALLS AND FRAGS", "YES" if thrown else "NONE", thrown != bool(c.throw)],
		["walls", "WALLS", ("UNLIMITED" if bool(s.walls) else "NORMAL") if thrown else "NONE",
			bool(s.walls) != bool(c.walls) or thrown != bool(c.throw)],
		["frags", "FRAGS", ("UNLIMITED" if bool(s.frags) else "NORMAL") if thrown else "NONE",
			bool(s.frags) != bool(c.frags) or thrown != bool(c.throw)],
		["ammo", "AMMO", "UNLIMITED" if bool(s.ammo) else "NORMAL", bool(s.ammo) != bool(c.ammo)],
		["zone", "SAFE ZONE", "CLOSES" if bool(s.zone) else "NEVER", bool(s.zone) != bool(c.zone)],
		["aim", "AIM ASSIST", "ALLOWED" if bool(s.aim) else "OFF", bool(s.aim) != bool(c.aim)],
	]
	return rows


## The rules as short lines for the room's lobby (SlotPanel's RULES strip, the room tab).
static func summary(r: Dictionary, team := false) -> PackedStringArray:
	var s := sanitize(r)
	var out := PackedStringArray()
	out.append("FIRST TO %d" % int(s.rounds))
	if is_classic(s, team) and int(s.rounds) == (4 if team else 5):
		out.append("CLASSIC RULES")
		return out
	if int(s.hp) != 200:
		out.append("HP %d" % int(s.hp))
	if int(s.speed) != 100:
		out.append("SPEED %d%%" % int(s.speed))
	if int(s.jump) != 100:
		out.append("JUMP %d%%" % int(s.jump))
	match String(s.gun):
		"fixed":
			out.append("GUN: " + String(Weapons.DEFS[String(s.gun_id)].name) if Weapons.DEFS.has(String(s.gun_id)) else "ONE GUN")
		"random":
			out.append("RANDOM GUNS")
	if not bool(s.throw):
		out.append("NO WALLS OR FRAGS")
	else:
		if bool(s.walls):
			out.append("UNLIMITED WALLS")
		if bool(s.frags):
			out.append("UNLIMITED FRAGS")
	if bool(s.ammo):
		out.append("UNLIMITED AMMO")
	if not bool(s.zone):
		out.append("NO ZONE")
	if not bool(s.aim):
		out.append("NO AIM ASSIST")
	return out
