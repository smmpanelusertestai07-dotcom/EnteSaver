class_name Weapons
extends RefCounted
## Weapon data and shared ballistic helpers. Lone Wolf rules: before the round one gun is
## picked and BOTH fighters get it, with the sidearm and the fists (the kit: GUN, FISTS, SIDE).
## The guns follow the classic mobile battle-royale roster as its in-game armoury shows it (read
## in December 2026, after its April 2026 update): each armoury bar (damage, rate of fire, range,
## reload speed, magazine, accuracy, movement speed, armour penetration) is mapped onto our numbers
## by the fixed scales of stat_bars, so the guns keep the armoury's order on every bar (two guns
## whose bars differ visibly) and its magazine sizes; the shots to kill through the round's level 2
## armour follow from our own numbers (design/WEAPONS.txt: gun by gun, the bars, the numbers they
## drive, the shots and time to kill). The names are generic
## designations or our own, the models are ours: every gun has its own model and icon
## (`model` = assets/props/weapon_<id>.glb, built by tools/props/build_<id>.py; `icon` =
## assets/ui/icons/weapon_<id>.png, its side view), with its `attach` kit on the model.
##
## Damage = base x zone (head / body / limb) x range falloff x armour. Arms count as body, and since
## the reference's April 2026 update so do legs and feet ("limb": limb_mult 1.0 on every weapon, the
## vest covers them). Each gun comes with fixed attachments (`attach`, shown at the
## pick with ATTACH_EFFECT's line); their effect is already in its numbers: a SCOPE 2X aims at
## twice the hip view's zoom (ads_fov 37.27 against Player.FOV_HIP 68) and turns with the 2x Scope
## sensitivity (Player.sight_of); a MAGAZINE holds `mag` rounds against the bare gun's `mag_base`.
## `pen` is the share of armour a gun ignores; `move` the run speed with it in hand (move_mult).

## The version of the numbers that decide a hit (damage, falloff, the zone multipliers, the
## penetration, the armour, the frag's damage): raised whenever one of them changes. Phones play
## each other only with the same one (Cloud's room handshake "wv" and its join answers, Lan.PROTOCOL,
## the QUICK MATCH kinds): a hit is worked out on the shooter's phone and its armour on the target's.
## Builds up to 1.13.0 had the numbers before the 2026 values (version 1) and say none; 2 is the
## first released with them (1.14.0).
const NUMBERS_V := 2

## `interval` is the shortest time between two trigger pulls: every weapon fires again while the
## trigger is held, once it is over (WeaponState). `auto` only describes the gun: nothing reads it.
const DEFS := {
	"ar": {
		"name": "M4A1", "class": "AR", "icon": "weapon_ar", "model": "weapon_ar", "sound": "ar_shot",
		"damage": 54.0, "min_damage": 32.4, "falloff_start": 45.1, "range": 112.9,
		"head_mult": 2.6, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.08,
		"interval": 0.1, "auto": true, "mag": 30, "reserve": 120,
		"reload": 2.5, "pellets": 1, "spread_hip": 1.1, "spread_ads": 0.25, "spread_move": 1.1, "spread_air": 4.0,
		"spread_per_shot": 0.25, "spread_max": 2.6, "spread_recover": 8.5,
		"recoil_v": 0.2, "recoil_h": 0.1, "recoil_ramp": 0.03, "scope": "reddot", "ads_fov": 50.0,
		"fire_move": 0.85, "equip": 0.35, "assist": 1.0, "crosshair": "ring", "move": 1.0,
		"attach": ["MUZZLE", "FOREGRIP", "STOCK"],
	},
	"smg": {
		"name": "MP40", "class": "SMG", "icon": "weapon_smg", "model": "weapon_smg", "sound": "smg_shot",
		"damage": 48.0, "min_damage": 16.8, "falloff_start": 10.9, "range": 27.1,
		"head_mult": 2.2, "head_far_mult": 0.8, "limb_mult": 1.0, "pen": 0.1,
		"interval": 0.0705, "auto": true, "mag": 20, "reserve": 100,
		"reload": 2.5, "pellets": 1, "spread_hip": 2.0, "spread_ads": 0.504, "spread_move": 0.8, "spread_air": 3.0,
		"spread_per_shot": 0.309, "spread_max": 4.0, "spread_recover": 9.0,
		"recoil_v": 0.17, "recoil_h": 0.16, "recoil_ramp": 0.015, "scope": "reddot", "ads_fov": 56.0,
		"fire_move": 0.97, "equip": 0.3, "assist": 1.15, "crosshair": "ring", "move": 1.06,
		"attach": [],
	},
	"lever": {
		"name": "M1887", "class": "SG", "icon": "weapon_lever", "model": "weapon_lever", "sound": "sg_shot",
		"damage": 23.75, "min_damage": 7.125, "falloff_start": 9.4, "range": 23.6,
		"head_mult": 2.2, "head_far_mult": 0.8, "limb_mult": 1.0, "pen": 0.08,
		"interval": 0.21, "auto": false, "mag": 2, "reserve": 24,
		"reload": 2.6, "pellets": 8, "spread_hip": 2.8, "spread_ads": 2.2, "spread_move": 1.0, "spread_air": 2.5,
		"spread_per_shot": 0.0, "spread_max": 0.0, "spread_recover": 8.0,
		"recoil_v": 1.3, "recoil_h": 0.4, "recoil_ramp": 0.0, "scope": "none", "ads_fov": 58.0,
		"fire_move": 0.85, "equip": 0.45, "assist": 1.2, "crosshair": "wide", "move": 1.019,
		"attach": [],
	},
	"sg": {
		"name": "M1014", "class": "SG", "icon": "weapon_sg", "model": "weapon_sg", "sound": "sg_shot",
		"damage": 21.3, "min_damage": 6.39, "falloff_start": 5.7, "range": 14.3,
		"head_mult": 2.0, "head_far_mult": 0.8, "limb_mult": 1.0, "pen": 0.0,
		"interval": 0.225, "auto": false, "mag": 6, "reserve": 30,
		"reload": 3.1, "pellets": 8, "spread_hip": 2.8, "spread_ads": 2.2, "spread_move": 0.9, "spread_air": 2.5,
		"spread_per_shot": 0.0, "spread_max": 0.0, "spread_recover": 8.0,
		"recoil_v": 1.0, "recoil_h": 0.35, "recoil_ramp": 0.0, "scope": "none", "ads_fov": 58.0,
		"fire_move": 0.88, "equip": 0.45, "assist": 1.2, "crosshair": "wide", "move": 1.012,
		"attach": ["STOCK"],
	},
	"pistol": {
		"name": "BRUTE .50", "class": "PISTOL", "icon": "weapon_pistol", "model": "weapon_pistol", "sound": "pistol_shot",
		"damage": 150.0, "min_damage": 75.0, "falloff_start": 46.29, "range": 115.71,
		"head_mult": 2.6, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.0,
		"interval": 0.344, "auto": false, "mag": 7, "reserve": 21,
		"reload": 2.3, "pellets": 1, "spread_hip": 1.4, "spread_ads": 0.368, "spread_move": 1.0, "spread_air": 3.0,
		"spread_per_shot": 0.564, "spread_max": 3.0, "spread_recover": 7.0,
		"recoil_v": 1.1, "recoil_h": 0.25, "recoil_ramp": 0.0, "scope": "reddot", "ads_fov": 58.0,
		"fire_move": 0.9, "equip": 0.25, "assist": 1.0, "crosshair": "ring", "move": 1.039,
		"attach": [],
	},
	"sniper": {
		"name": "FALCON SR", "class": "SNIPER", "icon": "weapon_sniper", "model": "weapon_sniper", "sound": "sniper_shot",
		"damage": 200.0, "min_damage": 160.0, "falloff_start": 55.94, "range": 139.86,
		"head_mult": 2.5, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.1,
		"interval": 1.4, "auto": false, "mag": 7, "mag_base": 5, "reserve": 21,
		"reload": 3.2, "pellets": 1, "spread_hip": 6.0, "spread_ads": 0.0, "spread_move": 3.0, "spread_air": 8.0,
		"spread_per_shot": 0.0, "spread_max": 0.0, "spread_recover": 8.0,
		"recoil_v": 2.4, "recoil_h": 0.3, "recoil_ramp": 0.0, "scope": "sniper", "ads_fov": 14.0,
		"fire_move": 0.55, "equip": 0.6, "assist": 0.5, "crosshair": "dot", "move": 0.971,
		"attach": ["SCOPE 8X", "MAGAZINE"],
	},
	"ak": {
		"name": "AK47", "class": "AR", "icon": "weapon_ak", "model": "weapon_ak", "sound": "ar_shot", "pitch": 0.88,
		"damage": 66.0, "min_damage": 39.6, "falloff_start": 41.7, "range": 104.3,
		"head_mult": 2.5, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.1,
		"interval": 0.1066, "auto": true, "mag": 30, "reserve": 120,
		"reload": 2.7, "pellets": 1, "spread_hip": 1.4, "spread_ads": 0.299, "spread_move": 1.3, "spread_air": 4.5,
		"spread_per_shot": 0.426, "spread_max": 3.4, "spread_recover": 7.5,
		"recoil_v": 0.3, "recoil_h": 0.16, "recoil_ramp": 0.04, "scope": "reddot", "ads_fov": 50.0,
		"fire_move": 0.82, "equip": 0.38, "assist": 1.0, "crosshair": "ring", "move": 1.0,
		"attach": ["MUZZLE", "FOREGRIP"],
	},
	"groza": {
		"name": "GROZA", "class": "AR", "icon": "weapon_groza", "model": "weapon_groza", "sound": "ar_shot", "pitch": 0.94,
		"damage": 63.0, "min_damage": 37.8, "falloff_start": 44.0, "range": 110.0,
		"head_mult": 2.2, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.3,
		"interval": 0.0984, "auto": true, "mag": 30, "reserve": 120,
		"reload": 2.5, "pellets": 1, "spread_hip": 1.3, "spread_ads": 0.08, "spread_move": 1.3, "spread_air": 4.5,
		"spread_per_shot": 0.085, "spread_max": 3.0, "spread_recover": 8.0,
		"recoil_v": 0.24, "recoil_h": 0.12, "recoil_ramp": 0.035, "scope": "reddot", "ads_fov": 37.27,
		"fire_move": 0.9, "equip": 0.4, "assist": 1.0, "crosshair": "ring", "move": 1.0,
		"attach": ["MUZZLE", "FOREGRIP", "SCOPE 2X"],
	},
	"bizon": {
		"name": "BIZON", "class": "SMG", "icon": "weapon_bizon", "model": "weapon_bizon", "sound": "smg_shot", "pitch": 0.93,
		"damage": 53.0, "min_damage": 18.55, "falloff_start": 11.4, "range": 28.6,
		"head_mult": 2.2, "head_far_mult": 0.8, "limb_mult": 1.0, "pen": 0.0,
		"interval": 0.0776, "auto": true, "mag": 25, "reserve": 100,
		"reload": 2.7, "pellets": 1, "spread_hip": 1.8, "spread_ads": 0.302, "spread_move": 0.8, "spread_air": 3.0,
		"spread_per_shot": 0.228, "spread_max": 4.0, "spread_recover": 9.0,
		"recoil_v": 0.15, "recoil_h": 0.12, "recoil_ramp": 0.012, "scope": "reddot", "ads_fov": 56.0,
		"fire_move": 0.93, "equip": 0.32, "assist": 1.15, "crosshair": "ring", "move": 1.06,
		"attach": ["MUZZLE", "STOCK"],
	},
	"m1917": {
		"name": "M1917", "class": "PISTOL", "icon": "weapon_m1917", "model": "weapon_m1917", "sound": "pistol_shot", "pitch": 0.9,
		"damage": 66.0, "min_damage": 26.4, "falloff_start": 10.29, "range": 25.71,
		"head_mult": 2.5, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.2,
		"interval": 0.1, "auto": false, "mag": 12, "reserve": 36,
		"reload": 3.05, "pellets": 1, "spread_hip": 1.3, "spread_ads": 0.431, "spread_move": 1.0, "spread_air": 3.0,
		"spread_per_shot": 0.337, "spread_max": 2.6, "spread_recover": 7.5,
		"recoil_v": 0.9, "recoil_h": 0.22, "recoil_ramp": 0.0, "scope": "reddot", "ads_fov": 58.0,
		"fire_move": 0.92, "equip": 0.25, "assist": 1.0, "crosshair": "ring", "move": 1.039,
		"attach": ["FOREGRIP", "STOCK"],
	},
	"sks": {
		"name": "SKS", "class": "DMR", "icon": "weapon_sks", "model": "weapon_sks", "sound": "sniper_shot", "pitch": 1.15,
		"damage": 131.5, "min_damage": 98.6, "falloff_start": 53.89, "range": 134.71,
		"head_mult": 2.0, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.1,
		"interval": 0.2934, "auto": false, "mag": 10, "reserve": 40,
		"reload": 2.95, "pellets": 1, "spread_hip": 2.0, "spread_ads": 0.014, "spread_move": 1.5, "spread_air": 5.0,
		"spread_per_shot": 0.046, "spread_max": 2.5, "spread_recover": 7.0,
		"recoil_v": 0.7, "recoil_h": 0.18, "recoil_ramp": 0.0, "scope": "reddot", "ads_fov": 37.27,
		"fire_move": 0.66, "equip": 0.45, "assist": 0.8, "crosshair": "ring", "move": 0.981,
		"attach": ["SCOPE 2X", "MUZZLE"],
	},
	"kar98k": {
		"name": "KAR98K", "class": "SNIPER", "icon": "weapon_kar98k", "model": "weapon_kar98k", "sound": "sniper_shot", "pitch": 1.05,
		"damage": 157.5, "min_damage": 126.0, "falloff_start": 48.0, "range": 120.0,
		"head_mult": 2.5, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.54,
		"interval": 1.3, "auto": false, "mag": 5, "reserve": 20,
		"reload": 3.35, "pellets": 1, "spread_hip": 5.5, "spread_ads": 0.0, "spread_move": 3.0, "spread_air": 8.0,
		"spread_per_shot": 0.0, "spread_max": 0.0, "spread_recover": 8.0,
		"recoil_v": 2.0, "recoil_h": 0.3, "recoil_ramp": 0.0, "scope": "sniper", "ads_fov": 14.0,
		"fire_move": 0.55, "equip": 0.55, "assist": 0.5, "crosshair": "dot", "move": 0.971,
		"attach": ["SCOPE 8X"],
	},
	# The kit's sidearm (SIDEARM): every fighter carries it besides the round's gun and the fists,
	# whatever gun was picked; it is never in the pick grid. A light pistol for when the gun runs
	# dry up close (the reference roster's light 9 mm pistol's bars): clearly weaker per shot than
	# the pickable pistols, seventeen rounds and two spare magazines, the quickest draw of any gun.
	# A compact 9 mm of its own (model and icon), with teal accents.
	"sidearm": {
		"name": "WREN 9", "class": "PISTOL", "icon": "weapon_sidearm", "model": "weapon_sidearm", "sound": "pistol_shot", "pitch": 1.18,
		"damage": 39.0, "min_damage": 19.5, "falloff_start": 10.0, "range": 28.0,
		"head_mult": 2.0, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.0,
		"interval": 0.167, "auto": false, "mag": 17, "reserve": 34,
		"reload": 1.8, "pellets": 1, "spread_hip": 1.2, "spread_ads": 0.385, "spread_move": 0.9, "spread_air": 3.0,
		"spread_per_shot": 0.3, "spread_max": 2.2, "spread_recover": 8.0,
		"recoil_v": 0.45, "recoil_h": 0.15, "recoil_ramp": 0.0, "scope": "reddot", "ads_fov": 58.0,
		"fire_move": 0.95, "equip": 0.15, "assist": 1.0, "crosshair": "ring", "move": 1.039,
		"attach": [],
	},
	# The fists: 39 a punch before the armour (the vest takes half: the 19.5 a body punch always did).
	"fists": {
		"name": "FISTS", "class": "MELEE", "icon": "v_fist", "model": "", "sound": "hit_body",
		"damage": 39.0, "min_damage": 39.0, "falloff_start": 2.0, "range": 2.0,
		"head_mult": 1.5, "head_far_mult": 1.0, "limb_mult": 1.0, "pen": 0.0,
		"interval": 0.45, "auto": true, "mag": -1, "reserve": -1,
		"reload": 0.0, "pellets": 1, "spread_hip": 0.0, "spread_ads": 0.0, "spread_move": 0.0, "spread_air": 0.0,
		"spread_per_shot": 0.0, "spread_max": 0.0, "spread_recover": 8.0,
		"recoil_v": 0.0, "recoil_h": 0.0, "recoil_ramp": 0.0, "scope": "none", "ads_fov": 68.0,
		"fire_move": 1.0, "equip": 0.2, "assist": 1.0, "crosshair": "dot",
		"melee": true, "attach": [],
	},
}
## Order of the weapon-pick grid (the classic picks first).
const PICKABLE := ["ar", "smg", "lever", "sg", "pistol", "sniper", "ak", "groza", "bizon", "m1917", "sks", "kar98k"]
const DEFAULT_PICK := "ar"
## The kit (Fighter.set_loadout): the weapon indexes every fighter carries, in every mode. The
## fists stay at 1 and the sidearm comes last, so an older build on the other phone still reads a
## known index for the gun and the fists (it shows the sidearm's index as the fists).
const GUN := 0
const FISTS := 1
const SIDE := 2
## The sidearm's weapon id (DEFS.sidearm): the same whatever the round's gun is.
const SIDEARM := "sidearm"
## SWITCH's order through the kit: the gun, the sidearm, the fists, and round again.
const CYCLE := [GUN, SIDE, FISTS]

## Movement speed with a weapon in hand, x the fighter's base speeds (Fighter.RUN_SPEED etc., which
## are the M4A1's speeds). Every gun has its own (`move`, from the armoury's movement bar:
## stat_bars' MOVEMENT SPEED scale; the SMGs, the armoury's fastest, at GUN_MOVE_MAX, the pistols
## next), capped at GUN_MOVE_MAX, the fastest any gun ran before (the SMGs' 1.06), so no gun makes
## anyone faster than before and the fists stay clearly the
## fastest (+15 % over a rifle, the reference's bare-handed run). A weapon without its own `move`
## (the fists) takes its class's CLASS_MOVE; anim_check walks the feet through that whole range.
## Players and bots move by the same numbers (Fighter.move_speed).
const CLASS_MOVE := {"MELEE": 1.15, "SMG": 1.06, "AR": 1.0, "PISTOL": 1.0, "SG": 0.97, "DMR": 0.95, "SNIPER": 0.92}
const GUN_MOVE_MAX := 1.06

## Armour: Lone Wolf gives level 2 of both every round, which in the reference roster stop 45 %
## (helmet) and 50 % (vest) of a hit; `pen` lowers that share (pen_mult). The fists were raised
## with them (39 a punch) so they do what they did. Of an explosion the level 2 vest stops only
## VEST_EXPLOSION (the reference's February 2025 update): a frag's damage goes out x blast_mult.
const HELMET_REDUCTION := 0.45
const VEST_REDUCTION := 0.5
const VEST_EXPLOSION := 0.25

## What each attachment of a kit does: the pick's chip line and the numbers of a gun it lies in.
## Its effect is already in the numbers of every gun that carries it (DEFS: the gun as the round
## gives it); the MAGAZINE line names the bare gun's rounds (`mag_base`) and the kit's (`mag`).
const ATTACH_EFFECT := {
	"MUZZLE": {"text": "LONGER RANGE", "moves": ["falloff_start", "range"]},
	"FOREGRIP": {"text": "LESS RECOIL", "moves": ["recoil_v", "recoil_h", "spread_per_shot"]},
	"STOCK": {"text": "STEADIER ON THE MOVE", "moves": ["spread_move", "fire_move"]},
	"MAGAZINE": {"text": "%d -> %d ROUNDS", "moves": ["mag"]},
	"SCOPE 2X": {"text": "ZOOM WHEN AIMING", "moves": ["ads_fov"]},
	"SCOPE 4X": {"text": "ZOOM WHEN AIMING", "moves": ["ads_fov"]},
	"SCOPE 8X": {"text": "ZOOM WHEN AIMING", "moves": ["ads_fov"]},
}

## THE STAT PANEL (the pick, HudPanels): the reference roster's eight armoury stats, in its order.
## stat_bars computes them from a gun's numbers, every gun by the same fixed scale (so a longer bar
## is always better, and the guns keep the armoury's order on every bar):
##   DAMAGE             one trigger pull (all pellets) before armour: 1:1 up to 60 HP, then
##                      60 + (HP - 60) x 40 / 160 (220 HP = 100) (DAMAGE_CURVE)
##   RATE OF FIRE       trigger pulls a second through RATE_CURVE (0.75 / s = 27, 10 / s = 57: the
##                      M4A1's 0.1 s as it always was, 14.5 / s = 85)
##   RANGE              the middle of the falloff in metres, (falloff_start + range) / 2, 1:1
##   RELOAD SPEED       170.4 - 40 x the reload's seconds (the armoury's bar: 2.5 s = 70.4)
##   MAGAZINE           not a bar: the rounds (magazine_text: "5 -> 7" with a MAGAZINE)
##   ACCURACY           100 x e^(-cone / 0.75), cone = spread_ads + min(spread_per_shot,
##                      spread_max): the aimed cone of a shot after the first (degrees)
##   MOVEMENT SPEED     68.3 + (move_mult - 1) x 21.8 / 0.06 (a rifle's 1.0 = 68.3, 1.06 = 90.1:
##                      the armoury's bars of the two)
##   ARMOR PENETRATION  pen x 100
const STATS := ["DAMAGE", "RATE OF FIRE", "RANGE", "RELOAD SPEED", "MAGAZINE", "ACCURACY", "MOVEMENT SPEED", "ARMOR PENETRATION"]
const DAMAGE_CURVE := [Vector2(0.0, 0.0), Vector2(60.0, 60.0), Vector2(220.0, 100.0)]
const RATE_CURVE := [Vector2(0.0, 0.0), Vector2(0.75, 27.0), Vector2(10.0, 57.0), Vector2(14.5, 85.0)]


## Every gun a fighter can hold: the pick grid's and the sidearm.
static func gun_ids() -> Array:
	return PICKABLE + [SIDEARM]


## The guns' 3D models (assets/props/<name>.glb), each once: the boot loads them all.
static func models() -> Array:
	return _field_of_guns("model")


## The guns' icons (assets/ui/icons/<name>.png), each once: the HUD loads them before a match.
static func icons() -> Array:
	return _field_of_guns("icon")


static func _field_of_guns(field: String) -> Array:
	var out := []
	for id in gun_ids():
		var v := String(DEFS[id].get(field, ""))
		if v != "" and not out.has(v):
			out.append(v)
	return out


## The most one reported hit can do in `zone` with any of `defs` (the weapons the sender may be
## holding): one bullet (one pellet) at point-blank range, before the armour.
static func hit_cap(defs: Array, zone: String) -> float:
	var best := 0.0
	for d: Dictionary in defs:
		best = maxf(best, float(d.damage) * zone_mult(d, zone, 0.0) * pen_mult(d, zone))
	return best


## How fast hit reports may come from a sender holding any of `defs`: x the token bucket's refill
## per second (1.5 x the fastest's pellets per second, at least a punch's, + 3), y its burst.
static func hit_rate(defs: Array) -> Vector2:
	var rate := 1.0 / 0.45
	var burst := 12.0
	for d: Dictionary in defs:
		rate = maxf(rate, float(d.pellets) / maxf(float(d.interval), 0.05))
		burst = maxf(burst, float(d.pellets) * 3.0)
	return Vector2(rate * 1.5 + 3.0, burst)


## The shortest time between two trigger pulls of any of `defs`.
static func min_interval(defs: Array) -> float:
	var best := INF
	for d: Dictionary in defs:
		best = minf(best, float(d.interval))
	return best


static func damage_at(def: Dictionary, base: float, dist: float) -> float:
	var r: float = def.range
	var fs: float = def.falloff_start
	if dist <= fs:
		return base
	var t := clampf((dist - fs) / maxf(r - fs, 0.001), 0.0, 1.0)
	return lerpf(base, base * float(def.min_damage) / float(def.damage), t)


## Part multiplier: head x head_mult, legs and feet x limb_mult, the rest (arms too) x 1. The
## headshot bonus of SMGs and shotguns decays with distance (to head_far_mult of itself at the
## end of the range).
static func zone_mult(def: Dictionary, zone: String, dist := 0.0) -> float:
	if zone == "limb":
		return float(def.get("limb_mult", 1.0))
	if zone != "head":
		return 1.0
	var far := clampf((dist - float(def.falloff_start)) / maxf(float(def.range) - float(def.falloff_start), 0.001), 0.0, 1.0)
	return float(def.head_mult) * lerpf(1.0, float(def.head_far_mult), far)


## Armour penetration as a damage factor before the armour: the target's armour then stops
## only (1 - pen) of its share (the hit is sent before the armour, so both phones agree).
static func pen_mult(def: Dictionary, zone: String) -> float:
	var pen := clampf(float(def.get("pen", 0.0)), 0.0, 1.0)
	if pen <= 0.0 or zone == "zone" or zone == "fall":
		return 1.0
	var r := HELMET_REDUCTION if zone == "head" else VEST_REDUCTION
	return (1.0 - r * (1.0 - pen)) / maxf(1.0 - r, 0.01)


## The stat panel of gun `id` (STATS order, the scales above): every bar 0..100 from its numbers,
## "MAGAZINE" its rounds (a count, not a bar). An unknown id reads as the default pick.
static func stat_bars(id: String) -> Dictionary:
	return stats_of(DEFS.get(id, DEFS[DEFAULT_PICK]))


## stat_bars of a weapon's numbers (`d`: a DEFS entry, or a copy with other numbers).
static func stats_of(d: Dictionary) -> Dictionary:
	var cone := float(d.spread_ads) + minf(float(d.spread_per_shot), float(d.spread_max))
	return {
		"DAMAGE": _curve(float(d.damage) * int(d.pellets), DAMAGE_CURVE),
		"RATE OF FIRE": _curve(1.0 / maxf(float(d.interval), 0.01), RATE_CURVE),
		"RANGE": clampf((float(d.falloff_start) + float(d.range)) * 0.5, 0.0, 100.0),
		"RELOAD SPEED": clampf(170.4 - 40.0 * float(d.reload), 0.0, 100.0),
		"MAGAZINE": int(d.mag),
		"ACCURACY": clampf(100.0 * exp(-cone / 0.75), 0.0, 100.0),
		"MOVEMENT SPEED": clampf(68.3 + (move_mult(d) - 1.0) * 21.8 / 0.06, 0.0, 100.0),
		"ARMOR PENETRATION": clampf(float(d.get("pen", 0.0)) * 100.0, 0.0, 100.0),
	}


## A piecewise-linear scale through `points` (x rising), flat past both ends.
static func _curve(x: float, points: Array) -> float:
	var a: Vector2 = points[0]
	if x <= a.x:
		return a.y
	for i in range(1, points.size()):
		var b: Vector2 = points[i]
		if x <= b.x:
			return lerpf(a.y, b.y, (x - a.x) / maxf(b.x - a.x, 0.0001))
		a = b
	return a.y


## The magazine as the pick shows it: "30", or "5 -> 7" for a gun whose kit has the MAGAZINE (the
## bare gun's rounds, then the kit's).
static func magazine_text(id: String) -> String:
	var d: Dictionary = DEFS.get(id, DEFS[DEFAULT_PICK])
	if "MAGAZINE" in (d.get("attach", []) as Array) and int(d.get("mag_base", d.mag)) != int(d.mag):
		return "%d -> %d" % [int(d.mag_base), int(d.mag)]
	return str(int(d.mag))


## An attachment's one-line effect on gun `id` (ATTACH_EFFECT): "LESS RECOIL", "5 -> 7 ROUNDS".
static func attach_effect(attachment: String, id: String) -> String:
	var text := String((ATTACH_EFFECT.get(attachment, {}) as Dictionary).get("text", ""))
	if attachment == "MAGAZINE":
		var d: Dictionary = DEFS.get(id, DEFS[DEFAULT_PICK])
		return text % [int(d.get("mag_base", d.mag)), int(d.mag)]
	return text


## Random direction inside a cone of `angle_deg` (uniform over the disc) around `forward`.
static func spread_dir(forward: Vector3, angle_deg: float, rng: RandomNumberGenerator) -> Vector3:
	if angle_deg <= 0.001:
		return forward
	var a := deg_to_rad(angle_deg) * sqrt(rng.randf())
	var phi := rng.randf() * TAU
	var up := Vector3.UP if absf(forward.y) < 0.98 else Vector3.FORWARD
	var basis := Basis.looking_at(forward, up)
	var local := Vector3(sin(a) * cos(phi), sin(a) * sin(phi), -cos(a))
	return (basis * local).normalized()


## An explosion's damage factor before the armour: the target's vest then stops VEST_EXPLOSION of
## it instead of VEST_REDUCTION (the hit is sent before the armour, as a body hit, so both phones
## agree; x 1.5 with level 2).
static func blast_mult() -> float:
	return (1.0 - VEST_EXPLOSION) / (1.0 - VEST_REDUCTION)


## Final damage after armour for a hit zone (vest/helmet reduce damage by a fraction).
static func after_armor(amount: float, zone: String, vest: float, helmet: float) -> float:
	if zone == "zone" or zone == "fall":
		return amount
	return amount * (1.0 - (helmet if zone == "head" else vest))


## The movement multiplier of a weapon in hand: its own `move` (at most GUN_MOVE_MAX), else its
## class's CLASS_MOVE (the fists).
static func move_mult(def: Dictionary) -> float:
	if def.has("move") and not is_melee(def):
		return minf(float(def.move), GUN_MOVE_MAX)
	return float(CLASS_MOVE.get(String(def.get("class", "")), 1.0))


static func is_melee(def: Dictionary) -> bool:
	return bool(def.get("melee", false))
