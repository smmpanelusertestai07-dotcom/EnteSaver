"""JUGNU's long hair, and her outline a little narrower (meshy/jugnu.glb of the Unity app).

Her hair was tied up under the goggles: from ten metres she looked like a man. Now one sees from there who she is:
- a thick plait comes from behind her left ear over the shoulder and lies on the front of the lime jacket, with a
  marigold band at its end;
- her hair is parted under the goggles and combed back over both ears and round the nape into the plait; a loose lock
  falls from each temple over the collar, and more hair beside the neck on to her right shoulder: a gun held low across
  the chest hides the plait, but not these;
- a waist WAIST narrower, and shoulders a little narrower and lower (points and normals only: the skeleton, and so the
  hit shapes, are the same for everybody).
The hair is built of tubes laid on her body and joined into her one mesh: no new bone, material or picture. Its colours
are places of her own colour map (the hair of her head, the band of her bun). It hangs on the head's bone, then the
neck's, then on those of the cloth under it, never on an arm's. Every tube is closed and made of few triangles: the
app's own importer makes the simpler bodies for far fighters of this one, and it takes nothing away at an open edge. The
flattest points of her body go for the hair: she keeps to TRIANGLES.
Works on the built file, after meshy_fit.py. A file with the plait is left alone.

usage: python3 tools/character/jugnu_hair.py [IN.glb [OUT.glb]]   (default: the Unity app's jugnu.glb, in place; the line
                                                                   in the manifest.json beside OUT is written too)
       python3 tools/character/jugnu_hair.py --check [GLB]        exit 1 if she has no plait
"""
import heapq
import json
import os
import struct
import sys

import numpy as np

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
GLB = os.path.join(ROOT, "Unity", "Assets", "WolfArena", "Resources", "Art", "character", "meshy", "jugnu.glb")
TRIANGLES = 19700                  # with a half and a quarter of these far off, a match with her in it keeps to its triangles and points
TYPES = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}

# Places of her colour map, in dots of MAP (from, to along the strands; from, to across them)
MAP = 2048.0
SIDE_A, SIDE_B = (687, 749, 1021, 1057), (687, 749, 1056, 1094)      # the hair at the side of her head
BACK_A, BACK_B = (454, 506, 1432, 1478), (454, 506, 1462, 1504)      # and at the back
BAND = (652, 663, 1030, 1084)                                        # the marigold band of her bun

# The plait: the line it lies on (m; x her left, y up, z forward) and which way is off her there
LINE = ((0.030, 1.600, -0.032), (0.054, 1.588, -0.026), (0.074, 1.568, -0.010), (0.086, 1.540, 0.016), (0.080, 1.505, 0.058),
        (0.060, 1.470, 0.090), (0.038, 1.432, 0.108), (0.020, 1.392, 0.126), (0.010, 1.350, 0.142), (0.006, 1.308, 0.155),
        (0.008, 1.262, 0.155), (0.013, 1.200, 0.148))
OFF = ((0.3, 0, -1), (0.6, 0, -0.8), (0.85, 0.1, -0.45), (0.9, 0.4, 0.2), (0.5, 0.55, 0.65), (0.25, 0.35, 0.9), (0.1, 0.15, 1),
       (0.05, 0.1, 1), (0, 0.05, 1), (0, 0, 1), (0, -0.05, 1), (0, -0.05, 1))
WIDE, THICK = 0.0265, 0.0175       # m: half its width and half its thickness
ROUND, RINGS = 0.088, 6            # m of the line for one round of a strand, and the rings of points in it
SWING, LOBE = 0.47, 0.53           # how far a strand swings to the side and how wide it is, as shares of WIDE
ALONG = (0, 0.02, 0.07, 0.14, 0.24, 0.36, 0.60)                 # m down the line ...
SIZE = (0.40, 0.95, 1.26, 1.24, 1.08, 0.98, 0.90)               # ... and how thick it is there, as a share
TAIL = 0.040                       # m of the line under the plait: the band and the tail

# The locks of her head's hair, a row a place down the lock: the place (as LINE), which way is off her there, how far the lock's middle is off
# her, half its width, half its thickness (m). Those for her right side are written as if it were her left.
LEFT = (      # from the temple over the ear down into the plait
    (0.064, 1.674, 0.068, 0.8, 0.2, 0.6, -0.004, 0.006, 0.004),
    (0.079, 1.657, 0.050, 0.95, 0.1, 0.3, 0.002, 0.02, 0.0085),
    (0.089, 1.630, 0.028, 1, 0, 0.1, 0.007, 0.031, 0.011),
    (0.090, 1.600, 0.010, 1, 0, 0, 0.01, 0.031, 0.0115),
    (0.084, 1.570, 0.004, 1, 0.1, 0.1, 0.013, 0.026, 0.011),
    (0.080, 1.542, 0.010, 1, 0.3, 0.2, 0.016, 0.016, 0.008))
RIGHT = (      # close to the head over the ear to the nape
    (0.064, 1.676, 0.066, 0.8, 0.2, 0.6, -0.004, 0.006, 0.004),
    (0.078, 1.654, 0.046, 0.95, 0.1, 0.3, 0, 0.02, 0.0065),
    (0.087, 1.630, 0.020, 1, 0, 0.05, 0.002, 0.033, 0.0075),
    (0.084, 1.612, -0.008, 0.95, 0, -0.3, 0.002, 0.033, 0.008),
    (0.069, 1.602, -0.034, 0.75, 0, -0.65, 0.002, 0.026, 0.008),
    (0.044, 1.597, -0.050, 0.4, 0, -0.9, 0.003, 0.018, 0.007))
PARTING = (      # parted in the middle under the goggles, to the temple
    (0.002, 1.706, 0.137, 0, 0.2, 1, -0.001, 0.006, 0.003),
    (0.020, 1.699, 0.135, 0.1, 0.2, 1, 0.002, 0.011, 0.0045),
    (0.040, 1.686, 0.125, 0.35, 0.15, 0.9, 0.003, 0.013, 0.0055),
    (0.057, 1.668, 0.106, 0.6, 0.1, 0.75, 0.004, 0.013, 0.006),
    (0.070, 1.648, 0.080, 0.85, 0, 0.5, 0.005, 0.012, 0.006),
    (0.078, 1.628, 0.054, 1, 0, 0.25, 0.005, 0.008, 0.005))
LOOSE_LEFT = (      # from the temple before the ear over the collar, to where the plait comes round the neck
    (0.066, 1.660, 0.080, 0.7, 0, 0.7, 0.002, 0.004, 0.003),
    (0.078, 1.632, 0.068, 0.8, 0, 0.6, 0.006, 0.01, 0.006),
    (0.080, 1.600, 0.062, 0.85, 0, 0.5, 0.009, 0.013, 0.0075),
    (0.074, 1.566, 0.070, 0.75, 0.1, 0.65, 0.01, 0.013, 0.0075),
    (0.067, 1.534, 0.084, 0.65, 0.2, 0.75, 0.011, 0.01, 0.006),
    (0.060, 1.505, 0.098, 0.5, 0.3, 0.8, 0.01, 0.004, 0.003))
LOOSE_RIGHT = (      # the same on her right, longer
    (0.066, 1.660, 0.078, 0.7, 0, 0.7, 0.002, 0.004, 0.003),
    (0.080, 1.632, 0.062, 0.8, 0, 0.6, 0.007, 0.013, 0.0065),
    (0.084, 1.600, 0.052, 0.9, 0, 0.45, 0.01, 0.019, 0.009),
    (0.084, 1.566, 0.054, 0.85, 0.1, 0.5, 0.011, 0.021, 0.01),
    (0.082, 1.532, 0.064, 0.75, 0.25, 0.6, 0.012, 0.02, 0.0095),
    (0.077, 1.498, 0.082, 0.55, 0.35, 0.75, 0.011, 0.015, 0.007),
    (0.070, 1.460, 0.100, 0.35, 0.3, 0.9, 0.009, 0.005, 0.003))
FALL_RIGHT = (      # the rest of the hair on her right, beside the neck on to the shoulder
    (0.078, 1.656, 0.022, 0.95, 0.1, 0.1, 0.004, 0.008, 0.004),
    (0.090, 1.626, 0.012, 1, 0, 0, 0.009, 0.02, 0.009),
    (0.093, 1.592, 0.006, 1, 0, 0, 0.012, 0.024, 0.0115),
    (0.090, 1.558, 0.008, 0.95, 0.15, 0.1, 0.015, 0.024, 0.012),
    (0.090, 1.526, 0.024, 0.8, 0.5, 0.2, 0.014, 0.022, 0.011),
    (0.091, 1.498, 0.048, 0.6, 0.65, 0.45, 0.012, 0.016, 0.008),
    (0.088, 1.466, 0.072, 0.45, 0.5, 0.75, 0.009, 0.005, 0.003))
NAPE = (      # behind, round the nape to her left, into the plait
    (-0.066, 1.632, -0.012, -0.9, 0, -0.4, 0.003, 0.012, 0.007),
    (-0.050, 1.612, -0.040, -0.6, 0, -0.8, 0.006, 0.02, 0.01),
    (-0.018, 1.602, -0.052, -0.2, 0, -1, 0.007, 0.024, 0.0115),
    (0.014, 1.600, -0.050, 0.15, 0, -1, 0.008, 0.024, 0.012),
    (0.038, 1.594, -0.042, 0.5, 0, -0.85, 0.01, 0.019, 0.0115),
    (0.056, 1.588, -0.031, 0.8, 0, -0.6, 0.012, 0.01, 0.008))

WAIST = 0.065                      # how much narrower she is from side to side at WAIST_Y (front to back: WAIST_DEEP)
WAIST_DEEP, WAIST_Y, WAIST_UP, WAIST_DOWN = 0.03, 1.165, 0.17, 0.13      # m: nothing changes from UP above and DOWN below
ARMS_IN, SLEEVE, SHOULDER_DOWN = 0.018, 0.08, 0.020      # the arms come in (m), the sleeves are slimmer (share), the shoulder falls (m)


# ------------------------------------------------------------------ her file

def read(path):
    data = open(path, "rb").read()
    n = struct.unpack_from("<I", data, 12)[0]
    js, blob = json.loads(data[20: 20 + n].decode("utf-8")), data[20 + n + 8:]
    tables = []
    for a in js["accessors"]:
        v, w = js["bufferViews"][a["bufferView"]], WIDTH[a["type"]]
        tables.append(np.frombuffer(blob, TYPES[a["componentType"]], a["count"] * w,
                                    v.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(a["count"], w))
    return js, tables


def write(path, js, tables):
    """The file again: every accessor in a view of its own, in the order they had, each on a multiple of four."""
    blob = b""
    for i, a in enumerate(js["accessors"]):
        if a["bufferView"] != i or a.get("byteOffset"):
            raise SystemExit("not one view an accessor")
        a["count"] = len(tables[i])
        view = js["bufferViews"][i]
        view["byteOffset"], view["byteLength"] = len(blob), tables[i].nbytes
        blob += tables[i].tobytes()
        blob += b"\0" * (-len(blob) % 4)
    js["buffers"][0]["byteLength"] = len(blob)
    text = json.dumps(js, separators=(",", ":")).encode("utf-8")
    text += b" " * (-len(text) % 4)
    with open(path, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(blob)) + struct.pack("<I4s", len(text), b"JSON") + text
                + struct.pack("<I4s", len(blob), b"BIN\0") + blob)


class Body:
    """Her one mesh: pos, nor, uv, tri, and wgt with a column for each bone; names and rest places of the bones."""

    def __init__(self, js, tables):
        prim, skin = js["meshes"][0]["primitives"][0], js["skins"][0]
        at = prim["attributes"]
        self.names = [js["nodes"][j]["name"] for j in skin["joints"]]
        self.bone = {n: i for i, n in enumerate(self.names)}
        self.pos, self.nor, self.uv = [tables[at[k]].astype(float) for k in ("POSITION", "NORMAL", "TEXCOORD_0")]
        self.tri = tables[prim["indices"]].reshape(-1, 3).astype(np.int64)
        self.wgt = np.zeros((len(self.pos), len(self.names)))
        np.add.at(self.wgt, (np.arange(len(self.pos))[:, None], tables[at["JOINTS_0"]].astype(int)), tables[at["WEIGHTS_0"]].astype(float))
        bind = tables[skin["inverseBindMatrices"]].astype(float).reshape(-1, 4, 4).transpose(0, 2, 1)
        self.rest = {n: np.linalg.inv(bind[i])[:3, 3] for i, n in enumerate(self.names)}

    def share(self, *starts):
        """How much each point hangs on the bones whose names begin so."""
        return self.wgt[:, [i for i, n in enumerate(self.names) if n.startswith(starts)]].sum(1)

    def put(self, js, tables):
        prim = js["meshes"][0]["primitives"][0]
        at = prim["attributes"]
        joints = np.argsort(-self.wgt, 1, kind="stable")[:, :4]
        wgt = np.take_along_axis(self.wgt, joints, 1)
        wgt = wgt / wgt.sum(1, keepdims=True)
        joints[wgt <= 0] = 0
        for i, rows in ((at["POSITION"], self.pos), (at["NORMAL"], self.nor), (at["TEXCOORD_0"], self.uv), (at["JOINTS_0"], joints),
                        (at["WEIGHTS_0"], wgt), (prim["indices"], self.tri.reshape(-1, 1))):
            tables[i] = rows.astype(tables[i].dtype)
        a = js["accessors"][at["POSITION"]]
        a["min"], a["max"] = [[float(x) for x in f(0)] for f in (tables[at["POSITION"]].min, tables[at["POSITION"]].max)]


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


def ease(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# ------------------------------------------------------------------ how far a place is off a mesh

def closest(p, a, b, c):
    """Places p (n) against triangles a, b, c (k): the distances (n, k), the nearest places on them and their shares of a, b, c."""
    p = p[:, None]
    ab, ac = b - a, c - a
    dot = lambda u, v: np.einsum("...i,...i", u, v)
    d1, d2 = dot(ab, p - a), dot(ac, p - a)
    d3, d4 = dot(ab, p - b), dot(ac, p - b)
    d5, d6 = dot(ab, p - c), dot(ac, p - c)
    va, vb, vc = d3 * d6 - d5 * d4, d5 * d2 - d1 * d6, d1 * d4 - d3 * d2
    safe = lambda x: np.where(np.abs(x) < 1e-18, 1e-18, x)
    v, w = vb / safe(va + vb + vc), vc / safe(va + vb + vc)
    u, one, none = 1 - v - w, np.ones_like(v), np.zeros_like(v)
    k = (d4 - d3) / safe(d4 - d3 + d5 - d6)
    for m, (x, y, z) in (((va <= 0) & (d4 >= d3) & (d5 >= d6), (none, 1 - k, k)),
                         ((vb <= 0) & (d2 >= 0) & (d6 <= 0), (1 - d2 / safe(d2 - d6), none, d2 / safe(d2 - d6))),
                         ((vc <= 0) & (d1 >= 0) & (d3 <= 0), (1 - d1 / safe(d1 - d3), d1 / safe(d1 - d3), none)),
                         ((d6 >= 0) & (d5 <= d6), (none, none, one)), ((d3 >= 0) & (d4 <= d3), (none, one, none)),
                         ((d1 <= 0) & (d2 <= 0), (one, none, none))):
        u, v, w = np.where(m, x, u), np.where(m, y, v), np.where(m, z, w)
    q = a * u[..., None] + b * v[..., None] + c * w[..., None]
    return np.linalg.norm(p - q, axis=2), q, np.stack([u, v, w], 2)


class Cloth:
    """Her body as the hair finds it."""

    REACH = 0.09       # m: triangles farther off do not matter

    def __init__(self, body):
        self.body = body
        self.corners = body.pos[body.tri]
        self.middle = self.corners.mean(1)
        self.radius = np.linalg.norm(self.corners - self.middle[:, None], axis=2).max(1)

    def near(self, p):
        """(metres off her, below 0 inside her; the nearest place on her; the bones there) for each place."""
        off, at, bones = np.empty(len(p)), np.empty((len(p), 3)), np.empty((len(p), len(self.body.names)))
        for i in range(0, len(p), 64):
            q = p[i: i + 64]
            some = np.where((np.linalg.norm(self.middle[None] - q[:, None], axis=2) - self.radius).min(0) < self.REACH)[0]
            some = some if len(some) else np.arange(len(self.middle))
            a, b, c = self.corners[some].transpose(1, 0, 2)
            d, places, shares = closest(q, a, b, c)
            best, row = d.argmin(1), np.arange(len(q))
            tri = some[best]
            side = ((q - places[row, best]) * np.cross(b - a, c - a)[best]).sum(1)
            off[i: i + 64] = np.where(side < 0, -1, 1) * d[row, best]
            at[i: i + 64] = places[row, best]
            bones[i: i + 64] = (self.body.wgt[self.body.tri[tri]] * shares[row, best][:, :, None]).sum(1)
        return off, at, bones

    def settle(self, line, away, height, keep):
        """The line at its height off her, smooth; the places `keep` stay."""
        q = line.copy()
        for _ in range(16):
            q += away * np.clip(height - self.near(q)[0], -0.006, 0.012)[:, None]
            for _ in range(3):
                q[1:-1] = q[1:-1] * 0.5 + (q[:-2] + q[2:]) * 0.25
            q[keep] = line[keep]
        return q


# ------------------------------------------------------------------ tubes of hair

def curve(places, n):
    """A smooth line through the places, n places of it equally far from each other."""
    c = np.asarray(places, float)
    k = np.r_[0, np.cumsum(np.linalg.norm(np.diff(c[:, :3], axis=0), axis=1) ** 0.5)]
    m = np.gradient(c, k, axis=0, edge_order=2)
    t = np.linspace(0, k[-1], 600)
    i = np.clip(np.searchsorted(k, t, side="right") - 1, 0, len(k) - 2)
    h = (k[i + 1] - k[i])[:, None]
    u = (t - k[i])[:, None] / h
    q = ((2 * u ** 3 - 3 * u ** 2 + 1) * c[i] + (u ** 3 - 2 * u ** 2 + u) * h * m[i] + (-2 * u ** 3 + 3 * u ** 2) * c[i + 1]
         + (u ** 3 - u ** 2) * h * m[i + 1])
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q[:, :3], axis=0), axis=1))]
    return np.stack([np.interp(np.linspace(0, s[-1], n), s, column) for column in q.T], 1)


def length(line):
    return np.r_[0, np.cumsum(np.linalg.norm(np.diff(line, axis=0), axis=1))]


def frames(line, away):
    """Across the line and off her, at each place of it."""
    along = unit(np.gradient(line, axis=0))
    off = unit(away - (away * along).sum(1, keepdims=True) * along)
    return np.cross(off, along), off


def to_and_fro(x):
    x = np.abs(x) % 2
    return np.where(x > 1, 2 - x, x)


class Hair:
    """Tubes, joined: pos, nor, uv, wgt, tri."""

    def __init__(self):
        self.parts, self.count = [], 0

    def tube(self, name, line, across, off, wide, thick, patch, wgt, sides, turn=0.5, start=0.0, once=False):
        """A tube round the line, `wide` to each side of it and `thick` off her and towards her (one number a place), with a point as its lid at
        each end: none is open. patch: its place on the map, gone along to and fro, a dot a millimetre, from `start` on, or `once` from end to end."""
        n, a = len(line), 2 * np.pi * (np.arange(sides) + turn) / sides
        wide, thick = [np.asarray(x, float) for x in (wide, thick)]
        cos, sin = np.cos(a)[None, :, None], np.sin(a)[None, :, None]
        pos = line[:, None] + cos * (wide[:, None] * across)[:, None] + sin * (thick[:, None] * off)[:, None]
        along, steps = unit(np.gradient(line, axis=0)), np.maximum(np.linalg.norm(np.gradient(line, axis=0), axis=1), 1e-6)
        slope = np.clip(np.gradient(wide) / steps, -1.2, 1.2)
        nor = unit(cos * (thick[:, None] * across)[:, None] + sin * (wide[:, None] * off)[:, None])
        nor = unit(nor - (slope[:, None] * along)[:, None])
        s = length(line)
        x0, x1, y0, y1 = patch
        x = x0 + (x1 - x0) * (s / s[-1] if once else to_and_fro(s * 1000 / (x1 - x0) + start))
        y = y0 + (y1 - y0) * to_and_fro(2 * (np.arange(sides) + 0.5) / sides)
        uv = np.stack(np.broadcast_arrays(x[:, None], y[None]), 2) / MAP
        i, j = np.arange(n - 1)[:, None] * sides, np.arange(sides)[None]
        k, m = (j + 1) % sides, n * sides
        tri = np.concatenate([np.stack(np.broadcast_arrays(*t), 2).reshape(-1, 3) for t in
                              ((i + j, i + sides + j, i + k), (i + k, i + sides + j, i + sides + k), (j, k, m), (m - sides + j, m - sides + k, m + 1))])
        lids = np.array([0, n - 1])
        pos = np.r_[pos.reshape(-1, 3), line[lids] + along[lids] * [[-0.002], [0.002]]]
        nor = np.r_[nor.reshape(-1, 3), along[lids] * [[-1], [1]]]
        uv, wgt = np.r_[uv.reshape(-1, 2), uv[lids].mean(1)], np.r_[np.repeat(wgt, sides, 0), wgt[lids]]
        g = np.cross(pos[tri[:, 1]] - pos[tri[:, 0]], pos[tri[:, 2]] - pos[tri[:, 0]])
        inward = (g * nor[tri].sum(1)).sum(1) < 0
        tri[inward] = tri[inward][:, ::-1]
        self.parts.append((pos, nor, uv, wgt, tri + self.count))
        self.count += len(pos)

    def joined(self):
        return [np.concatenate(x) for x in zip(*self.parts)]


# ------------------------------------------------------------------ her hair

def on(body, **shares):
    w = np.zeros(len(body.names))
    for name, share in shares.items():
        w[body.bone[name]] = share
    return w


def smooth(rows, times):
    for _ in range(times):
        rows[1:-1] = rows[1:-1] * 0.5 + (rows[:-2] + rows[2:]) * 0.25
    return rows


def hang(cloth, line, s):
    """What hair hangs on that leaves her head at s = 0.045 (m along the line): the head, then the neck, then from the collar down the bones of
    the cloth under it; never an arm."""
    body = cloth.body
    bones = cloth.near(line)[2]
    bones[:, [n.endswith(("_l", "_r")) and not n.startswith("clavicle") for n in body.names]] = 0
    bones = smooth(bones / bones.sum(1, keepdims=True), 30)
    t, u = [np.clip(x, 0, 1)[:, None] for x in ((s - 0.045) / 0.05, (s - 0.10) / 0.06)]
    return smooth(((1 - t) * on(body, head=1) + t * on(body, neck_01=1)) * (1 - u) + bones * u, 8)


def plait(hair, cloth):
    """Three strands over and under each other, the band, the tail."""
    body = cloth.body
    c = curve(np.c_[LINE, OFF], 96)
    line, away = c[:, :3], unit(c[:, 3:])
    s = length(line)
    hidden = s < 0.035                                # it begins under the hair of her head
    line = cloth.settle(line, away, THICK * 0.86 * np.interp(s, ALONG, SIZE), hidden)
    s = length(line)
    bones = hang(cloth, line, s)

    def at(x, rows):
        return np.stack([np.interp(x, s, column) for column in rows.T], 1)

    end = s[-1] - TAIL
    n = int(round(end / ROUND * RINGS))
    t = np.linspace(0, end, n)
    q = at(t, line)
    across, off = frames(q, unit(at(t, away)))
    size = np.interp(t, [*ALONG[:-1], end - 0.012, end], [*SIZE[:-1], 0.80, 0.62])
    for k, patch in enumerate((SIDE_A, SIDE_B, BACK_A)):
        turn = 2 * np.pi * (t / ROUND + k / 3)
        c = q + (np.sin(turn) * size * WIDE * SWING)[:, None] * across - (np.sin(2 * turn) * size * THICK * 0.40)[:, None] * off
        along = unit(np.gradient(c, axis=0))
        a = unit(across - (across * along).sum(1, keepdims=True) * along)
        b = np.cross(along, a)
        b *= np.sign((b * off).sum(1, keepdims=True))
        hair.tube("strand%d" % k, c, a, b, size * WIDE * LOBE, size * THICK * 0.62, patch, at(t, bones), 4, turn=0.25, start=0.37 * k)
    f = np.linspace(end - 0.04, s[-1], 32)
    fa, fb = frames(at(f, line), unit(at(f, away)))

    def there(x):
        return [at(x, line)] + [unit(np.stack([np.interp(x, f, column) for column in rows.T], 1)) for rows in (fa, fb)]

    t = end + np.array([-0.020, -0.013, 0.001, 0.009])
    hair.tube("band", *there(t), [0.0160, 0.0205, 0.0205, 0.0160], [0.0130, 0.0165, 0.0165, 0.0130], BAND, at(t, bones), 8, once=True)
    t = np.array([end + 0.004, end + 0.014, end + 0.026, s[-1] - 0.004, s[-1] + 0.004])
    q, a, b = there(t)
    q[-1] = q[-2] + (q[-2] - q[-3]) * 0.6
    hair.tube("tail", q, a, b, [0.0125, 0.0185, 0.0180, 0.0105, 0.0040], [0.0095, 0.0135, 0.0125, 0.0070, 0.0030], BACK_B, at(t, bones), 6)


def lock(hair, cloth, name, rows, patch, rings, sides=5, start=0.0, right=False, leaves=None):
    """A strand of her head's hair. rows: down the strand, the place (x, y, z), the way off her there (x, y, z), how far its middle is off her,
    half its width, half its thickness; for her left side, `right` mirrors them. leaves: how far down it leaves her head (m), None: it lies
    on it to its end."""
    rows = np.array(rows) * ([-1, 1, 1, -1, 1, 1, 1, 1, 1] if right else 1)
    c = curve(rows[:, :6], 40)
    x, given = np.linspace(0, 1, 40), np.linspace(0, 1, len(rows))
    line = cloth.settle(c[:, :3], unit(c[:, 3:]), np.interp(x, given, rows[:, 6]), np.zeros(40, bool))
    bones = np.repeat(on(cloth.body, head=1)[None], 40, 0) if leaves is None else hang(cloth, line, length(line) - leaves + 0.045)
    t = np.linspace(0, 1, rings)
    q, o, bones = [np.stack([np.interp(t, x, column) for column in table.T], 1) for table in (line, unit(c[:, 3:]), bones)]
    wide, thick = [np.interp(t, given, rows[:, k]) for k in (7, 8)]
    hair.tube(name, q, *frames(q, unit(o)), wide, thick, patch, bones, sides, start=start)


def round_her_head(hair, cloth):
    lock(hair, cloth, "left", LEFT, BACK_A, 7, start=0.3)
    lock(hair, cloth, "right", RIGHT, SIDE_B, 6, start=0.3, right=True)
    lock(hair, cloth, "parting_left", PARTING, BACK_A, 6, sides=4, start=0.1)
    lock(hair, cloth, "parting_right", PARTING, SIDE_A, 6, sides=4, start=0.1, right=True)
    lock(hair, cloth, "loose_left", LOOSE_LEFT, SIDE_A, 7, sides=4, start=0.2, leaves=0.07)
    lock(hair, cloth, "loose_right", LOOSE_RIGHT, BACK_B, 9, sides=4, start=0.2, right=True, leaves=0.07)
    lock(hair, cloth, "fall_right", FALL_RIGHT, SIDE_A, 9, start=0.6, right=True, leaves=0.075)
    lock(hair, cloth, "nape", NAPE, SIDE_A, 6, start=0.1)


# ------------------------------------------------------------------ her outline

def bend(pos, nor, move, much):
    """The points moved by the smooth field `move`, each by its share `much`, and their normals as that bends them."""
    e = 1e-4
    d = move(pos) * much[:, None]
    turn = np.eye(3) + np.stack([(move(pos + e * k) - move(pos - e * k)) * much[:, None] / (2 * e) for k in np.eye(3)], 2)
    return d, unit(np.linalg.solve(turn.transpose(0, 2, 1), nor[..., None])[..., 0])


def waist(body):
    def move(p):
        x, y, z = p[:, 0], p[:, 1] - WAIST_Y, p[:, 2] - 0.01
        k = np.where(y > 0, 1 - ease(0, WAIST_UP, y), 1 - ease(0, WAIST_DOWN, -y))
        return np.stack([-WAIST * k * np.sign(x) * np.minimum(np.abs(x), 0.17), 0 * y, -WAIST_DEEP * k * np.clip(z, -0.13, 0.13)], 1)

    arm = body.share("upperarm", "lowerarm", "hand", "thumb", "index", "middle", "ring", "pinky")
    d, body.nor = bend(body.pos, body.nor, move, 1 - ease(0, 0.5, arm))
    body.pos = body.pos + d


def shoulders(body):
    """Both arms are let down in thought, the shoulders are bent there, and every point goes back to the rest pose through its own weights."""
    body_only = 1 - body.share("pelvis", "thigh", "calf", "foot", "ball", "head")
    out, nor = body.pos.copy(), body.nor.copy()
    for s, side in ((1.0, "_l"), (-1.0, "_r")):
        a, elbow = body.rest["upperarm" + side], body.rest["lowerarm" + side]
        dx, dy = (elbow - a)[:2]
        turn = -s * (np.radians(82.5) - np.arctan2(-dy, s * dx))
        r = np.array([[np.cos(turn), -np.sin(turn), 0], [np.sin(turn), np.cos(turn), 0], [0, 0, 1]])
        w = body.wgt[:, [i for i, n in enumerate(body.names)
                         if n.endswith(side) and not n.startswith(("clavicle", "thigh", "calf", "foot", "ball"))]].sum(1)
        m = (1 - w)[:, None, None] * np.eye(3) + w[:, None, None] * r
        down = body.pos + w[:, None] * ((body.pos - a) @ (r - np.eye(3)).T)
        mine = s * body.pos[:, 0] > 0
        # the middle of the sleeve, slice by slice below the joint
        below, slices, mids = a[1] - down[:, 1], np.arange(0.02, 0.27, 0.02), []
        for t in slices:
            p = down[(w > 0.85) & mine & (np.abs(below - t) < 0.016)]
            mids.append([(s * p[:, 0]).min() / 2 + (s * p[:, 0]).max() / 2, p[:, 2].min() / 2 + p[:, 2].max() / 2] if len(p) > 5 else [np.nan] * 2)
        mids = np.array(mids)
        there = np.isfinite(mids[:, 0])
        fit = [np.polyfit(slices[there], mids[there, k], 1) for k in (0, 1)]

        def move(p):
            u, t = s * p[:, 0], a[1] - p[:, 1]
            mid_u, mid_z = [np.polyval(f, np.clip(t, 0.02, 0.26)) for f in fit]
            come = ARMS_IN * ease(0.145, 0.205, u) * (1 - 0.72 * ease(0.05, 0.26, t) - 0.28 * ease(0.26, 0.42, t))
            slim = SLEEVE * (1 - ease(0.10, 0.25, t)) * ease(0.165, 0.215, u)
            fall = SHOULDER_DOWN * (0.55 * ease(0.09, 0.235, u) + 0.45 * ease(0.17, 0.29, u)) * (1 - ease(-0.015, 0.17, t))
            return np.stack([s * (-come - slim * (u - mid_u)), -fall, -slim * (p[:, 2] - mid_z)], 1)

        d, n = bend(down, np.linalg.solve(m.transpose(0, 2, 1), body.nor[..., None])[..., 0], move, body_only * mine)
        out += np.linalg.solve(m, d[..., None])[..., 0]
        moved = (np.abs(d).sum(1) > 1e-6) & mine
        nor[moved] = unit(np.einsum("nji,nj->ni", m, n))[moved]
    body.pos, body.nor = out, nor


# ------------------------------------------------------------------ her triangles

def fewer(body, want):
    """Takes points out of her body, the flattest first, until `want` triangles are left: every other point keeps its place, normal, place on
    the map and bones. A point goes where a neighbour can take its triangles over; points at a seam of the map stay."""
    pos, nor, uv, wgt = body.pos, body.nor, body.uv, body.wgt
    tri, live, left = [tuple(int(i) for i in t) for t in body.tri], [True] * len(body.tri), len(body.tri)
    head, hand = body.share("head", "neck_01"), body.share("hand", "thumb", "index", "middle", "ring", "pinky")
    care = np.where(hand > 0.5, 5.0, 1.0)              # where one looks: her face, then her head and hands
    care[head > 0.5] = 6
    care[(head > 0.5) & (nor[:, 2] > 0.2)] = 14
    e1, e2 = uv[body.tri[:, 1]] - uv[body.tri[:, 0]], uv[body.tri[:, 2]] - uv[body.tri[:, 0]]
    cloth = np.linalg.norm(np.cross(pos[body.tri[:, 1]] - pos[body.tri[:, 0]], pos[body.tri[:, 2]] - pos[body.tri[:, 0]]), axis=1).sum()
    metres = np.sqrt(cloth / np.abs(e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0]).sum())          # of cloth across the whole map
    place = np.unique(pos, axis=0, return_inverse=True)[1].reshape(-1)
    seam = np.bincount(place)[place] > 1
    at, near = [[] for _ in pos], [set() for _ in range(place.max() + 1)]
    for i, t in enumerate(tri):
        for k in range(3):
            at[t[k]].append(i)
            near[place[t[k]]].update((place[t[k - 1]], place[t[k - 2]]))
    version, debt = [0] * len(pos), np.zeros(len(pos))

    def area(t):
        x, y, z = uv[t[:, 0]], uv[t[:, 1]], uv[t[:, 2]]
        return (y[:, 0] - x[:, 0]) * (z[:, 1] - x[:, 1]) - (y[:, 1] - x[:, 1]) * (z[:, 0] - x[:, 0])

    def cost(u, v):
        """What it does to her when v takes over from u: millimetres, with the picture, the light and the bones counted in; None when it cannot."""
        ring = at[u]
        keep = np.array([tri[i] for i in ring if v not in tri[i]])
        if len(ring) - len(keep) != 2 or len(near[place[u]] & near[place[v]]) != 2 or len(near[place[u]]) != len(ring):
            return None
        new = np.where(keep == u, v, keep)
        a, b, c = pos[new[:, 0]], pos[new[:, 1]], pos[new[:, 2]]
        g, h = np.cross(b - a, c - a), np.cross(pos[keep[:, 1]] - pos[keep[:, 0]], pos[keep[:, 2]] - pos[keep[:, 0]])
        size, was = np.linalg.norm(g, axis=1), np.linalg.norm(h, axis=1)
        if (size < 1e-9).any() or ((g * h).sum(1) < 0.75 * size * was).any():
            return None
        longest = np.maximum(np.maximum(((b - a) ** 2).sum(1), ((c - b) ** 2).sum(1)), ((a - c) ** 2).sum(1))
        if (size / longest < 0.10).any() or ((nor[new].sum(1) * g).sum(1) < 2.1 * size).any() or (area(new) * area(keep) <= 0).any():
            return None
        d, _, shares = closest(pos[u][None], a, b, c)
        i = d[0].argmin()
        t, s = new[i], shares[0, i]
        n = unit(s @ nor[t])
        return care[u] * (1000 * d[0, i] + 350 * metres * np.linalg.norm(s @ uv[t] - uv[u]) + 7 * np.linalg.norm(n - nor[u])
                          + 8 * np.abs(s @ wgt[t] - wgt[u]).sum())

    heap = []

    def put(u):
        if seam[u] or not at[u]:
            return
        ways = [(c, v) for v in sorted({x for i in at[u] for x in tri[i]} - {u}) for c in [cost(u, v)] if c is not None]
        if ways:
            c, v = min(ways)
            heapq.heappush(heap, (c + debt[u], u, v, version[u]))

    for u in range(len(pos)):
        put(u)
    last = 0.0
    while left > want:
        c, u, v, k = heapq.heappop(heap)
        if k != version[u] or not at[u]:
            continue
        last, around = c, {x for i in at[u] for x in tri[i]} - {u}
        for i in at[u]:
            if v in tri[i]:
                live[i], left = False, left - 1
                for x in tri[i]:
                    if x != u:
                        at[x].remove(i)
            else:
                tri[i] = tuple(v if x == u else x for x in tri[i])
                at[v].append(i)
        at[u], debt[v] = [], max(debt[v], c)
        for q in near[place[u]]:
            near[q].discard(place[u])
        for x in around:
            near[place[x]] |= {place[y] for i in at[x] for y in tri[i]} - {place[x]}
        for x in around:
            version[x] += 1
        for x in sorted(around):
            put(x)
    print("  %d triangles of her body went, the dearest changed it by %.1f mm" % (len(tri) - left, last))
    return np.array([t for t, there in zip(tri, live) if there])


# ------------------------------------------------------------------ all of it

def has_plait(body):
    """Whether something with the band's place on the map lies on the front of her jacket."""
    x, y = body.uv[:, 0] * MAP, body.uv[:, 1] * MAP
    band = (x >= BAND[0]) & (x <= BAND[1]) & (y >= BAND[2]) & (y <= BAND[3])
    return bool((band & (body.pos[:, 1] < 1.35) & (body.pos[:, 2] > 0.1)).sum() >= 8)


def open_edges(pos, tris):
    """meshy_fit.py open_edges(): the edges that only one triangle has, points at one place being one."""
    _, at = np.unique(np.round(np.asarray(pos, np.float64), 6), axis=0, return_inverse=True)
    t = at.ravel()[tris]
    e = np.sort(np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]), 1)
    return int((np.unique(e, axis=0, return_counts=True)[1] == 1).sum())


def book(path, body):
    """Her line in the manifest.json beside the file."""
    name = os.path.join(os.path.dirname(os.path.abspath(path)), "manifest.json")
    if not os.path.exists(name):
        return
    text = open(name, encoding="utf-8").read()
    entry = next((c for c in json.loads(text)["characters"] if c["file"] == os.path.basename(path)), None)
    if entry is None:
        return
    a = text.index('"file": "%s"' % entry["file"])
    b = text.find('"file"', a + 6)
    part = text[a: b if b > 0 else len(text)]
    for key, now in (("triangles", len(body.tri)), ("vertices", len(body.pos)), ("open_edges", open_edges(body.pos, body.tri))):
        was = '"%s": %d,' % (key, entry[key])
        if part.count(was) != 1:
            raise SystemExit("%s: %s" % (name, key))
        part = part.replace(was, '"%s": %d,' % (key, now))
    open(name, "w", encoding="utf-8").write(text[:a] + part + (text[b:] if b > 0 else ""))


def make(body):
    waist(body)
    shoulders(body)
    cloth, hair = Cloth(body), Hair()
    plait(hair, cloth)
    round_her_head(hair, cloth)
    pos, nor, uv, wgt, tri = hair.joined()
    print("  %d triangles of hair" % len(tri))
    body.tri = fewer(body, TRIANGLES - len(tri))
    used = np.unique(body.tri)
    new = np.full(len(body.pos), -1)
    new[used] = np.arange(len(used))
    body.tri = np.concatenate([new[body.tri], tri + len(used)])
    body.pos, body.nor, body.uv, body.wgt = [np.concatenate([a[used], b]) for a, b in
                                             ((body.pos, pos), (body.nor, nor), (body.uv, uv), (body.wgt, wgt))]


def main(args):
    check = "--check" in args
    paths = [a for a in args if a != "--check"]
    src = paths[0] if paths else GLB
    dst = paths[1] if len(paths) > 1 else src
    js, tables = read(src)
    body = Body(js, tables)
    if check or has_plait(body):
        print("%s: she %s her plait" % (src, "has" if has_plait(body) else "is without"))
        return 0 if has_plait(body) else 1
    make(body)
    body.put(js, tables)
    write(dst, js, tables)
    book(dst, body)
    print("%s: %d triangles, %d points" % (dst, len(body.tri), len(body.pos)))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
