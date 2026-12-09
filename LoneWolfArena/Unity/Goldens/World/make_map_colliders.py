#!/usr/bin/env python3
"""The map's static colliders as data, made from the Godot dump (lanes/world.txt, OWNER CHANGE 5 Dec 22:40 IST:
online matches are refereed by the match server, and the player's movement is engine-free code the phone and the
server share, stepped against the map's boxes given as data).

    python3 Goldens/World/make_map_colliders.py            write both files below
    python3 Goldens/World/make_map_colliders.py --check    write nothing; exit 1 when a file is not what it would write

It reads Goldens/World/map_dump.json (made by make_map_dump.gd with Godot 4.7.2 at the pin: its "colliders",
"barriers", "api" and "meta") and writes, with the same numbers:
  Assets/WolfArena/Scripts/Core.Rules/Map/MapColliders.cs  the table the phone steps against (WolfArena.Core.Rules.Map,
                                                           engine-free; MapBox.cs is the record it is made of)
  Goldens/World/map_colliders.json                         the same table for the match server, one box per line, plus
                                                           the dump's "api" (the spawns, map_rect, the zone)
Each box: the collider's place in the dump, its centre, half its size (along its own axes), its own axes (the Godot
basis columns), its yaw (atan2(Z.x, Z.z)), whether it leans (a ramp) and whether it is a spawn barrier.
Every number of a box is one of the dump's decimals (Godot rounded them to 1e-6), exactly half of one, or a yaw
rounded to 1e-12: short decimals that every correct parser (C#, JavaScript, Python) turns into the same doubles, so
the phone and the server hold the same boxes bit for bit. The "api" block's numbers are the dump's as Godot holds
them, not rounded (map_builder.gd's spawn yaws are the doubles -PI * 0.5 and PI * 0.5: a server that started a
player at a 6-decimal yaw would be 3 float ulps off the phone's heading), in the shortest digits that read back as
the same double. When the pin moves and map_dump.json is made again, run this again
and commit both files; Tests/Core.Rules/Map/MapCollidersTests.cs holds the table against the dump and the JSON.
Exit codes: 0 written (or up to date with --check); 1 a file differs (--check), or the dump breaks one of the
assumptions below (each printed); 2 usage.
"""
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.normpath(os.path.join(HERE, "..", ".."))
DUMP = os.path.join(HERE, "map_dump.json")
OUT_CS = os.path.join(PROJECT, "Assets", "WolfArena", "Scripts", "Core.Rules", "Map", "MapColliders.cs")
OUT_JSON = os.path.join(HERE, "map_colliders.json")
UNIT_TOLERANCE = 5e-6       # the dump rounds every number to 1e-6: unit axes at right angles within this
YAW_DECIMALS = 12

problems = []


def check(ok, what):
    if not ok:
        problems.append(what)


def rel(path):
    return os.path.relpath(path, PROJECT).replace(os.sep, "/")


def num(v):
    """A number as both C# and JSON spell it: the shortest decimal that reads back as the same double."""
    v = float(v) + 0.0          # (+ 0.0: never a -0.0)
    if not math.isfinite(v):
        raise ValueError("not a finite number: %r" % v)
    return repr(v)


def nums(values):
    return [num(v) for v in values]


def boxes_of(dump):
    constants = dump["constants"]
    colliders = dump["colliders"]
    barriers = dump["barriers"]
    world = constants["Fighter.LAYER_WORLD"]
    check(dump["counts"]["colliders"] == len(colliders), "counts.colliders is not the number of colliders")
    bodies = list(barriers["bodies"])
    check(bodies == list(barriers["barrier_bodies"]), "barrier_bodies() is not the barrier shapes' bodies")
    for state, disabled in (("after_build", True), ("on", False), ("off", True)):
        check(barriers[state]["disabled"] == [disabled] * len(bodies),
              "barriers.%s.disabled is not all %s" % (state, str(disabled).lower()))
    out = []
    for k, c in enumerate(colliders):
        at = "collider %d" % k
        check(c["i"] == k, at + ": not in the dump's order")
        check(c["layer"] == world and c["mask"] == 0, at + ": not a box on Fighter.LAYER_WORLD with mask 0")
        barrier = c["body"] in bodies
        check(c["disabled"] == barrier, at + ": disabled after build must mean a spawn barrier")
        check(c["parent"] == ("Decor" if barrier else "Navigation"), at + ": a barrier sits under Decor, any other box under Navigation")
        m = [float(v) for v in c["basis"]]
        x, y, z = m[0:3], m[3:6], m[6:9]
        dot = lambda a, b: a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
        check(all(abs(dot(a, a) - 1.0) <= UNIT_TOLERANCE for a in (x, y, z))
              and all(abs(dot(a, b)) <= UNIT_TOLERANCE for a, b in ((x, y), (y, z), (x, z))),
              at + ": the axes are not unit length at right angles")
        check(z[1] == 0.0, at + ": the Z axis is not level (MapBox.cs says every box's is)")
        turned_about_y_only = x[1] == 0.0 and y == [0.0, 1.0, 0.0] and z[1] == 0.0
        yaw = round(math.atan2(z[0] + 0.0, z[2] + 0.0), YAW_DECIMALS) + 0.0
        size = [float(v) for v in c["size"]]
        check(all(s > 0.0 for s in size), at + ": a box without volume")
        out.append({
            "i": k,
            "center": nums(c["pos"]),
            "half": nums([s * 0.5 for s in size]),
            "axes": nums(m),
            "yaw": num(yaw),
            "tilted": not turned_about_y_only,
            "barrier": barrier,
        })
    check(sum(1 for b in out if b["barrier"]) == len(bodies) == 2, "not one barrier at each spawn alcove")
    return out


def cs_text(dump, boxes):
    pin = dump["meta"]["pin"]
    name = dump["api"]["map_name"]
    n_bar = sum(1 for b in boxes if b["barrier"])
    rows = []
    for b in boxes:
        args = [str(b["i"])] + b["center"] + b["half"] + b["axes"] + [b["yaw"], "true" if b["tilted"] else "false",
                                                                      "true" if b["barrier"] else "false"]
        rows.append("            new MapBox(%s)," % ", ".join(args))
    return "\n".join([
        "// GENERATED by Goldens/World/make_map_colliders.py from Goldens/World/map_dump.json (Godot %s, pin %s):" % (
            dump["meta"]["godot"].split(" ")[0].replace("-stable", ""), pin),
        "// do not edit by hand. When the pin moves and map_dump.json is made again, run the script again (PLAN 0.1);",
        "// Tests/Core.Rules/Map/MapCollidersTests.cs holds this table against the dump and the match server's copy,",
        "// Goldens/World/map_colliders.json (the same numbers).",
        "using System;",
        "",
        "namespace WolfArena.Core.Rules.Map",
        "{",
        "    /// %s's static colliders as data: every box collider map_builder.gd builds (%d under the navigation region," % (
            name, len(boxes) - n_bar),
        "    /// the %d spawn barriers under Decor), in the order Godot made them, in Godot space (MapBox says how to read" % n_bar,
        "    /// one). The phone's movement steps against these; the match server loads the same numbers from",
        "    /// Goldens/World/map_colliders.json. Unity's own colliders (MapBuilder) are for the camera, effects and visuals.",
        "    public static class MapColliders",
        "    {",
        "        public const string PIN = %s;" % json.dumps(pin),
        "        public const string MAP_NAME = %s;" % json.dumps(name),
        "        public const int COUNT = %d;" % len(boxes),
        "        /// Boxes with MapBox.Barrier: they block only while the barriers are on (MapBox.Solid).",
        "        public const int BARRIER_COUNT = %d;" % n_bar,
        "",
        "        /// Every box, in Godot's order: Boxes[k].Index == k.",
        "        public static ReadOnlySpan<MapBox> Boxes => BOXES;",
        "",
        "        static readonly MapBox[] BOXES =",
        "        {",
        "            // new MapBox(index, centre x, y, z, half size x, y, z, own X axis x, y, z, own Y axis x, y, z,",
        "            //            own Z axis x, y, z, yaw, tilted, barrier)",
    ] + rows + [
        "        };",
        "    }",
        "}",
        "",
    ])


def json_text(dump, boxes):
    api = dump["api"]
    api_parts = []
    for key, value in api.items():
        if isinstance(value, str):
            text = json.dumps(value)
        elif isinstance(value, list):
            text = "[" + ",".join(nums(value)) + "]"
        else:
            text = num(value)
        api_parts.append("%s:%s" % (json.dumps(key), text))
    lines = [
        "{",
        '"about": %s,' % json.dumps(
            "%s's static colliders as data for the match server: every box collider map_builder.gd builds, in Godot's "
            "order, with the same numbers as the phone's table (Assets/WolfArena/Scripts/Core.Rules/Map/MapColliders.cs). "
            "Made by Goldens/World/make_map_colliders.py from Goldens/World/map_dump.json (Godot at the pin): do not edit "
            "by hand; run the script again when the dump is made again." % api["map_name"]),
        '"pin": %s,' % json.dumps(dump["meta"]["pin"]),
        '"godot": %s,' % json.dumps(dump["meta"]["godot"]),
        '"space": "Godot: right-handed, +Y up, -Z forward, metres, radians",',
        '"box": %s,' % json.dumps(
            "i: the collider's place in map_dump.json; center [x, y, z]; half [x, y, z]: half the box's size along its "
            "own axes; axes [X.x, X.y, X.z, Y.x, Y.y, Y.z, Z.x, Z.y, Z.z]: the box's own axes (the Godot basis columns: "
            "unit length, at right angles, Z level for every box here); a point p is inside when "
            "|dot(p - center, axis)| <= half along each axis; yaw: the heading atan2(Z.x, Z.z) in radians (an untilted "
            "box is Basis(UP, yaw): X = (cos, 0, -sin), Z = (sin, 0, cos)); tilted: the box leans (a ramp), so use its "
            "axes; barrier: a spawn barrier"),
        '"barriers": %s,' % json.dumps(
            "A barrier box blocks only while the barriers are on: Godot builds them off; arena.gd and team_arena.gd "
            "turn them on in _start_prep() (the PREP phase of every round: map.set_barriers(true)) and off in "
            "_start_fight() (map.set_barriers(false)); a switch counts from the next physics step (set_deferred). A "
            "sight check skips them whatever their state (barrier_bodies()). Every other box always blocks."),
        '"api": {%s},' % ",".join(api_parts),
        '"count": %d,' % len(boxes),
        '"barrier_count": %d,' % sum(1 for b in boxes if b["barrier"]),
        '"boxes": [',
    ]
    rows = []
    for b in boxes:
        rows.append('{"i":%d,"center":[%s],"half":[%s],"axes":[%s],"yaw":%s,"tilted":%s,"barrier":%s}' % (
            b["i"], ",".join(b["center"]), ",".join(b["half"]), ",".join(b["axes"]), b["yaw"],
            "true" if b["tilted"] else "false", "true" if b["barrier"] else "false"))
    return "\n".join(lines + [",\n".join(rows), "]", "}", ""])


def main(argv):
    if argv not in ([], ["--check"]):
        print(__doc__.split("\n\n")[1])
        return 2
    with open(DUMP, encoding="utf-8") as f:
        dump = json.load(f)
    boxes = boxes_of(dump)
    if problems:
        for p in problems:
            print("make_map_colliders: the dump breaks an assumption: " + p)
        return 1
    outputs = [(OUT_CS, cs_text(dump, boxes)), (OUT_JSON, json_text(dump, boxes))]
    json.loads(outputs[1][1])      # (the JSON must be valid)
    tilted = sum(1 for b in boxes if b["tilted"])
    barriers = sum(1 for b in boxes if b["barrier"])
    if argv == ["--check"]:
        stale = []
        for path, text in outputs:
            try:
                with open(path, encoding="utf-8", newline="") as f:
                    if f.read() == text:
                        continue
            except OSError:
                pass
            stale.append(rel(path))
        for path in stale:
            print("make_map_colliders: %s is not what the dump gives: run python3 Goldens/World/make_map_colliders.py" % path)
        if stale:
            return 1
        print("make_map_colliders: up to date (%d boxes, %d tilted, %d barriers; pin %s)" % (
            len(boxes), tilted, barriers, dump["meta"]["pin"]))
        return 0
    for path, text in outputs:
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    print("make_map_colliders: %d boxes (%d tilted, %d barriers; pin %s) -> %s" % (
        len(boxes), tilted, barriers, dump["meta"]["pin"], ", ".join(rel(p) for p, _ in outputs)))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
