"""COACH SHED: the soft shade of every corner, found with rays in Blender (its ray tree is fast; nothing is rendered).

For each corner: how much is close to it (corners, undersides, the foot of a thing) and how much daylight reaches it (the
roof's glass, the open sides). build.py mixes both into the corner colours, so that the hall has depth on every graphics
level without a light or a shadow at run time.
usage: blender -b -t 1 --python bake_shade.py -- in.npz out.npz
in: V, F the solid faces of the whole hall, G 1 for a face that shines; P, N the places to shade.
out: near, day (0..1); hid, the share of rays that see a face from behind (the place lies hidden inside another thing)
"""
import math
import sys

import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

RAYS = 44
REACH = 1.5         # metres: farther things do not count as close
FAR = 60.0


def main():
    src, dst = sys.argv[sys.argv.index("--") + 1:][:2]
    d = np.load(src)
    tree = BVHTree.FromPolygons(d["V"].tolist(), d["F"].tolist(), all_triangles=True)
    shine = d["G"].astype(bool).tolist()
    P, N = d["P"], d["N"]
    # one fan of directions, denser along the normal (what counts for a dull surface)
    k = (np.arange(RAYS) + 0.5) / RAYS
    r, t = np.sqrt(k), np.arange(RAYS) * math.pi * (3 - math.sqrt(5))
    fan = np.stack([r * np.cos(t), r * np.sin(t), np.sqrt(1 - k)], 1)
    near, day, hid = np.zeros(len(P)), np.zeros(len(P)), np.zeros(len(P))
    up = np.where(np.abs(N[:, 1:2]) < 0.9, [[0.0, 1.0, 0.0]], [[1.0, 0.0, 0.0]])
    A = np.cross(up, N)
    A /= np.maximum(np.linalg.norm(A, axis=1, keepdims=True), 1e-9)
    B = np.cross(N, A)
    cast = tree.ray_cast
    for i in range(len(P)):
        dirs = fan[:, :1] * A[i] + fan[:, 1:2] * B[i] + fan[:, 2:] * N[i]
        o = Vector(P[i])
        a = b = h = 0.0
        for v in dirs.tolist():
            _, n, face, dist = cast(o, v, FAR)
            if face is None:
                b += 1.0
            else:
                if dist < REACH:
                    a += (1.0 - dist / REACH) ** 0.8
                if shine[face]:
                    b += 1.0
                if dist < REACH and n[0] * v[0] + n[1] * v[1] + n[2] * v[2] > 0:
                    h += 1.0
        near[i], day[i], hid[i] = a / RAYS, b / RAYS, h / RAYS
    np.savez(dst, near=near, day=day, hid=hid)
    print("SHADED", len(P), flush=True)


main()
