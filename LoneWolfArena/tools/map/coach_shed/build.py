"""COACH SHED: makes every model of the hall (see README lines in build_all.sh).

usage: python3 build.py [--grey] [--only name,name] [--out dir] [--keep file.npz]
  --grey: without the baked shade, for a quick look; --keep: the shade is kept there and used again while no face has moved
Needs numpy; the shade needs Blender (BLENDER=... or `blender` on the PATH).
"""
import hashlib
import json
import os
import subprocess
import sys
import tempfile

import numpy as np

import pieces_coach
import pieces_hall
import pieces_marks
import pieces_props
import shedlib as kit

# Where each thing stands on side A: file, the middle of the floor under its box, its turn about the upright axis (degrees,
# counter-clockwise from above). Side B is the same turned by 180 degrees.
PLACES = [
    ("floor", (0, 0, 0), 0), ("platform", (0, 0, 0), 0), ("walls", (0, 0, 0), 0), ("roof", (0, 0, 0), 0), ("outside", (0, 0, 0), 0),
    ("coach_1", (-2.5, 0, 4.3), 0), ("wheel_rack", (-12.4, 0, -6.8), 0), ("wheel_frame", (-6.2, 0, -9.4), 0), ("wheel_frame", (-1.0, 0, -12.2), 90),
    ("sleepers", (-3.8, 0, 12.0), 0), ("deck_load", (2.4, 1.2, 5.2), 0), ("trolley", (-8.2, 1.2, -1.8), 0), ("bins", (-20.4, 0, -3.4), 0),
    ("cupboards", (-5.5, 1.2, -1.0), 0), ("tool_rack", (-11.4, 0, 9.7), 0), ("tractor", (-16.4, 0, 1.9), 0), ("store", (-17.95, 0, -12.8), 0),
]
# layer: world = seen from above on the small map too, roof = hidden there. shadow: it throws one from MEDIUM up.
LAYER = {"roof": ("roof", False), "outside": ("roof", False), "walls": ("world", False), "floor": ("world", False), "marks": ("world", False)}
PAINT_GAIN, FLOOR_GAIN = 1.16, 0.98
LOW_FROM = 1500                     # a piece with more triangles than this has a simple version for LOW


def builders():
    out = {"coach_1": lambda low=False: pieces_coach.coach(1, low), "coach_2": lambda low=False: pieces_coach.coach(2, low)}
    for lib in (pieces_props, pieces_hall, pieces_marks):
        out.update(lib.ALL)
    return out


def placements():
    """(file, at, turn) for the whole hall."""
    out = []
    for name, at, turn in PLACES:
        out.append((name, at, turn))
        out.append(({"coach_1": "coach_2"}.get(name, name), (-at[0] + 0.0, at[1], -at[2] + 0.0), (turn + 180) % 360))
    out.append(("marks", (0, 0, 0), 0))
    return out


def inner(P, F, much=0.03):
    """Each corner moved a little towards the middle of its faces, so that a ray does not start in a joint."""
    mid = P[F].mean(1)
    acc, cnt = np.zeros_like(P), np.zeros(len(P))
    for k in range(3):
        np.add.at(acc, F[:, k], mid)
        np.add.at(cnt, F[:, k], 1)
    v = acc / np.maximum(cnt, 1)[:, None] - P
    ln = np.linalg.norm(v, axis=1, keepdims=True)
    return P + v / np.maximum(ln, 1e-9) * np.minimum(much, ln * 0.25)


def rays(V, F, G, P, N):
    """bake_shade.py in Blender: how much is close to each place, how much daylight reaches it."""
    with tempfile.TemporaryDirectory() as tmp:
        src, dst = os.path.join(tmp, "in.npz"), os.path.join(tmp, "out.npz")
        np.savez(src, V=V, F=F, G=G, P=P, N=N)
        exe = os.environ.get("BLENDER", "blender")
        r = subprocess.run([exe, "-b", "-t", "1", "--python", os.path.join(kit.HERE, "bake_shade.py"), "--", src, dst], capture_output=True, text=True)
        if not os.path.exists(dst):
            raise SystemExit("the shade was not made:\n" + r.stdout[-800:] + r.stderr[-2000:])
        d = np.load(dst)
        return {k: d[k] for k in ("near", "day", "hid")}


def open_places(F, P, N, near, day, hid):
    """A corner that lies hidden inside another thing (behind a column, under a ledge) takes the shade of its neighbours, those
    of its own field and those of the field that goes on there: its own darkness would spread over the whole field."""
    near, day, bad, n = near.copy(), day.copy(), hid > 0.15, len(hid)
    edges = F[:, [0, 1, 2, 1, 2, 0]].reshape(-1), F[:, [1, 2, 0, 0, 1, 2]].reshape(-1)
    spot = np.unique(np.hstack([np.round(P * 500), np.round(N * 20)]).astype(np.int64), axis=0, return_inverse=True)[1].reshape(-1)
    for k in range(12):                     # in turn along the edges and over the seams (corners of two fields in one spot)
        (to, by), at = (edges, np.arange(n)) if k % 2 == 0 else ((spot, np.arange(n)), spot)
        use = ~bad[by]
        cnt = np.bincount(to[use], minlength=n)
        fix = bad & (cnt[at] > 0)
        for a in (near, day):
            a[fix] = (np.bincount(to[use], a[by[use]], minlength=n) / np.maximum(cnt, 1))[at][fix]
        bad &= ~fix
    # one spot of one surface has one shade, the lighter: a narrow field between a door and a column is no dark hole
    low, high = np.full(n, np.inf), np.zeros(n)
    np.minimum.at(low, spot, near)
    np.maximum.at(high, spot, day)
    return low[spot], high[spot]


def shade(meshes, places, keep=None):
    """Bakes the soft shade into the corner colours of all meshes (name -> [high, low])."""
    V, F, G, n = [], [], [], 0
    for name, at, turn in places:
        if name in ("marks", "outside"):
            continue
        P, _, _, _, f, g, _ = meshes[name][0]
        V.append(P @ kit.rot("y", turn).T + np.array(at, float))
        F.append(f + n)
        G.append(g == kit.GLOW)
        n += len(P)
    where = {}
    for name, at, turn in places:
        where.setdefault(name, (at, turn))
    pts, nrm, jobs = [], [], []
    for name, pair in meshes.items():
        if name in ("marks", "outside", "coach_2") or name not in where:
            continue
        at, turn = where[name]
        R = kit.rot("y", turn)
        for q, a in enumerate(pair):
            if a is None:
                continue
            P, N = inner(a[0], a[4]) + a[1] * 0.02, a[1]
            jobs.append((name, q, len(P)))
            pts.append(P @ R.T + np.array(at, float))
            nrm.append(N @ R.T)
    P, N = np.vstack(pts), np.vstack(nrm)
    key = np.hstack([np.round(P * 250), np.round(N * 20)]).astype(np.int64)
    _, first, back = np.unique(key, axis=0, return_index=True, return_inverse=True)
    V, F, G = np.vstack(V), np.vstack(F), np.concatenate(G).astype(int)
    mark = hashlib.sha256(b"".join(np.round(a, 4).tobytes() for a in (V, F, G, P[first], N[first]))).hexdigest()
    d = np.load(keep) if keep and os.path.exists(keep) else {"mark": ""}
    if str(d["mark"]) != mark:
        d = rays(V, F, G, P[first], N[first])
        if keep:
            np.savez(keep, mark=mark, **d)
    near, day, hid = (d[k][back.reshape(-1)] for k in ("near", "day", "hid"))
    i = 0
    for name, q, k in jobs:
        a = list(meshes[name][q])
        light = open_places(a[4], a[0], a[1], near[i:i + k], day[i:i + k], hid[i:i + k])
        a[3] = tone(a[3], a[6], corners(a[4], a[5], k), *light)
        meshes[name][q] = tuple(a)
        if name == "coach_1" and "coach_2" in meshes:
            b = list(meshes["coach_2"][q])
            b[3] = tone(b[3], b[6], corners(b[4], b[5], k), *light)
            meshes["coach_2"][q] = tuple(b)
        i += k
    return meshes


def tone(C, S, G, near, day):
    """The paint under its shade: lighter than the colour the picture shows (the hall's light takes a fifth of it), never
    black, cooler where it is darker."""
    open_ = np.clip(1.0 - 1.15 * near, 0, 1)
    light = np.clip(day / 0.20, 0, 1.15)
    s = (0.56 + 0.44 * open_) * (0.84 + 0.17 * light)
    s = np.where(S > 0.5, np.clip(s, 0.42, 1.06), 1.0)[:, None]
    cool = 1.0 - (1.0 - np.minimum(s, 1.0)) * np.array([0.16, 0.05, 0.0])
    gain = np.where(S > 0.5, np.where(G == kit.FLOOR, FLOOR_GAIN, PAINT_GAIN), 1.0)[:, None]
    out = C.copy()
    out[:, :3] = np.clip(C[:, :3] * gain * s * cool, 0, 1)
    return out


def corners(F, G, n):
    """The material of each corner."""
    out = np.zeros(n, int)
    out[F.reshape(-1)] = np.repeat(G, 3)
    return out


def main():
    args = sys.argv[1:]
    out = args[args.index("--out") + 1] if "--out" in args else kit.OUT
    only = args[args.index("--only") + 1].split(",") if "--only" in args else None
    keep = args[args.index("--keep") + 1] if "--keep" in args else None
    make = builders()
    places = placements()
    names = [n for n in dict.fromkeys(p[0] for p in places)]
    meshes = {}
    for n in names:
        high = make[n]().arrays()
        low = make[n](True).arrays() if len(high[4]) > LOW_FROM or n in ("marks", "floor", "outside", "platform") else None
        meshes[n] = [high, low]
    if "--grey" not in args:
        meshes = shade(meshes, places, keep)
    total = 0
    pieces = {}
    for n in names:
        row = {}
        for q, a in enumerate(meshes[n]):
            if a is None:
                continue
            file = n + ("_low" if q else "")
            if only and n not in only:
                continue
            v, f = kit.write_glb(os.path.join(out, file + ".glb"), file, a)
            row["low" if q else "high"] = (v, f)
        pieces[n] = row
    count = {n: len(meshes[n][0][4]) for n in names}
    low = {n: len((meshes[n][1] or meshes[n][0])[4]) for n in names}
    lay = {"about": "COACH SHED: which model stands where. at = metres in the hall (x to the right, y up, z to the south), turn = degrees about the upright "
                    "axis, counter-clockwise from above. low = its simple version for LOW. layer roof = hidden on the small map.",
           "materials": MATERIALS, "pieces": []}
    for n, at, turn in places:
        layer, shadow = LAYER.get(n, ("world", True))
        lay["pieces"].append({"model": n, "low": n + "_low" if meshes[n][1] is not None else n, "at": [round(float(v), 3) for v in at], "turn": turn,
                              "layer": layer, "shadow": shadow})
        total += count[n]
    with open(os.path.join(out, "shed_layout.json"), "w", encoding="utf-8") as fh:
        fh.write("{\n \"about\": %s,\n \"materials\": [\n" % json.dumps(lay["about"]))
        fh.write(",\n".join("  " + json.dumps(m) for m in lay["materials"]))
        fh.write("\n ],\n \"pieces\": [\n")
        fh.write(",\n".join("  " + json.dumps(p) for p in lay["pieces"]))
        fh.write("\n ]\n}\n")
    for n in names:
        print("%-12s %6d  low %6d  x%d" % (n, count[n], low[n], sum(p[0] == n for p in places)))
    print("whole hall: %d triangles, LOW %d" % (total, sum(low[p[0]] for p in places)))


# How the game draws the four materials the models name: all are the world shader; the corner colour is the colour.
MATERIALS = [
    {"name": "Shed", "texture": "shed_atlas", "rough": 0.85, "specular": 0.3},
    {"name": "ShedFloor", "texture": "Art/Textures/floor_concrete", "normal": "Art/Textures/floor_concrete_n", "rough": 0.9, "specular": 0.3},
    {"name": "ShedGlow", "texture": "shed_atlas", "unshaded": True, "strength": 1.25},
    {"name": "ShedMarks", "texture": "shed_marks", "blend": True, "rough": 0.9, "specular": 0.0},
]

if __name__ == "__main__":
    main()
