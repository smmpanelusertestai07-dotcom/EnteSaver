#!/usr/bin/env python3
"""STEP 1f's screenshot pair (lanes/world.txt): the map from the player's spawn as the Unity port draws it, next to
Godot's own view of it. tests/shots_map.gd shoots two views from spawn A with the player's own camera and the HUD
hidden: map_prep_a (PREP: the barrier up, the camera inside the spawn alcove's red fog, map_kit.gd "barrier_fog")
and map_fight_a (FIGHT: the barrier down, the player put back on the spawn). This script keeps Godot's two frames as
numbers, the mean colour of regions of one surface each (clear of the fighter, of Godot's passing effects and of the
Unity arena's temporary touch buttons), and holds Unity's frames of the same two moments to them:

    python3 Goldens/World/make_spawn_pair.py make <godot_shots> <pin>
        read <godot_shots>/map_prep_a.png and map_fight_a.png, and the run's log <godot_shots>/run.log for Godot's
        version and renderer, and write Goldens/World/spawn_pair.json: the regions, the pin the frames were made at,
        Godot's version and renderer and the SHA-256 of the sources (SOURCES below, read from the Godot game around
        this folder: the worktree's, at the pin)
    python3 Goldens/World/make_spawn_pair.py check <prep.png> <fight.png> [<godot_shots> <out>]
        hold Unity's two frames to the golden, region by region; given Godot's shots folder and an output prefix as
        well, also write <out>_prep.png and <out>_fight.png: Godot's frame on the left, Unity's on the right, both at
        half size, the regions outlined (cyan within their tolerance, red out of it). First it holds the golden to
        the Godot game around this folder: a golden that names no pin, no Godot version or other sources than
        SOURCES, or whose sources' SHA-256 are not the files' now (the pin moved and one changed), is out of date:
        make it again (PLAN 0.1)

How the frames are made (1560 x 720, graphics MEDIUM on both sides; <scratch> is the lane's scratch folder: never
write a machine path into a file here, and the PNGs stay out of the repository):
  Godot, at the pin, with the lane's XDG_DATA_HOME (no settings file: Game's default graphics, MEDIUM), the network
  at closed local ports (as the game's tools/qa/capture.sh), under xvfb-run, its log kept beside the frames:
    XDG_DATA_HOME=<scratch>/xdg LW_MQTT_URL=ws://127.0.0.1:9 LW_SERVER_URL=http://127.0.0.1:9 \
    xvfb-run -a -s "-screen 0 1600x760x24" godot --path LoneWolfArena --rendering-driver opengl3 \
          --resolution 1560x720 -- --autotest=script:res://tests/shots_map.gd --shots=<scratch>/godot \
          > <scratch>/godot/run.log 2>&1
  Unity, from a tree that holds the arena lane's Arena scene with MapBuilder in it and core's `uwrun shot`:
    UW_SHOT_WAIT_S=2 uwrun shot <tree> Arena <scratch>/prep.png 1560 720
    UW_SHOT_WAIT_S=110 uwrun shot <tree> Arena <scratch>/fight.png 1560 720
  (the PREP lasts 15 s of the game's clock, and on the software GPU the Editor draws about 3 frames a second, each
  at most 0.1 s of game time (the project's Maximum Allowed Timestep): the FIGHT starts some 160 frames in, and the
  shot's log says how many frames it waited.)

The regions' kinds and how far Unity may be from Godot (a region's mean, in bytes, per channel):
  lit      6   an opaque surface of the map with nothing transparent in front of it (the FIGHT view): the look's
               ports (MapLook, the map's materials and lights) as the Compatibility renderer draws them
  fog     16   the same surfaces seen from inside the PREP's barrier fog (unshaded red at alpha 0.2): Godot blends
               it in the sRGB-encoded buffer, URP in linear light before its tone map (the integrator kept that,
               10 Dec: lanes/world.txt)
  barrier 24   the hall through the barrier's additive plane as well as the fog
  far     10   the far hall in the FIGHT view: Godot's glow (the lamps' and the windows' halos) is not drawn yet
               (Scripts/Game/World/MapLook.cs says why) and Godot draws MEDIUM's 3D at 0.85 of the screen
Godot's camera in the FIGHT view is a little closer than Unity's (the player holds a gun there: the arena's camera,
with the guns); the FIGHT regions are wide surfaces for that reason.
The sources (SOURCES): what makes the two views: the test (tests/shots_map.gd), the map and its look
(scripts/map_builder.gd, scripts/map_kit.gd and the textures map_kit.gd names, assets/textures/<name>.png), the
arena's PREP and FIGHT with the barrier and the zone (scripts/arena.gd) and the player's camera (scripts/player.gd).
Exit codes: 0 written, or every region within its tolerance; 1 a region out of its tolerance, or a golden that is
missing, was made with other regions or tolerances, or is out of date (no pin, no Godot version, other sources, a
source changed since: make it again); 2 usage, a frame that is missing, not 1560 x 720 or not an 8-bit PNG, a pin
that is no commit id, a run log without Godot's version, or a source that cannot be read.
Deterministic; reads only the files it is given, the sources and its golden, and writes only the files named above.
"""
import hashlib
import json
import os
import re
import struct
import sys
import zlib

WIDTH = 1560
HEIGHT = 720
GOLDEN = os.path.join(os.path.dirname(os.path.abspath(__file__)), "spawn_pair.json")
# the Godot game around the Unity project (Unity/Goldens/World/ -> LoneWolfArena/): the worktree's, at the pin
GAME = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
SCRIPTS = ["tests/shots_map.gd", "scripts/map_builder.gd", "scripts/map_kit.gd", "scripts/arena.gd",
           "scripts/player.gd"]
TEXTURES = "assets/textures"
PIN = re.compile(r"[0-9a-f]{7,40}")
GODOT_FRAMES = {"prep": "map_prep_a.png", "fight": "map_fight_a.png"}
TOLERANCE = {"lit": 6.0, "fog": 16.0, "barrier": 24.0, "far": 10.0}

# name, kind, box (x0, y0, x1, y1: pixels of the 1560 x 720 frame, x1 and y1 excluded)
REGIONS = {
    "prep": [
        ("left wall", "fog", (60, 300, 380, 560)),
        ("right wall", "fog", (1060, 320, 1440, 560)),
        ("left upper wall", "fog", (60, 20, 360, 150)),
        ("right upper wall", "fog", (1100, 20, 1500, 100)),
        ("ceiling", "fog", (500, 0, 1000, 50)),
        ("hazard header", "fog", (420, 72, 1030, 100)),
        ("alcove floor left", "fog", (120, 600, 540, 715)),
        ("alcove floor right", "fog", (900, 560, 1180, 715)),
        ("hall trusses", "barrier", (440, 120, 1020, 270)),
        ("hall floor", "barrier", (440, 430, 540, 520)),
    ],
    "fight": [
        ("left wall", "lit", (40, 480, 170, 620)),
        ("right wall", "lit", (1300, 480, 1440, 620)),
        ("left upper wall", "lit", (60, 30, 300, 140)),
        ("right upper wall", "lit", (1150, 20, 1450, 90)),
        ("ceiling", "lit", (500, 0, 1000, 40)),
        ("alcove floor left", "lit", (120, 600, 520, 715)),
        ("alcove floor right", "lit", (900, 600, 1150, 715)),
        ("hall floor", "far", (450, 440, 540, 520)),
        ("hall back wall", "far", (620, 270, 760, 320)),
        ("hall trusses", "far", (450, 130, 1000, 260)),
    ],
}


class FrameError(Exception):
    pass


def paeth(a, b, c):
    p = a + b - c
    pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
    if pa <= pb and pa <= pc:
        return a
    return b if pb <= pc else c


def unfilter(kind, line, prior, bpp):
    """One scanline of PNG filter type `kind` back to its bytes (the PNG specification, section 9)."""
    if kind == 0:
        return bytearray(line)
    if kind == 2:
        return bytearray((x + b) & 255 for x, b in zip(line, prior))
    out = bytearray(line)
    if kind == 1:
        for i in range(bpp, len(out)):
            out[i] = (out[i] + out[i - bpp]) & 255
    elif kind == 3:
        for i in range(len(out)):
            left = out[i - bpp] if i >= bpp else 0
            out[i] = (out[i] + ((left + prior[i]) >> 1)) & 255
    elif kind == 4:
        for i in range(len(out)):
            if i >= bpp:
                out[i] = (out[i] + paeth(out[i - bpp], prior[i], prior[i - bpp])) & 255
            else:
                out[i] = (out[i] + prior[i]) & 255
    else:
        raise FrameError("unknown PNG filter %d" % kind)
    return out


def read_png(path):
    """An 8-bit RGB or RGBA PNG (what Godot's Image.save_png and Unity's EncodeToPNG write) as rows of RGB bytes."""
    try:
        with open(path, "rb") as f:
            data = f.read()
    except OSError as e:
        raise FrameError("%s: %s" % (path, e.strerror))
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise FrameError("%s: not a PNG" % path)
    pos, header, idat = 8, None, []
    try:
        while pos + 8 <= len(data):
            length, tag = struct.unpack(">I4s", data[pos:pos + 8])
            body = data[pos + 8:pos + 8 + length]
            pos += 12 + length
            if tag == b"IHDR":
                header = struct.unpack(">IIBBBBB", body)
            elif tag == b"IDAT":
                idat.append(body)
            elif tag == b"IEND":
                break
        if header is None:
            raise FrameError("%s: no IHDR" % path)
        width, height, depth, colour, _, _, interlace = header
        if depth != 8 or colour not in (2, 6) or interlace != 0:
            raise FrameError("%s: not an 8-bit RGB or RGBA PNG without interlace" % path)
        if (width, height) != (WIDTH, HEIGHT):
            raise FrameError("%s: %d x %d, not %d x %d" % (path, width, height, WIDTH, HEIGHT))
        raw = zlib.decompress(b"".join(idat))
    except (struct.error, zlib.error) as e:
        raise FrameError("%s: a broken PNG (%s)" % (path, e))
    bpp = 3 if colour == 2 else 4
    stride = width * bpp
    if len(raw) != height * (stride + 1):
        raise FrameError("%s: its image data is %d bytes, not %d" % (path, len(raw), height * (stride + 1)))
    rows, prior = [], bytearray(stride)
    for y in range(height):
        start = y * (stride + 1)
        prior = unfilter(raw[start], raw[start + 1:start + 1 + stride], prior, bpp)
        if bpp == 3:
            rows.append(bytes(prior))
        else:
            rgb = bytearray(width * 3)
            for c in range(3):
                rgb[c::3] = prior[c::4]
            rows.append(bytes(rgb))
    return rows


def mean(rows, box):
    x0, y0, x1, y1 = box
    sums = [0, 0, 0]
    for y in range(y0, y1):
        row = rows[y]
        for c in range(3):
            sums[c] += sum(row[x0 * 3 + c:x1 * 3:3])
    count = (x1 - x0) * (y1 - y0)
    return [round(s / count, 2) for s in sums]


def half(rows):
    """The frame at half size, each pixel the rounded mean of its 2 x 2 block, as mutable rows."""
    out = []
    for y in range(0, len(rows) - 1, 2):
        a, b = rows[y], rows[y + 1]
        line = bytearray(len(a) // 2)
        for c in range(3):
            ca, cb = a[c::3], b[c::3]
            line[c::3] = bytes((ca[i] + ca[i + 1] + cb[i] + cb[i + 1] + 2) >> 2 for i in range(0, len(ca) - 1, 2))
        out.append(line)
    return out


def outline(rows, box, colour):
    x0, y0, x1, y1 = (v // 2 for v in box)
    x1, y1 = max(x1 - 1, x0), max(y1 - 1, y0)
    for y in (y0, y1):
        for x in range(x0, x1 + 1):
            rows[y][x * 3:x * 3 + 3] = colour
    for y in range(y0, y1 + 1):
        for x in (x0, x1):
            rows[y][x * 3:x * 3 + 3] = colour


def write_png(path, rows):
    width = len(rows[0]) // 3
    raw = bytearray()
    for row in rows:
        raw.append(1)   # filter Sub: each byte less the one a pixel to its left
        raw += bytes(row[:3]) + bytes((row[i] - row[i - 3]) & 255 for i in range(3, len(row)))

    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, len(rows), 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b""))


class SourceError(Exception):
    pass


def sources():
    """SOURCES: the scripts, then the textures map_kit.gd names (a quoted name of a PNG in assets/textures), in order."""
    try:
        with open(os.path.join(GAME, "scripts", "map_kit.gd"), encoding="utf-8") as f:
            kit = f.read()
        names = sorted(n[:-4] for n in os.listdir(os.path.join(GAME, TEXTURES)) if n.endswith(".png"))
    except OSError as e:
        raise SourceError("the Godot game's map_kit.gd or %s: %s" % (TEXTURES, e.strerror))
    return SCRIPTS + ["%s/%s.png" % (TEXTURES, n) for n in names if '"%s"' % n in kit]


def sha256(path):
    try:
        with open(os.path.join(GAME, path), "rb") as f:
            return hashlib.sha256(f.read()).hexdigest()
    except OSError as e:
        raise SourceError("%s: %s" % (path, e.strerror))


def run_info(shots):
    """Godot's version (as Engine.get_version_info().string gives it) and renderer, from the shots run's log."""
    path = os.path.join(shots, "run.log")
    try:
        with open(path, encoding="utf-8", errors="replace") as f:
            log = f.read()
    except OSError as e:
        raise FrameError("%s: %s (the run's log: the header says how to keep it)" % (path, e.strerror))
    v = re.search(r"^Godot Engine v(\d+\.\d+(?:\.\d+)?)\.([a-z0-9]+)\.([a-z0-9_]+)", log, re.M)
    if v is None:
        raise FrameError("%s: no \"Godot Engine v...\" line" % path)
    d = re.search(r"- Compatibility - Using Device: .*? - (.+)$", log, re.M)
    return "%s-%s (%s)" % v.groups(), "gl_compatibility on %s" % d.group(1).strip() if d else "unknown"


def stale(meta):
    """Why a golden's meta is out of date against the Godot game around this folder (empty: it is not)."""
    why = []
    if not isinstance(meta, dict):
        return ["no meta"]
    if not isinstance(meta.get("pin"), str) or not PIN.fullmatch(meta["pin"]):
        why.append("it names no pin")
    if not isinstance(meta.get("godot"), str) or not meta["godot"]:
        why.append("it names no Godot version")
    have = meta.get("sources_sha256")
    if not isinstance(have, dict):
        return why + ["it holds no sources' SHA-256"]
    want = sources()
    if sorted(have) != sorted(want):
        why.append("its sources are not SOURCES (%s)" % ", ".join(
            ["-" + p for p in sorted(set(have) - set(want))] + ["+" + p for p in sorted(set(want) - set(have))]))
    for path in want:
        if path in have and have[path] != sha256(path):
            why.append("%s changed since (the pin moved?)" % path)
    return why


def make(shots, pin):
    """Godot's two frames as the golden: one region a line (the file stays readable in a diff)."""
    if not PIN.fullmatch(pin):
        raise FrameError("the pin %r is no commit id (7 to 40 lower-case hex digits)" % pin)
    godot, renderer = run_info(shots)
    meta = json.dumps({
        "made_by": "Goldens/World/make_spawn_pair.py make",
        "pin": pin,
        "godot": godot,
        "renderer": renderer,
        "sources_sha256": {path: sha256(path) for path in sources()},
        "source": "tests/shots_map.gd, Godot's frames map_prep_a and map_fight_a (1560 x 720, graphics MEDIUM)",
        "values": "each region's mean colour in bytes (R, G, B); its box x0, y0, x1, y1 (x1 and y1 excluded)",
    }, indent=1, sort_keys=True)
    lines = [
        "{",
        ' "meta": %s,' % meta.replace("\n", "\n "),
        ' "tolerance": %s,' % json.dumps(TOLERANCE, sort_keys=True),
        ' "views": {',
    ]
    count = 0
    for v, (view, frame) in enumerate(GODOT_FRAMES.items()):
        rows = read_png(os.path.join(shots, frame))
        lines.append('  "%s": {"godot_frame": %s, "regions": [' % (view, json.dumps(frame)))
        for i, (name, kind, box) in enumerate(REGIONS[view]):
            region = {"name": name, "kind": kind, "box": list(box), "godot": mean(rows, box)}
            lines.append("   %s%s" % (json.dumps(region, sort_keys=True), "," if i < len(REGIONS[view]) - 1 else ""))
            count += 1
        lines.append("  ]}%s" % ("," if v < len(GODOT_FRAMES) - 1 else ""))
    lines += [" }", "}"]
    text = "\n".join(lines) + "\n"
    json.loads(text)    # (it is JSON)
    with open(GOLDEN, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("wrote %s: %d regions" % (os.path.basename(GOLDEN), count))
    return 0


def load_golden():
    """The golden's regions by view and its meta, or None when it is missing or was made with other regions or
    tolerances than these."""
    try:
        with open(GOLDEN, encoding="utf-8") as f:
            golden = json.load(f)
        views = {view: golden["views"][view]["regions"] for view in GODOT_FRAMES}
        for view, regions in views.items():
            if [(r["name"], r["kind"], tuple(r["box"])) for r in regions] != REGIONS[view] \
                    or any(len(r["godot"]) != 3 for r in regions):
                return None
        return (views, golden.get("meta")) if golden["tolerance"] == TOLERANCE else None
    except (OSError, ValueError, KeyError, TypeError, AttributeError):
        return None


def check(frames, shots, out):
    loaded = load_golden()
    if loaded is None:
        print("SPAWN PAIR FAIL: spawn_pair.json is missing, or was made with other regions or tolerances: make it again")
        return 1
    golden, meta = loaded
    why = stale(meta)
    if why:
        print("SPAWN PAIR FAIL: spawn_pair.json is out of date against the Godot game here (%s): make it again"
              % "; ".join(why))
        return 1
    print("golden: made at the pin %s by Godot %s (%s); its %d sources as they are here" % (
        meta["pin"], meta["godot"], meta.get("renderer", "?"), len(meta["sources_sha256"])))
    fails = 0
    print("%-6s %-20s %-8s %-22s %-22s %-22s %s" % ("view", "region", "kind", "godot (R G B)", "unity (R G B)",
                                                      "unity - godot", "tolerance"))
    for view in ("prep", "fight"):
        regions = golden[view]
        rows = read_png(frames[view])
        pair = None
        if shots is not None:
            pair = [g + u for g, u in zip(half(read_png(os.path.join(shots, GODOT_FRAMES[view]))), half(rows))]
        for r in regions:
            unity = mean(rows, r["box"])
            diff = [round(u - g, 2) for u, g in zip(unity, r["godot"])]
            tol = TOLERANCE[r["kind"]]
            ok = all(abs(d) <= tol for d in diff)
            fails += 0 if ok else 1
            print("%-6s %-20s %-8s %-22s %-22s %-22s %4.0f %s" % (
                view, r["name"], r["kind"], " ".join("%6.2f" % v for v in r["godot"]),
                " ".join("%6.2f" % v for v in unity), " ".join("%+6.2f" % v for v in diff), tol,
                "ok" if ok else "OUT"))
            if pair is not None:
                colour = b"\x00\xff\xff" if ok else b"\xff\x00\x00"
                outline(pair, r["box"], colour)
                outline(pair, [r["box"][0] + WIDTH, r["box"][1], r["box"][2] + WIDTH, r["box"][3]], colour)
        if pair is not None:
            write_png("%s_%s.png" % (out, view), pair)
    count = sum(len(regions) for regions in golden.values())
    if fails:
        print("SPAWN PAIR FAIL: %d of %d regions out of their tolerance" % (fails, count))
        return 1
    print("SPAWN PAIR OK: %d regions within their tolerance" % count)
    return 0


def main(argv):
    try:
        if len(argv) == 4 and argv[1] == "make":
            return make(argv[2], argv[3])
        if len(argv) in (4, 6) and argv[1] == "check":
            shots, out = (argv[4], argv[5]) if len(argv) == 6 else (None, None)
            return check({"prep": argv[2], "fight": argv[3]}, shots, out)
    except (FrameError, SourceError) as e:
        print("SPAWN PAIR: %s" % e)
        return 2
    print(__doc__.split("\n\n")[1])
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv))
