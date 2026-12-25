extends RefCounted
## Unit tests of the guns' numbers (run from tests/run_tests.gd, which counts the checks):
## - the pick's stat panel comes from the numbers: Weapons.stat_bars is the documented scale of
##   each stat applied to a gun's own numbers (the same scale for every gun), better numbers give a
##   longer bar, every bar is 0..100;
## - on every stat, every two guns whose bars in the reference roster's in-game armoury differ by
##   ORDER_GAP px or more keep that order (ARMORY, design/WEAPONS.txt); RELOAD SPEED, ACCURACY,
##   MOVEMENT SPEED and ARMOR PENETRATION read as the armoury's own bars (px / 1.42) within a point
##   (the shotguns' and the scoped bolt rifles' accuracy aside, in the direction written), DAMAGE,
##   RATE OF FIRE and RANGE (our own units) as PANEL;
## - the magazines: the armoury's sizes; the MAGAZINE's "5 -> 7";
## - the shots and the time to kill through the round's level 2 armour at 5, 15 and 30 m, every
##   pellet on the target, each hit rounded as Fighter.hit_points does (STK, design/WEAPONS.txt);
##   limbs as the body; no pistol kills faster than any rifle at 15 m;
## - the movement: each gun its own, none faster than GUN_MOVE_MAX (1.16:
##   the SMGs, the pistols below them), the fists 1.2;
## - the kits: the fixed attachments, each with its line and the numbers it lies in;
## - the round's kit: level 2 armour (helmet 45 %, vest 35 %, a quarter of an explosion), 2 med kits
##   of 75 HP in 4 s, 2 shield walls of 600 HP, 1 frag; a punch does through the vest what it did
##   before, the frag at least 60 anywhere in its blast; HOW TO PLAY and the loading tip say so;
## - the pick shows the panel: at 1280x720 and 1560x720 the eight stats and the chips fit under the
##   cards, above SELECT, inside the panel, and the panel stays clear of the HP bar;
## - the online guard: a build with the numbers before (up to 1.13.0: no "wv" in its room
##   handshake, protocol 2 on the local network, "seek2" in a QUICK MATCH) never plays this one: a
##   1 vs 1's handshake without this build's version starts no match on either side (the phone
##   leaves, says "bye", tells its player why), an all-human match's member without it is LEFT from
##   the start, a host without it means no match; the same version starts the match as before.

## The reference roster's in-game armoury (read on 9 Dec 2026, after its April 2026 update), per our
## gun: each bar's length in px of its 142 px track - DAMAGE, RATE OF FIRE, RANGE, RELOAD SPEED,
## MAGAZINE (the bare gun's rounds, not px), ACCURACY, MOVEMENT SPEED, ARMOR PENETRATION. (Until
## 1.14.0 the panel followed an older public list whose order differed on six of these bars.)
const ARMORY := {
	"ar": [56, 79, 107, 100, 30, 73, 97, 11],
	"ak": [65, 75, 103, 89, 30, 54, 97, 14],
	"groza": [61, 79, 108, 100, 30, 114, 97, 42],
	"smg": [49, 122, 46, 100, 20, 48, 128, 14],
	"bizon": [53, 107, 50, 89, 25, 70, 128, 0],
	"lever": [129, 56, 19, 93, 2, 13, 107, 11],
	"sg": [123, 53, 13, 65, 6, 13, 103, 0],
	"pistol": [94, 45, 115, 111, 7, 41, 117, 0],
	"sniper": [140, 24, 139, 59, 5, 135, 82, 14],
	"kar98k": [117, 27, 127, 52, 5, 135, 82, 77],
	"sks": [81, 48, 134, 74, 10, 131, 87, 14],
	"m1917": [65, 81, 39, 70, 12, 51, 117, 28],
	"sidearm": [44, 59, 47, 139, 17, 57, 117, 0],
}
## Two bars this many px apart or more are in a clear order (closer ones may be a reading's error).
## (changed on purpose in 1.14.0, review: 5 px let the WREN 9's RANGE pass the BIZON's, and the
## M4A1's DAMAGE and the snipers' RATE OF FIRE tie, 3 px apart in the armoury; 3 whole px are the
## reviewer's 1.5 of 100, three times a reading's error of a pixel)
const ORDER_GAP := 3
## The bars that read as the armoury's own (its px / 1.42), and how far they may sit from it.
const AS_ARMORY := {"RELOAD SPEED": 1.0, "ACCURACY": 1.0, "MOVEMENT SPEED": 0.5, "ARMOR PENETRATION": 0.5}
## Bars apart from the armoury's on purpose (design/WEAPONS.txt), with the side they are on: aimed,
## the scoped bolt rifles have no spread (above); the shotguns keep their pellet cone (below).
## The M4A1 is the light rifle: a little quicker on its feet than the others (numbers 4).
const APART := {"sniper": {"ACCURACY": 1}, "kar98k": {"ACCURACY": 1}, "lever": {"ACCURACY": -1}, "sg": {"ACCURACY": -1}, "ar": {"MOVEMENT SPEED": 1}}
## Two guns the other way round than in the armoury, on purpose, [the one behind, the one before it]: the marksman rifle's bullet
## does more to a body than its bar says (numbers 3), the light rifle walks with the light shotgun and the sidearm carries across a
## hall, not a room (numbers 4).
const TURNED := {"DAMAGE": [["pistol", "sks"]], "MOVEMENT SPEED": [["sg", "ar"]], "RANGE": [["bizon", "sidearm"]]}
## Our DAMAGE, RATE OF FIRE and RANGE bars (our own units: damage and falloff are ours).
## (changed on purpose in 1.14.0, review, the armoury's order 3 px apart: the BIZON's DAMAGE 54 ->
## 53, the FALCON SR's RATE OF FIRE 26.67 -> 25.71 and the KAR98K's 26.67 -> 27.06 (1.13.0's
## tempos), the WREN 9's RANGE 29 -> 19)
const PANEL := {
	"ar": [39.40, 56.19, 79.00], "ak": [43.37, 52.93, 73.00], "groza": [40.39, 56.19, 77.00], "smg": [26.27, 88.99, 19.00],
	"bizon": [33.93, 71.96, 22.20], "lever": [92.20, 38.40, 12.00], "sg": [87.10, 35.40, 10.00], "pistol": [66.20, 31.06, 81.00],
	"sniper": [100.00, 16.80, 97.90], "kar98k": [83.75, 18.25, 84.00], "sks": [67.50, 33.75, 94.30], "m1917": [42.13, 56.19, 18.00],
	"sidearm": [25.17, 50.32, 27.00],
}

## Shots to kill [body, head, limb] at 5, 15 and 30 m through level 2 armour (200 HP), and the time
## to kill with body shots there (s: the shots' intervals and the reloads between).
const STK := {
	"ar": [[9, 3, 9], [9, 3, 9], [9, 3, 9]],
	"ak": [[7, 3, 7], [7, 3, 7], [7, 3, 7]],
	"groza": [[7, 3, 7], [7, 3, 7], [7, 3, 7]],
	"smg": [[13, 4, 13], [15, 5, 15], [29, 12, 29]],
	"bizon": [[10, 4, 10], [11, 5, 11], [17, 8, 17]],
	"lever": [[2, 1, 2], [5, 3, 5], [5, 4, 5]],
	"sg": [[2, 2, 2], [7, 5, 7], [7, 5, 7]],
	"pistol": [[4, 1, 4], [4, 1, 4], [4, 1, 4]],
	"sniper": [[2, 1, 2], [2, 1, 2], [2, 1, 2]],
	"kar98k": [[2, 1, 2], [2, 1, 2], [2, 1, 2]],
	"sks": [[4, 1, 4], [4, 1, 4], [4, 1, 4]],
	"m1917": [[7, 3, 7], [9, 3, 9], [14, 5, 14]],
	"sidearm": [[14, 5, 14], [15, 6, 15], [19, 7, 19]],
}
## (changed on purpose in 1.14.0, review: the FALCON SR 1.35 -> 1.40 s and the KAR98K 1.35 -> 1.30 s,
## 1.13.0's tempos in the armoury's order; the WREN 9 at 15 and 30 m was 1.50 and 2.34 s; the M1917
## at 15 and 30 m was 0.50 and 0.90 s, under the AK47's and the M4A1's at 15 m and the SMGs' at 30)
const TTK := {
	"ar": [1.33, 1.33, 1.33], "ak": [1.10, 1.10, 1.10], "groza": [1.00, 1.00, 1.00],
	"smg": [0.79, 0.92, 3.45], "bizon": [0.89, 0.99, 1.58], "lever": [0.33, 4.73, 4.73],
	"sg": [0.40, 4.79, 4.79], "pistol": [1.60, 1.60, 1.60], "sniper": [1.80, 1.80, 1.80],
	"kar98k": [1.45, 1.45, 1.45], "sks": [1.35, 1.35, 1.35], "m1917": [1.00, 1.33, 4.41],
	"sidearm": [2.59, 2.79, 4.73],
}
const RANGES := [5.0, 15.0, 30.0]
const KITS := {
	"ar": ["MUZZLE", "FOREGRIP", "STOCK"], "smg": ["MAGAZINE"], "lever": [], "sg": ["STOCK"], "pistol": [],
	"sniper": ["SCOPE 8X", "MAGAZINE"], "ak": ["MUZZLE", "FOREGRIP"], "groza": ["MUZZLE", "FOREGRIP", "SCOPE 2X"],
	"bizon": ["MUZZLE", "STOCK"], "m1917": ["FOREGRIP", "STOCK"], "sks": ["SCOPE 2X", "MUZZLE"],
	"kar98k": ["SCOPE 8X"], "sidearm": [],
}

var t: Node


## A Cloud that keeps the room messages and the relay messages it would send.
class SentCloud extends Cloud:
	var sent: Array = []
	var posted: Array = []

	func _room_send(d: Dictionary) -> void:
		sent.append(d.duplicate())

	func _publish_json(topic: String, d: Dictionary) -> void:
		posted.append([topic, d.duplicate()])


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._bars_from_numbers()
	me._armory_order()
	me._magazines()
	me._shots_to_kill()
	me._movement()
	me._kits()
	me._round_kit()
	me._panel_fits()
	me._online_guard()
	me._room_guard()
	me._resume_guard()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


## The guns in the table: the pick grid and the sidearm.
func _guns() -> Array:
	return Weapons.PICKABLE + [Weapons.SIDEARM]


## The stat panel by the scales written in Weapons and design/WEAPONS.txt, worked out here again.
static func _documented(d: Dictionary) -> Array:
	var pull := float(d.damage) * int(d.pellets)
	var dmg := 0.0
	if pull <= 36.0: dmg = pull * 39.4 / 36.0
	elif pull <= 90.0: dmg = 39.4 + (pull - 36.0) * 26.8 / 54.0
	else: dmg = minf(66.2 + (pull - 90.0) * 33.8 / 130.0, 100.0)
	var rate := 1.0 / float(d.interval)
	var rof := 0.0
	if rate <= 0.5: rof = rate * 32.4
	elif rate <= 2.0: rof = 16.2 + (rate - 0.5) * 10.8
	elif rate <= 6.0: rof = 32.4 + (rate - 2.0) * 23.7 / 4.0
	elif rate <= 12.0: rof = 56.1 + (rate - 6.0) * 23.2 / 6.0
	else: rof = minf(79.3 + (rate - 12.0) * 12.3 / 4.0, 91.6)
	var cone := float(d.spread_ads) + minf(float(d.spread_per_shot), float(d.spread_max))
	return [dmg, rof, (float(d.falloff_start) + float(d.range)) * 0.5, 111.8 / maxf(float(d.reload), 0.1), int(d.mag),
		100.0 * exp(-cone / 0.75), 68.3 + (Weapons.move_mult(d) - 1.0) * 21.8 / 0.16, float(d.pen) * 100.0]


func _bars_from_numbers() -> void:
	_check(Weapons.STATS == ["DAMAGE", "RATE OF FIRE", "RANGE", "RELOAD SPEED", "MAGAZINE", "ACCURACY", "MOVEMENT SPEED", "ARMOR PENETRATION"],
		"the stat panel lists the reference roster's eight armoury stats in its order")
	for id: String in _guns():
		var bars := Weapons.stat_bars(id)
		var want := _documented(Weapons.DEFS[id])
		var same := bars.size() == Weapons.STATS.size()
		for k in Weapons.STATS.size():
			var key: String = Weapons.STATS[k]
			same = same and absf(float(bars.get(key, -1.0)) - float(want[k])) < 0.001
			if key != "MAGAZINE":
				_check(float(bars.get(key, -1.0)) >= 0.0 and float(bars.get(key, 101.0)) <= 100.0, "%s: %s inside 0..100" % [id, key])
		_check(same, "%s: every bar is the documented scale of its numbers (%s)" % [id, str(bars)])
	# Better numbers, a longer bar: the M4A1 with each number improved.
	var ar: Dictionary = Weapons.DEFS.ar
	var base := Weapons.stats_of(ar)
	var better := {"DAMAGE": {"damage": 60.0}, "RATE OF FIRE": {"interval": 0.09}, "RANGE": {"falloff_start": 50.0, "range": 120.0},
		"RELOAD SPEED": {"reload": 1.4}, "MAGAZINE": {"mag": 40}, "ACCURACY": {"spread_ads": 0.1},
		"MOVEMENT SPEED": {"move": 1.08}, "ARMOR PENETRATION": {"pen": 0.2}}
	for key: String in better:
		var d := ar.duplicate()
		d.merge(better[key], true)
		var s := Weapons.stats_of(d)
		var others_same := true
		for k: String in Weapons.STATS:
			if k != key:
				others_same = others_same and is_equal_approx(float(s[k]), float(base[k]))
		_check(float(s[key]) > float(base[key]) and others_same, "a better %s number gives a longer %s bar and moves no other" % [key, key])
	_check(is_equal_approx(Weapons._curve(36.0, Weapons.DAMAGE_CURVE), 39.4) and is_equal_approx(Weapons._curve(90.0, Weapons.DAMAGE_CURVE), 66.2) and is_equal_approx(Weapons._curve(220.0, Weapons.DAMAGE_CURVE), 100.0)
		and is_equal_approx(Weapons._curve(500.0, Weapons.DAMAGE_CURVE), 100.0) and is_equal_approx(Weapons._curve(6.0, Weapons.RATE_CURVE), 56.1),
		"the scales' fixed points: 36 HP = 39.4, 90 HP = 66.2, a 220 HP pull = 100 (and no more), 6 pulls a second = 56.1")
	_check(Weapons.stat_bars("no such gun") == Weapons.stat_bars(Weapons.DEFAULT_PICK), "an unknown gun reads as the default pick")


func _armory_order() -> void:
	var guns := _guns()
	for k in Weapons.STATS.size():
		var key: String = Weapons.STATS[k]
		var bad: Array = []
		for a: String in guns:
			var ours_a := _ours(a, k)
			var px_a := float(ARMORY[a][k])
			if key == "MAGAZINE" and ours_a != px_a:
				bad.append("%s %d rounds (the armoury %d)" % [a, int(ours_a), int(px_a)])
			if AS_ARMORY.has(key):
				var side := int((APART.get(a, {}) as Dictionary).get(key, 0))
				var off := ours_a - px_a / 1.42
				if (side == 0 and absf(off) > float(AS_ARMORY[key])) or (side != 0 and off * side <= 0.0):
					bad.append("%s %.2f (the armoury's bar %.2f)" % [a, ours_a, px_a / 1.42])
			var panel := ["DAMAGE", "RATE OF FIRE", "RANGE"].find(key)
			if panel >= 0 and absf(ours_a - float(PANEL[a][panel])) > 0.01:
				bad.append("%s %.2f (PANEL %.2f)" % [a, ours_a, float(PANEL[a][panel])])
			for b: String in guns:
				if [a, b] in (TURNED.get(key, []) as Array):
					continue
				if key != "MAGAZINE" and px_a - float(ARMORY[b][k]) >= ORDER_GAP and not ours_a > _ours(b, k):
					bad.append("%s %.2f vs %s %.2f (the armoury %d vs %d px)" % [a, ours_a, b, _ours(b, k), int(px_a), int(ARMORY[b][k])])
		_check(bad.is_empty(), "%s: the armoury's order between every two guns, its bars where they are ours (%s)" % [key, ", ".join(PackedStringArray(bad))])
	# (review: the order came from an older public list; in the armoury the BIZON is the steadier SMG)
	var acc := Weapons.STATS.find("ACCURACY")
	_check(_ours("bizon", acc) > _ours("smg", acc) and _ours("bizon", acc) > _ours("ak", acc)
		and float(Weapons.DEFS.bizon.recoil_v) <= float(Weapons.DEFS.smg.recoil_v) and float(Weapons.DEFS.bizon.recoil_v) <= float(Weapons.DEFS.ak.recoil_v),
		"the BIZON aims steadier than the MP40 and the AK47, with no more recoil")


## Our value of stat k for gun `id`: its bar, the bare gun's rounds for MAGAZINE.
func _ours(id: String, k: int) -> float:
	var d: Dictionary = Weapons.DEFS[id]
	if Weapons.STATS[k] == "MAGAZINE":
		return float(d.get("mag_base", d.mag))
	return float(Weapons.stat_bars(id)[Weapons.STATS[k]])


func _magazines() -> void:
	# (changed on purpose in 1.14.0, the armoury's sizes: the SKS holds 10 since the reference's
	# April 2026 update, the BRUTE .50 7 and the WREN 9 17; they held 16, 11 and 12)
	# (numbers 4: the MP40 comes with a MAGAZINE, 20 -> 28)
	var want := {"ar": 30, "ak": 30, "groza": 30, "smg": 28, "bizon": 25, "lever": 2, "sg": 6, "pistol": 7, "sniper": 7,
		"kar98k": 5, "sks": 10, "m1917": 12, "sidearm": 17}
	for id: String in want:
		_check(int(Weapons.DEFS[id].mag) == int(want[id]), "%s holds %d rounds (%d)" % [id, want[id], Weapons.DEFS[id].mag])
		_check(int(Weapons.DEFS[id].reserve) >= int(Weapons.DEFS[id].mag) * 2, "%s carries at least two spare magazines" % id)
	_check(Weapons.magazine_text("sniper") == "5 -> 7" and int(Weapons.DEFS.sniper.mag_base) == 5, "the FALCON SR's MAGAZINE: 5 -> 7")
	_check(Weapons.magazine_text("smg") == "20 -> 28" and int(Weapons.DEFS.smg.mag_base) == 20, "the MP40's MAGAZINE: 20 -> 28")
	_check(Weapons.magazine_text("ar") == "30" and Weapons.magazine_text("lever") == "2", "a gun without the MAGAZINE shows its rounds")
	_check(int(Weapons.stat_bars("sniper").MAGAZINE) == 7, "the stat panel's MAGAZINE is the rounds the gun holds")


func _shots_to_kill() -> void:
	var f := Bot.new()                     # (level 2 helmet and vest, as every fighter in a round)
	for id: String in STK:
		var d: Dictionary = Weapons.DEFS[id]
		for r in RANGES.size():
			var got: Array = []
			for zone: String in ["body", "head", "limb"]:
				var raw := Weapons.damage_at(d, float(d.damage), RANGES[r]) * Weapons.zone_mult(d, zone, RANGES[r]) * Weapons.pen_mult(d, zone)
				got.append(ceili(Fighter.MAX_HP / (f.hit_points(raw, zone) * int(d.pellets)) - 0.0001))
			_check(got == STK[id][r], "%s at %d m: %s shots kill (body / head / leg), want %s" % [id, int(RANGES[r]), str(got), str(STK[id][r])])
			var ttk := _ttk(d, int(got[0]))
			_check(absf(ttk - float(TTK[id][r])) < 0.006, "%s at %d m: %.2f s to kill with body shots, want %.2f" % [id, int(RANGES[r]), ttk, TTK[id][r]])
			_check(got[2] == got[0], "%s at %d m: a leg takes what the body takes (no limb multiplier since April 2026)" % [id, int(RANGES[r])])
	# (review: the M1917 at 0.30 s out-killed every rifle at 15 m; at 0.50 s it still out-killed the
	# AK47 and the M4A1) At 15 m, the rifles' range, no pistol kills faster than any rifle: each one
	# at least as slow as the slowest rifle (within 0.005 s, the sums' rounding).
	var slowest := 0.0
	var slow_id := ""
	for id: String in _guns():
		if String(Weapons.DEFS[id]["class"]) == "AR":
			var rifle := _ttk_at(f, Weapons.DEFS[id], 15.0)
			if rifle > slowest:
				slowest = rifle
				slow_id = id
	for id: String in _guns():
		if String(Weapons.DEFS[id]["class"]) == "PISTOL":
			var mine := _ttk_at(f, Weapons.DEFS[id], 15.0)
			_check(slow_id != "" and mine >= slowest - 0.005, "%s: %.2f s to kill at 15 m, no faster than any rifle (the slowest, %s, %.2f s)"
				% [id, mine, slow_id, slowest])
	f.free()
	# What the reference roster is known for, through level 2 armour.
	_check(STK.ar[0][0] >= 7 and STK.ar[0][0] <= 9 and STK.ar[0][1] == 3, "the M4A1: 7-9 body shots, 3 to the head")
	_check(STK.lever[0][0] == 2 and STK.sniper[0][0] == 2 and STK.sniper[0][1] == 1 and STK.kar98k[0][1] == 1 and STK.pistol[0][1] == 1,
		"two shells of the M1887, two body shots of the heavy sniper, one to the head of the bolt rifles and the hand cannon")


## The time to kill with `n` hits: the shots' intervals and the reloads between.
static func _ttk(d: Dictionary, n: int) -> float:
	return (n - 1) * float(d.interval) + ((n - 1) / int(d.mag)) * float(d.reload)


## The time to kill with body shots at `dist` metres through `f`'s armour.
static func _ttk_at(f: Fighter, d: Dictionary, dist: float) -> float:
	var raw := Weapons.damage_at(d, float(d.damage), dist) * Weapons.pen_mult(d, "body")
	return _ttk(d, ceili(Fighter.MAX_HP / (f.hit_points(raw, "body") * int(d.pellets)) - 0.0001))


func _movement() -> void:
	var fastest := 0.0
	for id: String in _guns():
		var m := Weapons.move_mult(Weapons.DEFS[id])
		fastest = maxf(fastest, m)
		_check(Weapons.DEFS[id].has("move"), "%s has its own movement speed" % id)
	_check(fastest <= Weapons.GUN_MOVE_MAX and is_equal_approx(Weapons.GUN_MOVE_MAX, 1.16),
		"no gun moves anyone faster than 1.16 x (the fastest now %.3f)" % fastest)
	var quick := (Weapons.DEFS.ar as Dictionary).duplicate()
	quick.move = 1.4
	_check(is_equal_approx(Weapons.move_mult(quick), Weapons.GUN_MOVE_MAX), "a gun's movement speed is capped at 1.16 x")
	_check(is_equal_approx(Weapons.move_mult(Weapons.DEFS.fists), 1.2) and Weapons.move_mult(Weapons.DEFS.fists) > fastest * 1.03,
		"the fists stay the fastest (1.2 x)")
	# (review: the armoury's fastest guns are the SMGs, the pistols next)
	var pistols_ok := true
	for id: String in _guns():
		if String(Weapons.DEFS[id]["class"]) == "PISTOL":
			pistols_ok = pistols_ok and Weapons.move_mult(Weapons.DEFS[id]) < Weapons.GUN_MOVE_MAX and Weapons.move_mult(Weapons.DEFS[id]) > 1.0
	_check(is_equal_approx(Weapons.move_mult(Weapons.DEFS.smg), Weapons.GUN_MOVE_MAX) and is_equal_approx(Weapons.move_mult(Weapons.DEFS.bizon), Weapons.GUN_MOVE_MAX)
		and pistols_ok, "the SMGs run at the guns' top speed, the pistols below them and above the rifles")


func _kits() -> void:
	for id: String in KITS:
		var d: Dictionary = Weapons.DEFS[id]
		_check(d.attach == KITS[id], "%s comes with %s (%s)" % [id, str(KITS[id]), str(d.attach)])
		for att: String in d.attach:
			var e: Dictionary = Weapons.ATTACH_EFFECT.get(att, {})
			var real := not e.is_empty() and Weapons.attach_effect(att, id) != ""
			for field: String in e.get("moves", []):
				real = real and d.has(field)
			_check(real, "%s's %s has its line and lies in numbers the gun has" % [id, att])
	_check(Weapons.attach_effect("MAGAZINE", "sniper") == "5 -> 7 ROUNDS" and Weapons.attach_effect("FOREGRIP", "ar") == "STEADIER LONG BURSTS",
		"the chips' lines: MAGAZINE 5 -> 7 ROUNDS, FOREGRIP STEADIER LONG BURSTS")
	_check(Weapons.NUMBERS_V == 4, "these numbers are the hit numbers' version 4 (the online guard)")


func _round_kit() -> void:
	_check(is_equal_approx(Weapons.HELMET_REDUCTION, 0.45) and is_equal_approx(Weapons.VEST_REDUCTION, 0.35),
		"level 2 armour: the helmet stops 45 %, the vest 35 %")
	_check(Fighter.MAX_HP == 200.0 and Fighter.START_MEDKITS == 2 and Fighter.HEAL_AMOUNT == 75.0 and Fighter.HEAL_TIME == 4.0,
		"200 HP, 2 med kits of 75 HP in 4 s")
	_check(Fighter.START_SHIELDS == 2 and ShieldWall.MAX_HP == 600.0 and Fighter.START_GRENADES == 1,
		"2 shield walls of 600 HP and 1 frag a round (the reference's Lone Wolf kit)")
	var f := Bot.new()
	_check(f.hit_points(float(Weapons.DEFS.fists.damage), "body") == 20.0, "a punch through the vest: the 19.5 (20) it always did")
	# (changed on purpose in 1.14.0, the reference's February 2025 update: a blast does at least 60
	# and the level 2 vest stops a quarter of it; it was 39 at 5 m, fading to nothing at 6 m)
	_check(is_equal_approx(Weapons.VEST_EXPLOSION, 0.25) and Grenade.MAX_DAMAGE == 130.0 and Grenade.MIN_DAMAGE == 60.0,
		"the frag: 130 at the centre, at least 60 in its blast; the vest stops a quarter of an explosion")
	_check(f.hit_points(Grenade.blast_at(0.0), "body") == 98.0 and f.hit_points(Grenade.blast_at(5.0), "body") == 45.0
		and f.hit_points(Grenade.blast_at(Grenade.RADIUS - 0.05), "body") == 45.0 and Grenade.blast_at(Grenade.RADIUS + 0.05) == 0.0,
		"a frag through the vest: 97.5 at the centre as before, 45 from 5 m to the edge of its blast, nothing past it")
	f.free()
	# HOW TO PLAY and the loading tips say the kit as it is.
	var items := {}
	for g: Array in HowToPlay.GROUPS:
		for it: Array in g[1]:
			items[String(it[0])] = it
	_check(String(items.v_medkit[1]).ends_with("x%d" % Fighter.START_MEDKITS) and String(items.v_wall[1]).ends_with("x%d" % Fighter.START_SHIELDS)
		and String(items.item_grenade[1]).ends_with("x%d" % Fighter.START_GRENADES),
		"HOW TO PLAY counts the round's med kits, shield walls and frags (%s, %s, %s)" % [items.v_medkit[1], items.v_wall[1], items.item_grenade[1]])
	var frag := "up to %d damage" % int(Grenade.MAX_DAMAGE)
	var tip := ""
	for line: String in Loading.TIPS:
		if line.begins_with("A frag"):
			tip = line
	_check(frag in String(items.item_grenade[2]).to_lower() and "vest stops a quarter" in String(items.item_grenade[2])
		and frag in tip and "stops a quarter" in tip, "HOW TO PLAY and the loading tip give the frag's damage and the vest's quarter")


func _panel_fits() -> void:
	for vs: Vector2 in [Vector2(1280, 720), Vector2(1560, 720)]:
		var p := HudPanels.new()
		p.size = vs
		p.pick_options = Weapons.PICKABLE.duplicate()
		p.pick_open = true
		p.pick_strip = RoundRules.picker_rows(9, true)
		var u := HudLayout.unit(vs)
		var at := "%dx%d" % [int(vs.x), int(vs.y)]
		var r := p.pick_rect()
		var sr := p.stats_rect()
		var last := p.card_rect(p.pick_options.size() - 1)
		var sel := p.select_rect()
		_check(Rect2(Vector2.ZERO, vs).encloses(r) and r.end.y <= vs.y * 0.93, "%s: the pick fits the screen above the HP bar (%s)" % [at, str(r)])
		_check(r.encloses(sr) and sr.position.y > last.end.y and sr.end.y < sel.position.y,
			"%s: the stat panel sits under the cards and above SELECT, inside the pick (%s)" % [at, str(sr)])
		var rows_ok := true
		for i in Weapons.STATS.size():
			var row := p.stat_rect(i)
			rows_ok = rows_ok and sr.grow(0.5).encloses(row) and row.size.y >= 18.0 and row.size.x >= 0.3 * u
			for j in i:
				rows_ok = rows_ok and not row.intersects(p.stat_rect(j))
		_check(rows_ok, "%s: the eight stats each get their own row of at least 18 px" % at)
		for id: String in Weapons.PICKABLE:
			p.pick_choice = id
			p._stats_for(id)
			var room := sel.position.x - 0.11 * u - (r.position.x + 0.03 * u)
			var fs := p.chip_size(room, u)
			_check(fs >= 11, "%s: %s's attachment chips fit at a readable size (%d px)" % [at, id, fs])
		p.pick_watch = "OTHER"
		_check(p.stats_h() == 0.0, "%s: the side that only watches the pick has no stat panel (no gun chosen there)" % at)
		p.free()


func _online_guard() -> void:
	var keys := Crypto.new()
	var older := "older-build".sha256_text().left(32)
	var invite := {"id": older, "name": "OLDER", "bundle": "default", "room": keys.generate_random_bytes(16).hex_encode(),
		"aes": keys.generate_random_bytes(32), "mac": keys.generate_random_bytes(32), "t": Time.get_ticks_msec()}
	var them := Cloud.new()
	them.my_id = older
	them._aes = invite.aes
	them._mac = invite.mac
	# This phone accepted a challenge from an older build (its "join" says no "wv").
	var cl := SentCloud.new()
	cl.my_id = "this-build".sha256_text().left(32)
	var heard := {"failed": [], "answered": [], "started": 0}
	cl.invite_failed.connect(func(who: String) -> void: heard.failed.append(who))
	cl.invite_answered.connect(func(ok: bool, who: String) -> void: heard.answered.append([ok, who]))
	cl.session_started.connect(func(_h: bool) -> void: heard.started += 1)
	cl._incoming = invite.duplicate()
	cl.answer(true)
	cl._tick_room(0.1)
	var said: Dictionary = cl.sent.back() if not cl.sent.is_empty() else {}
	_check(said.get("k") == "join" and Cloud.same_numbers(said), "this build's room handshake carries its gun numbers' version (%s)" % str(said))
	cl._on_room(them._room_packet({"k": "join"}))
	_check(not cl.in_session and heard.started == 0 and cl._room == "" and heard.failed == ["OLDER"] and cl.numbers_clash == "OLDER",
		"an older build's handshake starts no match: this phone leaves the room and says why")
	said = cl.sent.back() if not cl.sent.is_empty() else {}
	_check(said.get("k") == "ev" and said.get("e") == "bye", "and the older build hears 'bye' (a match it already loads ends, nothing counted)")
	# A newer build's (another version) is no better; this build's own starts the match.
	cl.numbers_clash = ""
	cl._incoming = invite.duplicate()
	cl.answer(true)
	cl._on_room(them._room_packet({"k": "join", "wv": Weapons.NUMBERS_V + 1}))
	_check(not cl.in_session and heard.failed.size() == 2, "a handshake with another version is refused alike")
	cl._incoming = invite.duplicate()
	cl.answer(true)
	cl._on_room(them._room_packet({"k": "joined", "wv": Weapons.NUMBERS_V}))
	said = cl.sent.back() if not cl.sent.is_empty() else {}
	_check(cl.in_session and heard.started == 1, "the same numbers: the match starts as before")
	cl.end_session("left")
	cl._incoming = invite.duplicate()
	cl.answer(true)
	cl._on_room(them._room_packet({"k": "join", "wv": Weapons.NUMBERS_V}))
	said = cl.sent.back() if not cl.sent.is_empty() else {}
	_check(cl.in_session and said.get("k") == "joined" and Cloud.same_numbers(said), "the answer to a 'join' carries the version too")
	cl.end_session("left")
	cl.free()
	# This phone challenged, an older build accepted: the challenge is called off ("can").
	var host := SentCloud.new()
	host.my_id = "this-host".sha256_text().left(32)
	var answers: Array = []
	host.invite_answered.connect(func(ok: bool, who: String) -> void: answers.append([ok, who]))
	host._outgoing = invite.duplicate()
	host._outgoing.quick = false
	host.is_host = true
	host._enter_room(host._outgoing)
	host._on_room(them._room_packet({"k": "join"}))
	var called_off := false
	for m: Array in host.posted:
		called_off = called_off or String((m[1] as Dictionary).get("t", "")) == "can"
	_check(not host.in_session and host._outgoing.is_empty() and host._room == "" and answers == [[false, "OLDER"]] and called_off
		and host.numbers_clash == "OLDER", "a challenge an older build accepted is called off, its sender told why")
	host.free()
	them.free()
	# An all-human match: a member with other numbers is LEFT from the start; the others play.
	var roster := [{"id": "a", "name": "A", "slot": 0, "team": 0}, {"id": "b", "name": "OLDER", "slot": 1, "team": 0},
		{"id": "c", "name": "C", "slot": 2, "team": 1}]
	var lead := SentCloud.new()
	lead.my_id = "a"
	lead.session_multi = true
	lead.is_host = true
	lead.session_host_id = "a"
	lead._room = "r1"
	lead.session_roster = roster.duplicate(true)
	lead._multi = {"ids": {"a": 0, "b": 1, "c": 2}, "seq": {}, "heard": {}, "live": {}, "ka": {}, "joined": {}, "left": {}, "state_t": {}, "t0": Time.get_ticks_msec()}
	var gone: Array = []
	lead.member_left.connect(func(id: String) -> void: gone.append(id))
	lead._multi_take({"k": "join", "f": "b", "n": 1}, "b")
	lead._multi_take({"k": "join", "f": "c", "n": 1, "wv": Weapons.NUMBERS_V}, "c")
	_check((lead._multi.left as Dictionary).has("b") and not (lead._multi.joined as Dictionary).has("b") and (lead._multi.joined as Dictionary).has("c")
		and lead.numbers_clash == "OLDER", "an all-human match's member with other gun numbers is LEFT from the start, the others join")
	lead._multi_start()
	said = lead.sent.back() if not lead.sent.is_empty() else {}
	_check(lead.in_session and gone == ["b"] and said.get("k") == "joined" and Cloud.same_numbers(said),
		"the match starts without it (the arena hears it LEFT); the host's 'joined' carries the version")
	lead.end_session("left")
	lead.free()
	# (review: a LEFT member never counted towards the start, so the host always waited JOIN_TIMEOUT_MS)
	var quick := SentCloud.new()
	quick.my_id = "a"
	for order: Array in [["b", "c"], ["c", "b"]]:
		quick.session_multi = true
		quick.is_host = true
		quick.session_host_id = "a"
		quick._room = "r1"
		quick.session_roster = roster.duplicate(true)
		quick._multi = {"ids": {"a": 0, "b": 1, "c": 2}, "seq": {}, "heard": {}, "live": {}, "ka": {}, "joined": {}, "left": {}, "state_t": {}, "t0": Time.get_ticks_msec()}
		for f: String in order:
			quick._multi_take({"k": "join", "f": f, "n": 1, "wv": Weapons.NUMBERS_V} if f == "c" else {"k": "join", "f": f, "n": 1}, f)
		_check(quick.in_session and (quick._multi.left as Dictionary).has("b"),
			"the other member in, the one with other numbers LEFT (%s first): the match starts at once, no JOIN_TIMEOUT_MS wait" % order[0])
		quick.end_session("left")
	var alone := [[]]
	quick.invite_failed.connect(func(who: String) -> void: alone[0].append(who))
	quick.session_multi = true
	quick.is_host = true
	quick._room = "r1"
	quick.numbers_clash = ""
	quick.session_roster = [roster[0], roster[1]]
	quick._multi = {"ids": {"a": 0, "b": 1}, "seq": {}, "heard": {}, "live": {}, "ka": {}, "joined": {}, "left": {}, "state_t": {}, "t0": Time.get_ticks_msec()}
	quick._multi_take({"k": "join", "f": "b", "n": 1}, "b")
	_check(not quick.in_session and not quick.session_multi and alone[0] == ["OLDER"],
		"the host whose only member has other numbers: no match, and the lobby is told why (ANOTHER VERSION)")
	quick.free()
	var mem := SentCloud.new()
	mem.my_id = "c"
	mem.session_multi = true
	mem.session_host_id = "a"
	mem._room = "r1"
	mem.session_roster = roster.duplicate(true)
	mem._multi = {"ids": {"a": 0, "b": 1, "c": 2}, "seq": {}, "heard": {}, "live": {}, "ka": {}, "joined": {}, "left": {}, "state_t": {}, "t0": Time.get_ticks_msec()}
	var told: Array = []
	mem.invite_failed.connect(func(who: String) -> void: told.append(who))
	mem._multi_take({"k": "joined", "f": "a", "n": 1}, "a")
	_check(not mem.in_session and not mem.session_multi and mem._room == "" and mem.numbers_clash == "A",
		"a host with other gun numbers: no match here at all")
	# (review: the clash was set but never shown on the group / room path; invite_failed is what the
	# lobby turns into ANOTHER VERSION, LobbyFriends._other_version, as for a 1 vs 1)
	_check(told == ["A"], "... and the lobby is told why: the host plays another version (%s)" % str(told))
	mem.free()
	# A new room forgets the last clash: only its own handshake can say the other plays other numbers
	# (the lobby would otherwise call a later decline from that player ANOTHER VERSION).
	var next := SentCloud.new()
	next.my_id = "next-phone".sha256_text().left(32)
	next.numbers_clash = "OLDER"
	next._enter_room(invite.duplicate())
	var forgot := next.numbers_clash == ""
	next._leave_room()
	next.numbers_clash = "A"
	next._multi_enter("r2", PackedByteArray(), PackedByteArray(), 2, roster.duplicate(true), "a")
	_check(forgot and next.numbers_clash == "", "a new room, a 1 vs 1's or an all-human match's, forgets the last clash")
	next.session_multi = false
	next._leave_room()
	next.free()
	# The local network and the QUICK MATCH search: the older build's never meet this one's.
	var lan := Lan.new()
	lan.my_id = "lan-phone"
	_check(Lan.PROTOCOL == 6 and lan.is_seek(JSON.stringify({"lw": 6, "t": "seek", "n": "0123456789abcdef"}).to_utf8_buffer())
		and not lan.is_seek(JSON.stringify({"lw": 2, "t": "seek", "id": "someone"}).to_utf8_buffer())
		and not lan.is_seek(JSON.stringify({"lw": 5, "t": "seek", "id": "someone"}).to_utf8_buffer()),
		"PLAY WITHOUT INTERNET: protocol 6, a protocol 2 or 5 phone (the numbers before) is not answered")
	lan.free()
	_check(Cloud.SEEK_KIND == "seek5" and Cloud.GSEEK_KIND == "gseek5",
		"QUICK MATCH searches under kinds the builds with the numbers before (seek4 / gseek4) do not hear")


## The custom rooms (review, critical: the version was checked only in the match's handshake, after a
## PAID CUSTOM room's START had taken every fee). Now at the door, before anyone pays or starts: the
## join ask says this build's gun numbers ("wv"); a host never lets in a build with other numbers
## (no "wv": up to 1.13.0; it reads ROOM IS FULL, the answer signed as that build checks it, and its
## game calls the paid join off); this build never goes into another version's room: a YES without
## its numbers, or a NO with others, is "version" (ROOM ... ITS HOST PLAYS ANOTHER VERSION), which
## ends the join, so a fee paid for it comes back (ServerApi.paid_alive / follow_paid). The answers'
## "wv" is signed; only a YES that proves the password ends a typed ID's join; a room's roster says
## the numbers too (a second line); the room's card says the version (NetRooms.SIGNS 3), so an older
## host's room is listed as UPDATE, not counted OPEN, never picked by QUICK JOIN.
func _room_guard() -> void:
	var host := SentCloud.new()
	host._use_key(Crypto.new().generate_rsa(2048))
	var guest := SentCloud.new()
	guest._use_key(Crypto.new().generate_rsa(2048))
	var old := Cloud.new()
	old._use_key(Crypto.new().generate_rsa(2048))
	var code := host.open_room("", {"name": "GATE"}, "654399", 2, true)
	var key := host._room_key(code, "")
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	guest._tick_room(0.1)
	var ask: Dictionary = {}
	for m: Array in guest.posted:
		if String(m[0]) == Cloud.ROOT + "/c/" + code and String((m[1] as Dictionary).get("t", "")) == "ask":
			ask = m[1]
	_check(Cloud.same_numbers(ask), "a room's join ask carries this build's gun numbers (%s)" % str(ask.get("wv")))
	var answer_to := func(c: SentCloud, to: String) -> Dictionary:
		for i in range(c.posted.size() - 1, -1, -1):
			if String(c.posted[i][0]) == Cloud.ROOT + "/u/" + to:
				return c.posted[i][1]
		return {}
	# an older build's ask (1.13.0: "rv", "an", "hv", no "wv") at a DUO room and at a SOLO one
	var old_an := "0011223344556677"
	var old_ask := {"t": "ask", "from": old.my_id, "name": "OLD", "bundle": "default", "pk": old._pk_pem,
		"mac": old._room_tag(key, "ask", old.my_id), "rv": RoomRules.TEXT_V, "an": old_an, "hv": 1}
	host._inbox_budget = 8.0
	host._on_room_ask(old_ask)
	var no: Dictionary = answer_to.call(host, old.my_id)
	_check(String(no.get("t", "")) == "rno" and bool(no.get("full", false)) and not no.has("wv") and not (host._grp.invited as Dictionary).has(old.my_id)
		and Cloud.verify_signed(host._pk_pem, Cloud.room_answer_text("rno", code, old.my_id, old_an, true, ""), String(no.get("sig", ""))),
		"a build with the numbers before is not let into the room: ROOM IS FULL, signed as it checks it (%s)" % str(no.get("t")))
	var solo := SentCloud.new()
	solo._use_key(Crypto.new().generate_rsa(2048))
	var solo_code := solo.open_room("", {}, "654398", 1, true)
	var solo_ask := old_ask.duplicate()
	solo_ask.mac = old._room_tag(solo._room_key(solo_code, ""), "ask", old.my_id)
	solo._inbox_budget = 8.0
	solo._on_room_ask(solo_ask)
	_check(solo.room_guest.is_empty() and String((answer_to.call(solo, old.my_id) as Dictionary).get("t", "")) == "rno" and solo.start_room_match() == false,
		"... nor into a SOLO room: no 1 vs 1 to START (its fee is never at stake)")
	solo.close_room()
	solo.free()
	# this build's ask: let in, the answer with the host's numbers, signed with them
	host._inbox_budget = 8.0
	host._on_room_ask(ask)
	var yes: Dictionary = answer_to.call(host, guest.my_id)
	var forged := yes.duplicate()
	forged.erase("wv")
	guest._on_room_answer(host.my_id, forged)
	_check(String(yes.get("t", "")) == "rin" and Cloud.same_numbers(yes) and guest.join_state == "asking" and not guest.in_room(),
		"this build's ask: YES with the host's numbers, which its signature covers (a copy without them is not the host's answer)")
	guest._on_room_answer(host.my_id, yes)
	_check(guest.join_state == "in" and guest.in_room(), "... and the YES lets the player in")
	host._on_group(guest._group_packet({"k": "gjoin", "name": "GUEST", "bundle": "default"}))
	guest._on_group(host._group_packet(host._roster_msg()))
	_check(not bool(guest._grp.joining) and Cloud.same_numbers(host._roster_msg()), "the room's roster says the host's numbers, and seats the player")
	var other := host._roster_msg()
	other.wv = Weapons.NUMBERS_V + 1
	other.status = "searching"
	guest._on_group(host._group_packet(other))
	_check(not guest.in_room() and guest.join_state == "" and guest.room_notice.contains("ANOTHER VERSION"),
		"a roster of the host with other numbers puts the player out: ANOTHER VERSION (a second line)")
	guest.room_notice = ""
	# a host of the numbers before (1.13.0: signed answers, no "wv"): never joined from here
	var ohost := Cloud.new()
	ohost._use_key(Crypto.new().generate_rsa(2048))
	var ocode := ohost.open_room("", {"name": "OLDER"}, "654397", 2, true)
	var okey := ohost._room_key(ocode, "")
	var old_yes := func(an: String) -> Dictionary:     # (an "" nonce: the answer goes unsigned, as a 1.10.x host's)
		var msg := ohost.room_yes(guest._pk_pem, okey, true)
		ohost._room_answer(guest.my_id, msg, an)
		return msg
	guest.join_room(ocode, "", {"id": ohost.my_id, "pk": ohost._pk_pem})
	guest._on_room_answer(ohost.my_id, old_yes.call(String(guest._join.an)))
	var refunds := not ServerApi.paid_alive({"role": "player", "code": ocode, "tid": "t9"}, "", guest.joining_code(), guest.join_state)
	_check(guest.join_state == "version" and not guest.in_room() and refunds,
		"an older version's YES: no keys taken, the join ends (ROOM ... ANOTHER VERSION) and a fee paid for it comes back")
	guest.join_room(code, "", {"id": host.my_id, "pk": host._pk_pem})
	var no_new := {"t": "rno", "from": host.my_id, "code": code, "full": true, "wv": Weapons.NUMBERS_V + 1}
	host._room_answer(guest.my_id, no_new, String(guest._join.an))
	guest._on_room_answer(host.my_id, no_new)
	_check(guest.join_state == "version", "a NO that says other numbers (a newer host's) reads ANOTHER VERSION, not FULL")
	# a typed ID: only the older host's YES that proves the password ends the join
	guest.join_room(ocode, "")
	var thief := Cloud.new()
	thief._use_key(Crypto.new().generate_rsa(2048))
	thief.open_room("9999", {"name": "THIEF"}, ocode, 2, true)     # (its own group's keys, another password)
	var tsec := thief._room_sec(guest._pk_pem)
	var bad := {"t": "rin", "from": thief.my_id, "code": ocode, "sec": tsec, "rt": thief._room_tag(thief._room_key(ocode, "9999"), "rin" + tsec, thief.my_id)}
	thief._room_answer(guest.my_id, bad, String(guest._join.an))
	guest._on_room_answer(thief.my_id, bad)
	_check(guest.join_state == "asking", "a typed ID: another version's YES without the password's proof changes nothing")
	guest._on_room_answer(ohost.my_id, old_yes.call(String(guest._join.an)))
	_check(guest.join_state == "version" and not guest.in_room() and String(guest._join.get("host", "")) == "",
		"... the real older host's YES ends it: ANOTHER VERSION, tied to nothing")
	# a 1.10.x host (unsigned, no "wv"): after the wait for a signed answer, ANOTHER VERSION
	guest.join_room(ocode, "")
	guest._on_room_answer(ohost.my_id, old_yes.call(""))
	guest._room_answer_late(Time.get_ticks_msec() + Cloud.ANSWER_WAIT_MS + 50)
	_check(guest.join_state == "version" and not guest.in_room(), "an unsigned YES without the numbers (a 1.10.x host's): ANOTHER VERSION after the wait")
	guest.leave_join()
	# the list: an older version's card (its "sv" below SIGNS) is UPDATE, not OPEN, never QUICK JOIN's
	var mine: Dictionary = JSON.parse_string(NetRooms.card_json({"host": "H", "name": "R", "size": 1, "filled": 1, "total": 2,
		"rules": "X", "pw": false, "code": "123456"}, "id", "pk", 1, Crypto.new().generate_rsa(1024)))
	var hub := NetRooms.new()
	var tk := Time.get_ticks_msec()
	var e13 := {"id": "h13".sha256_text().left(32), "name": "R13", "host": "H", "size": 1, "filled": 1, "total": 2, "rules": "", "pw": false,
		"code": "131313", "ts": int(Time.get_unix_time_from_system()), "seen": tk + 600000, "first": 1, "sv": 2, "rank": 2, "playing": false}
	hub.cards[String(e13.id)] = e13
	_check(NetRooms.SIGNS == 3 and int(mine.sv) == NetRooms.SIGNS and not NetRooms.joinable(e13) and hub.quick_pick(tk).is_empty()
		and RoomDetails.free_state(e13) == "update" and int(hub.count(tk).open) == 0,
		"the room's card says this version (sv %d); a 1.13.0 host's room (sv 2) is UPDATE: not OPEN, not QUICK JOIN's" % int(mine.get("sv", 0)))
	# PAID CUSTOM: JOIN on such a room's row says why and asks no fee, pays none, joins nothing
	var lf := LobbyFriends.new(null)
	var live := NetRooms.hub()
	var kept_cards := live.cards.duplicate(true)
	live.cards.clear()
	live.cards[String(e13.id)] = e13
	var cs := Game.cloud_service()
	var state_was := cs.join_state
	lf.join_paid({"code": "131313", "host": String(e13.id), "fee": 10, "paid": 0, "total": 2, "tid": "t13"})
	_check(lf._net_note.contains("MUST UPDATE") and cs.join_state == state_was and cs.joining_code() != "131313"
		and String(Server.paid.get("tid", "")) != "t13", "PAID CUSTOM: an older version's room is refused before its fee (%s)" % lf._net_note)
	live.cards = kept_cards
	lf.lan.friends = null              # (the lobby breaks this cycle in _exit_tree; this one has no lobby)
	for c: Cloud in [host, guest, old, ohost, thief]:
		c.close_room()
		c.free()


## Rejoining after an app update (review): the session file says the numbers its match was played with
## ("wv"); a file without them (up to 1.13.0) or with others is not entered again: the match counts as
## LEFT once, as one opened too late, and the file goes.
func _resume_guard() -> void:
	var at: Variant = Game.autotest
	var saved: Dictionary = Game.profile.duplicate(true)
	var keys := Crypto.new()
	var key := keys.generate_rsa(1024)
	var cl := Cloud.new()
	cl._use_key(key)
	cl.in_session = true
	cl._room = keys.generate_random_bytes(16).hex_encode()
	cl._aes = keys.generate_random_bytes(32)
	cl._mac = keys.generate_random_bytes(32)
	cl.opponent = {"id": "opp".sha256_text().left(32), "name": "OPP", "bundle": "default"}
	cl.is_host = true
	cl._in_match_unix = Time.get_unix_time_from_system()
	cl.note_match(true, 1, 0, "LONE WOLF")
	var d := cl.load_resume()
	_check(Cloud.same_numbers(d), "the session file keeps the numbers its match is played with")
	var again := Cloud.new()
	again._use_key(key)
	_check(again.try_resume() and again.in_session, "the same numbers: the match is rejoined as before")
	again._resume_off = true
	again.in_session = false
	again._room = ""
	var before := (Game.profile.history as Array).size()
	d.erase("wv")
	d.erase("f")
	var k := cl._resume_keys()
	var f := FileAccess.open(Cloud.resume_path(), FileAccess.WRITE)
	f.store_buffer(cl._seal(d, cl.my_id, 0, k[0], k[1]))
	f.close()
	var late := Cloud.new()
	late._use_key(key)
	_check(not late.try_resume() and not late.in_session and not FileAccess.file_exists(Cloud.resume_path())
		and (Game.profile.history as Array).size() == before + 1,
		"a file of the numbers before (no \"wv\": an update installed during the match): no rejoin, the match is LEFT once, the file goes")
	cl.in_session = false
	cl.clear_resume()
	for c: Cloud in [cl, again, late]:
		c.free()
	Game.profile = saved
	Game.autotest = at
