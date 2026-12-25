#!/usr/bin/env python3
"""The match server's numbers, generated from the game's own scripts (design/MATCH_SERVER.txt COMBAT).

Reads the constants of weapons.gd (the guns, the kit, the armour), fighter.gd (speeds, heights, HP,
items, knock and revive), player.gd (the camera rig the shot ray starts from, the recoil, the pitch
limits, the drag headshot), grenade.gd, shield_wall.gd, round_rules.gd, arena.gd, team_arena.gd and
room_rules.gd, and writes them as one JavaScript module (server/match/src/core/gen/weapons.js) for the
room. A change of the game's numbers is one re-run:

    python3 tools/match/gen_tables.py                    # this checkout's scripts/
    python3 tools/match/gen_tables.py --scripts <a scripts folder of another checkout>

Only literal constants are read (numbers, strings, lists, dictionaries, Vector2/3, Color, PI, other
constants by name, Class.CONSTANT). A constant the room needs that is missing or cannot be read
stops the generator. The output names each source file with the SHA-256 of its text, never a path.
"""
import argparse
import hashlib
import json
import math
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
GAME = HERE.parent.parent  # LoneWolfArena/
DEFAULT_OUT = GAME / "server" / "match" / "src" / "core" / "gen" / "weapons.js"

# class_name -> file, for Class.CONSTANT references
CLASSES = {
    "Weapons": "weapons.gd",
    "Fighter": "fighter.gd",
    "Player": "player.gd",
    "Grenade": "grenade.gd",
    "ShieldWall": "shield_wall.gd",
    "RoundRules": "round_rules.gd",
    "Arena": "arena.gd",
    "TeamArena": "team_arena.gd",
    "RoomRules": "room_rules.gd",
}

# A script's base class (extends): a name it does not define is its base's.
PARENT = {"player.gd": "fighter.gd"}

# What the room reads, by group: [file, [constants]].
WANT = {
    "FIGHTER": ["fighter.gd", [
        "MAX_HP", "GRAVITY", "JUMP_V", "RUN_SPEED", "SPRINT_SPEED", "WALK_SPEED", "WALK_DEFLECT", "CROUCH_SPEED", "PRONE_SPEED",
        "ADS_MULT", "HEAL_MULT", "HEAL_WINDUP", "HEAL_RATE", "HEAL_AMOUNT", "FALL_SAFE", "FALL_DMG_PER_M",
        "EYE_HEIGHT", "CROUCH_EYE", "PRONE_EYE", "EYE_RATE", "STAND_HEIGHT", "CROUCH_HEIGHT", "PRONE_HEIGHT", "STANCE_TIME",
        "MELEE_RANGE", "THROW_RELEASE", "START_MEDKITS", "START_SHIELDS", "START_GRENADES", "KNOCK_HP", "BLEED_S",
        "KNOCK_SPEED", "REVIVE_S", "REVIVE_HP", "REVIVE_RANGE", "HEAD_RADIUS", "HEAD_LIFT",
    ]],
    "PLAYER": ["player.gd", [
        "CAM_HEIGHT", "CAM_SHOULDER", "CAM_RAISE", "CAM_DIST", "CAM_RADIUS", "ADS_DIST", "PITCH_MIN", "PITCH_MAX",
        "FOV_HIP", "DRAG_HEAD_REACH", "DRAG_HEAD_SPREAD", "DRAG_HEAD_PELLETS", "ASSIST",
    ]],
    "GRENADE": ["grenade.gd", ["FUSE", "RADIUS", "MAX_DAMAGE", "MIN_DAMAGE"]],
    "SHIELD": ["shield_wall.gd", ["MAX_HP", "LIFETIME", "SIZE", "BEND", "THICK"]],
    "ROUND": ["round_rules.gd", [
        "STAGE1_S", "STAGE2_S", "SQUAD_STAGE2_S", "ZONE_FINAL_R", "COOLDOWN_ROUNDS", "PICK_ROUNDS", "BREAK_S",
    ]],
    "ARENA": ["arena.gd", [
        "PREP_TIME", "PREP_SHORT", "MAX_ROUNDS", "DEATH_SETTLE_S", "ZONE_EDGE", "ROOM_SPAWN_CAP",
    ]],
    "TEAM": ["team_arena.gd", ["TEAM_ROUNDS_TO_WIN", "TEAM_PREP_S", "REVIVE_CANCEL_M", "SPAWN_SIDE", "SPAWN_BACK"]],
    "ROOM": ["room_rules.gd", ["DEFAULTS", "ROUNDS", "HP", "SPEED", "JUMP", "GUNS"]],
    "KIT": ["weapons.gd", ["PICKABLE", "DEFAULT_PICK", "GUN", "FISTS", "SIDE", "SIDEARM", "CYCLE"]],
    "ARMOUR": ["weapons.gd", ["HELMET_REDUCTION", "VEST_REDUCTION", "VEST_EXPLOSION", "CLASS_MOVE", "GUN_MOVE_MAX"]],
}
# The fields of a weapon the room uses (the rest is the phone's: names, icons, models, sounds, attachments).
WEAPON_FIELDS = [
    "class", "damage", "min_damage", "falloff_start", "range", "head_mult", "head_far_mult", "limb_mult", "pen",
    "interval", "auto", "mag", "reserve", "reload", "reload_short", "pellets", "spread_hip", "spread_ads", "spread_move",
    "spread_air", "spread_per_shot", "spread_max", "spread_free", "spread_recover", "recoil_v", "recoil_h", "recoil_ramp",
    "scope", "ads_fov", "fire_move", "equip", "assist", "move", "melee",
]
WEAPON_REQUIRED = [f for f in WEAPON_FIELDS if f not in ("move", "melee")]

CONST_RE = re.compile(r"^const\s+([A-Za-z_]\w*)\s*(?::\s*[\w\[\], ]+?)?\s*:?=\s*(.*)$")


def strip_comment(line):
    out = []
    quote = None
    i = 0
    while i < len(line):
        c = line[i]
        if quote:
            out.append(c)
            if c == "\\" and i + 1 < len(line):
                out.append(line[i + 1])
                i += 1
            elif c == quote:
                quote = None
        elif c in "\"'":
            quote = c
            out.append(c)
        elif c == "#":
            break
        else:
            out.append(c)
        i += 1
    return "".join(out).rstrip()


def depth(text):
    d = 0
    quote = None
    for i, c in enumerate(text):
        if quote:
            if c == quote and text[i - 1] != "\\":
                quote = None
        elif c in "\"'":
            quote = c
        elif c in "([{":
            d += 1
        elif c in ")]}":
            d -= 1
    return d


def raw_consts(path):
    """name -> the value's source text, for every top-level const of a .gd file."""
    lines = path.read_text(encoding="utf-8").splitlines()
    out = {}
    i = 0
    while i < len(lines):
        m = CONST_RE.match(strip_comment(lines[i]))
        i += 1
        if not m:
            continue
        name, value = m.group(1), m.group(2)
        while depth(value) > 0 and i < len(lines):
            value += "\n" + strip_comment(lines[i])
            i += 1
        out[name] = value.strip()
    return out


class Scripts:
    def __init__(self, folder):
        self.folder = folder
        self.raw = {}
        self.values = {}

    def file(self, name):
        if name not in self.raw:
            path = self.folder / name
            if not path.is_file():
                sys.exit(f"gen_tables: {name} is not in the scripts folder")
            self.raw[name] = raw_consts(path)
        return self.raw[name]

    def get(self, file_name, const):
        key = (file_name, const)
        if key in self.values:
            return self.values[key]
        text = self.file(file_name).get(const)
        if text is None:
            if file_name in PARENT:
                return self.get(PARENT[file_name], const)
            raise KeyError(f"{file_name}: no constant {const}")
        value = self.evaluate(file_name, text)
        self.values[key] = value
        return value

    def evaluate(self, file_name, text):
        expr = re.sub(r"\btrue\b", "True", text)
        expr = re.sub(r"\bfalse\b", "False", expr)
        expr = re.sub(r"\bnull\b", "None", expr)
        scripts = self

        class Names(dict):
            def __missing__(self, name):
                if name in CLASSES:
                    cls_file = CLASSES[name]

                    class Members:
                        def __getattr__(self, member):
                            return scripts.get(cls_file, member)

                    return Members()
                return scripts.get(file_name, name)

        names = Names(
            PI=math.pi,
            TAU=math.tau,
            INF=math.inf,
            Vector2=lambda *a: [float(x) for x in a],
            Vector3=lambda *a: [float(x) for x in a],
            Color=lambda *a: ["color"] + [float(x) for x in a],
            deg_to_rad=math.radians,
            sqrt=math.sqrt,
        )
        try:
            return eval(compile(expr, file_name, "eval"), {"__builtins__": {}}, names)  # noqa: S307 (the game's own constants)
        except KeyError:
            raise
        except Exception as e:  # a constant that is not a literal
            raise ValueError(f"{file_name}: cannot read {text[:60]!r}: {e}") from e


def js(v):
    return json.dumps(v, ensure_ascii=True, allow_nan=False)


def build(folder):
    s = Scripts(folder)
    numbers_v = s.get("weapons.gd", "NUMBERS_V")
    defs = s.get("weapons.gd", "DEFS")
    pickable = s.get("weapons.gd", "PICKABLE")
    sidearm = s.get("weapons.gd", "SIDEARM")
    ids = list(pickable) + [sidearm, "fists"]
    if len(set(ids)) != len(ids) or len(ids) > 255:
        sys.exit("gen_tables: the weapon list repeats an id")
    weapons = []
    for wid in ids:
        d = defs.get(wid)
        if d is None:
            sys.exit(f"gen_tables: weapons.gd has no DEFS[{wid!r}]")
        missing = [f for f in WEAPON_REQUIRED if f not in d]
        if missing:
            sys.exit(f"gen_tables: DEFS[{wid!r}] lacks {missing}")
        row = {"id": wid}
        for f in WEAPON_FIELDS:
            if f in d:
                row[f] = d[f]
        row.setdefault("melee", False)
        weapons.append(row)
    groups = {}
    for group, (file_name, names) in WANT.items():
        groups[group] = {n: s.get(file_name, n) for n in names}
    sources = {}
    for name in sorted(s.raw):
        sources[name] = hashlib.sha256((folder / name).read_bytes()).hexdigest()
    return numbers_v, ids, weapons, groups, sources


def render(numbers_v, ids, weapons, groups, sources):
    out = [
        f"// GENERATED by tools/match/gen_tables.py from the game's scripts (weapons.gd NUMBERS_V {numbers_v}).",
        "// Do not edit: run the generator again (python3 tools/match/gen_tables.py --scripts <scripts folder>).",
        "// Sources (SHA-256 of each file read):",
    ]
    for name, digest in sources.items():
        out.append(f"//   {name} {digest}")
    out.append("")
    out.append(f"export const NUMBERS_V = {numbers_v};")
    out.append("")
    out.append("// Weapon index (the protocol's): PICKABLE's order, then the sidearm, then the fists.")
    out.append(f"export const WEAPON_IDS = {js(ids)};")
    out.append("export const WEAPONS = [")
    for w in weapons:
        out.append(f"  {js(w)},")
    out.append("];")
    for group, values in groups.items():
        out.append("")
        out.append(f"export const {group} = {{")
        for k, v in values.items():
            out.append(f"  {k}: {js(v)},")
        out.append("};")
    out.append("")
    return "\n".join(out)


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--scripts", type=Path, default=GAME / "scripts", help="the game's scripts folder")
    ap.add_argument("--out", type=Path, default=DEFAULT_OUT, help="the module to write")
    a = ap.parse_args()
    try:
        text = render(*build(a.scripts.resolve()))
    except (KeyError, ValueError) as e:
        sys.exit(f"gen_tables: {e}")
    a.out.parent.mkdir(parents=True, exist_ok=True)
    a.out.write_text(text, encoding="utf-8")
    print(f"gen_tables: wrote {a.out.name}")


if __name__ == "__main__":
    main()
