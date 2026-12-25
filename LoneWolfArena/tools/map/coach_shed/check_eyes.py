"""COACH SHED: looks around from every place a player can stand and finds what must never be seen: the back of a face
(a hole in a model), or nothing at all where the hall is closed (a gap between two models). Blender only casts the rays.
A look that slips through the seam of two faces does not count: its neighbours a hair beside it must see the same fault.
One look in a hundred thousand may still meet a joint of a few millimetres (between two boards, beside a door): it is named, no fault.

usage: blender -b -t 1 --python check_eyes.py -- [--low] [--dir folder] [--rays n]
"""
import math
import os
import sys

import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import check_pieces as chk  # noqa: E402
import shedlib as kit  # noqa: E402

STEP = 1.55             # metres between two places
EYES = (0.45, 1.1, 1.65)        # lying, kneeling, standing
ROOM = 0.30             # a fighter's half width
HAIR = 0.0012           # radians: 1 cm at 8 m


def places(box):
    """Eyes over everything that can be stood on: the floor, the platform, the coaches' floors, the things of a jump's height."""
    lims = [(np.array(b["c"]) - np.array(b["size"]) / 2, np.array(b["c"]) + np.array(b["size"]) / 2) for b in box if abs(b["ax"][1]) < 1e-6]
    out = []
    for lo, hi in chk.HALL:
        for x in np.arange(lo[0] + 0.45, hi[0], STEP):
            for z in np.arange(lo[2] + 0.45, hi[2], STEP):
                for foot in (0.0, 1.0, 1.2, 2.2, 2.4):
                    if foot and not any(a[0] <= x <= b[0] and a[2] <= z <= b[2] and abs(b[1] - foot) < 0.01 for a, b in lims):
                        continue
                    for e in EYES:
                        p = np.array([x, foot + e, z])
                        if any((p > a - ROOM * np.array([1, 0, 1])).all() and (p < b + ROOM * np.array([1, 0, 1])).all() for a, b in lims):
                            continue
                        if any((p > a - (0, 0.05, 0)).all() and (p < b).all() for a, b in lims) or (foot == 0.0 and in_ramp(p, box)):
                            continue
                        out.append(p)
    return np.array(out)


def in_ramp(p, box):
    return any(chk.under(p[None], b)[0] for b in box if abs(b["ax"][1]) > 1e-6)


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    folder = args[args.index("--dir") + 1] if "--dir" in args else kit.OUT
    rays = int(args[args.index("--rays") + 1]) if "--rays" in args else 700
    lay, parts = chk.load(folder, "--low" in args)
    V, N, _, who, mat, names, _ = chk.gather(parts)
    solid = mat != kit.MARKS
    V, who = V[solid], who[solid]
    fn = np.cross(V[:, 1] - V[:, 0], V[:, 2] - V[:, 0])
    fn /= np.maximum(np.linalg.norm(fn, axis=1, keepdims=True), 1e-12)
    tree = BVHTree.FromPolygons(V.reshape(-1, 3).tolist(), np.arange(len(V) * 3).reshape(-1, 3).tolist(), all_triangles=True)
    eyes = places(kit.boxes())
    k = (np.arange(rays) + 0.5) / rays
    t = np.arange(rays) * math.pi * (3 - math.sqrt(5))
    D = np.stack([np.sqrt(1 - (1 - 2 * k) ** 2) * np.cos(t), 1 - 2 * k, np.sqrt(1 - (1 - 2 * k) ** 2) * np.sin(t)], 1)
    back, void = {}, []
    cast = tree.ray_cast

    def fault(o, d):
        """'' or what is wrong with this look, and what it hit."""
        hit, _, f, _ = cast(o, d)
        if f is None:
            # where does it leave the hall? Over the long walls it may: there is the sky
            if abs(d[2]) > 1e-6:
                s = ((14.0 if d[2] > 0 else -14.0) - o[2]) / d[2]
                if s > 0 and o[1] + d[1] * s > 4.55 and abs(o[0] + d[0] * s) < 21.6:
                    return "", None, None
            return "void", None, None
        return ("back" if fn[f] @ np.array(d) > 1e-4 else ""), hit, f

    def beside(o, d):
        """How many of four looks a hair beside this one are at fault too."""
        d = np.array(d)
        u = np.cross(d, (0.0, 1.0, 0.0) if abs(d[1]) < 0.9 else (1.0, 0.0, 0.0))
        u /= np.linalg.norm(u)
        v = np.cross(d, u)
        return sum(fault(o, (d + HAIR * (a * u + b * v)).tolist())[0] != "" for a, b in ((1, 1), (1, -1), (-1, 1), (-1, -1)))
    for i, e in enumerate(eyes):
        a = i * 2.399963                    # every place looks a little differently
        R = np.array([[math.cos(a), 0, math.sin(a)], [0, 1, 0], [-math.sin(a), 0, math.cos(a)]])
        o = Vector(e)
        for d in (D @ R.T).tolist():
            what, hit, f = fault(o, d)
            if what and beside(o, d) >= 2:
                if what == "void":
                    void.append((e, np.array(d)))
                else:
                    back.setdefault(names[who[f]], []).append((np.array(hit), e))
    print("EYES %d places, %d looks" % (len(eyes), len(eyes) * rays))
    bad = 0
    for n, l in sorted(back.items(), key=lambda q: -len(q[1])):
        P = np.array([q[0] for q in l])
        cell = np.round(P / 0.5).astype(int)
        u, first, c = np.unique(cell, axis=0, return_index=True, return_counts=True)
        o = np.argsort(-c)[:6]
        joint = len(l) <= len(eyes) * rays / 1e5
        bad += 0 if joint else len(l)
        near = lambda v: "[%.2f, %.2f, %.2f]" % tuple(v)
        print("  %-5s %-12s %5d looks: %s" % ("joint" if joint else "BACK", n, len(l), "; ".join("%d at %s from %s" % (c[j], near(P[first[j]]), near(l[first[j]][1])) for j in o)))
    if void:
        bad += len(void)
        print("  NOTHING %d looks" % len(void))
        q = np.array([np.concatenate([e, d]) for e, d in void])
        for r in q[np.linspace(0, len(q) - 1, min(10, len(q))).astype(int)]:
            print("     from %s towards %s" % (np.round(r[:3], 2).tolist(), np.round(r[3:], 2).tolist()))
    print("ALL GOOD" if not bad else "FAULTS %d looks of %d" % (bad, len(eyes) * rays), flush=True)


main()
