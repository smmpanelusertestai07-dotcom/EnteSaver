"""The ROOKIE tee as a T-shirt that hangs: its points, normals and bone weights in the Unity app's character.glb.

Stage B (build_stage_b.py) lays the tee 12 mm off the skin all round and pushes it out once more over the
shorts, and the game grows it by another 6 mm (TEE_GROW_M): it stood off the shoulders like two balloons,
followed the waist like a corset, its sleeves ended high on the shoulder and its hem was in teeth, as if
torn. Here its points move (the same points, triangles and UVs; the skeleton and every other mesh stay):
- it lies on the shoulders, the chest and the back (SHOULDER_OFF off the skin), its neckline nearer the
  neck;
- below the chest it hangs from the chest and the shoulder blades towards the hips (HANG of the hollow
  of the waist and the back is bridged) and ends in one level, smooth hem HEM_Y over the shorts;
- its sleeves are SLEEVE_END long along the upper arm, end square to it and stand a little off it;
- its normals are the new shape's, and every point hangs on the bones of the skin (or the shorts)
  under it, evened out over the part that hangs and under the arms.
Works on the built file and only on it (it needs stage B's tee; a tee already in this shape is left
alone). Everything is written in place, as keep_layout.py does: nothing else in the file moves.
A new character.glb gets its new tee here too: after the app's menu "Take the pictures out of the
character's GLB". The app's test for it: ClothesTests.

usage: python3 tools/character/tee_shape.py [GLB ...]           (default: the Unity app's character.glb)
       python3 tools/character/tee_shape.py --check [GLB ...]   exit 1 if a tee is not in this shape
"""
import json
import os
import struct
import sys

import numpy as np

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
GLB = os.path.join(ROOT, "Unity", "Assets", "WolfArena", "Resources", "Art", "character", "character.glb")
TEE, SHORTS = "Outfit_default_Top", "Outfit_default_Shorts"
SKIN = ["Body_Torso", "Body_Head", "Body_ArmsUpper", "Body_LegsUpper"]
SHOULDER_OFF = 0.0045      # m off the skin where the cloth lies (the game's grow comes on top)
CHEST_OFF = 0.006          # the same from the chest down and on the sleeves
BLADE_OFF = 0.009          # the same behind the armpits and on the shoulder blades, which move most when an arm goes up
ARM_BACK, ARM_BACK_OFF = (0.243, 1.434, -0.055), 0.004   # behind the shoulder joint it stands so much further off: the muscle comes up there when he lies
HANG = 0.62                # how much of a hollow under the chest line the hanging cloth bridges
CHEST_Y = 1.27             # m: from here down it hangs
HEM_Y = (0.935, 0.925)     # m: the hem in front and behind
HEM_OFF = 0.011            # m off the shorts at the hem
SLEEVE_FROM, SLEEVE_END = 0.045, 0.165   # m along the upper arm from its joint: where the sleeve begins to be longer, and ends
SLEEVE_OFF = 0.013         # m off the arm at the sleeve's end
PIT_Y = (1.36, 1.43)       # m: from here down the cloth under the arm shares its bones evenly
NECK = (0.76, 0.86, 0.90)  # the neckline's distance to the neck's axis: at the sides, in front, behind (of stage B's)
NECK_REACH = 0.095         # m: the cloth round the neckline that moves with it
TYPES = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


class File:
    """A GLB whose accessors are read and written where they lie."""

    def __init__(self, path):
        self.data = bytearray(open(path, "rb").read())
        self.json_len = struct.unpack_from("<I", self.data, 12)[0]
        self.js = json.loads(self.data[20: 20 + self.json_len].decode("utf-8"))
        self.bin = 20 + self.json_len + 8

    def view(self, i):
        a = self.js["accessors"][i]
        v = self.js["bufferViews"][a["bufferView"]]
        if v.get("byteStride"):
            raise ValueError("interleaved")
        n = WIDTH[a["type"]]
        return np.frombuffer(self.data, TYPES[a["componentType"]], a["count"] * n,
                             self.bin + v.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(a["count"], n)

    def prim(self, name):
        for m in self.js["meshes"]:
            if m["name"] == name:
                return m["primitives"][0]
        raise KeyError(name)

    def bones(self):
        """(names, rest places of their joints)"""
        sk = self.js["skins"][0]
        ibm = self.view(sk["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1).astype(float)
        return [self.js["nodes"][j]["name"] for j in sk["joints"]], np.linalg.inv(ibm)[:, :3, 3]

    def mesh(self, name):
        """(points, triangles, weights by bone)"""
        p = self.prim(name)
        at = p["attributes"]
        w = self.view(at["WEIGHTS_0"])
        w = w.astype(float) / (np.iinfo(w.dtype).max if w.dtype.kind == "u" else 1.0)
        full = np.zeros((len(w), len(self.js["skins"][0]["joints"])))
        np.add.at(full, (np.arange(len(w))[:, None], self.view(at["JOINTS_0"]).astype(int)), w)
        return self.view(at["POSITION"]).astype(float), self.view(p["indices"]).reshape(-1, 3).astype(np.int64), full

    def put(self, i, rows):
        """Writes an accessor's rows in place; its least and greatest values, when it says them, in the JSON's own text."""
        rows = np.asarray(rows, TYPES[self.js["accessors"][i]["componentType"]])
        self.view(i)[...] = rows
        a = self.js["accessors"][i]
        if "min" in a:
            old = [a[k] for k in ("max", "min")]
            a["max"], a["min"] = [[float(x) for x in f(0)] for f in (rows.max, rows.min)]
            text = self.data[20: 20 + self.json_len].decode("utf-8")
            for k, was in zip(("max", "min"), old):
                text = _swap(text, k, was, a[k])
            self._text(text)

    def _text(self, text):
        raw = text.rstrip(" ").encode("utf-8")
        raw += b" " * (-len(raw) % 4)
        self.data = bytearray(self.data[:12] + struct.pack("<I", len(raw)) + self.data[16:20] + raw + self.data[20 + self.json_len:])
        struct.pack_into("<I", self.data, 8, len(self.data))
        self.json_len = len(raw)
        self.bin = 20 + self.json_len + 8


def _swap(text, key, was, now):
    """Puts the list `now` in the one place of the JSON text where `key` has the values `was`."""
    at = [i for i in range(len(text)) if text.startswith('"%s"' % key, i)]
    hits = []
    for i in at:
        a = text.index("[", i)
        b = text.index("]", a)
        if text[i + len(key) + 2: a].strip() == ":" and [float(x) for x in text[a + 1: b].split(",") if x.strip()] == [float(x) for x in was]:
            hits.append((a, b))
    if len(hits) != 1:
        raise ValueError("%s: %d places" % (key, len(hits)))
    a, b = hits[0]
    return text[: a + 1] + ",".join(repr(x) for x in now) + text[b:]


# ------------------------------------------------------------------ the body under the cloth

class Surface:
    def __init__(self, meshes):
        n = 0
        ps, ts, ws = [], [], []
        for p, t, w in meshes:
            ps.append(p), ts.append(t + n), ws.append(w)
            n += len(p)
        self.p, self.t, self.w = np.concatenate(ps), np.concatenate(ts), np.concatenate(ws)
        self.a, self.b, self.c = (self.p[self.t[:, k]] for k in range(3))
        n = np.cross(self.b - self.a, self.c - self.a)
        self.n = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
        self.mid = (self.a + self.b + self.c) / 3

    def near(self, p):
        """(the closest point, its triangle's outward normal, its bone weights)"""
        few = np.argpartition(((self.mid - p) ** 2).sum(1), 64)[:64]        # (the triangles are small and alike in size)
        a, b, c = self.a[few], self.b[few], self.c[few]
        ab, ac, ap, bp, cp = b - a, c - a, p - a, p - b, p - c
        d1, d2, d3, d4, d5, d6 = ((u * v).sum(1) for u, v in ((ab, ap), (ac, ap), (ab, bp), (ac, bp), (ab, cp), (ac, cp)))
        va, vb, vc = d3 * d6 - d5 * d4, d5 * d2 - d1 * d6, d1 * d4 - d3 * d2
        den = np.maximum(va + vb + vc, 1e-18)
        bar = np.stack([1 - vb / den - vc / den, vb / den, vc / den], 1)
        o, z = np.ones(len(a)), np.zeros(len(a))
        k = (d4 - d3) / np.maximum(d4 - d3 + d5 - d6, 1e-18)
        for m, x in (((va <= 0) & (d4 >= d3) & (d5 >= d6), (z, 1 - k, k)),
                     ((vb <= 0) & (d2 >= 0) & (d6 <= 0), (1 - d2 / np.maximum(d2 - d6, 1e-18), z, d2 / np.maximum(d2 - d6, 1e-18))),
                     ((vc <= 0) & (d1 >= 0) & (d3 <= 0), (1 - d1 / np.maximum(d1 - d3, 1e-18), d1 / np.maximum(d1 - d3, 1e-18), z)),
                     ((d6 >= 0) & (d5 <= d6), (z, z, o)), ((d3 >= 0) & (d4 <= d3), (z, o, z)), ((d1 <= 0) & (d2 <= 0), (o, z, z))):
            bar[m] = np.stack(x, 1)[m]
        q = a * bar[:, :1] + b * bar[:, 1:2] + c * bar[:, 2:]
        i = int(np.argmin(((q - p) ** 2).sum(1)))
        j = few[i]
        return q[i], self.n[j], (self.w[self.t[j]] * bar[i][:, None]).sum(0)

    def ray(self, o, d, last):
        """The distance from o along d to the surface: the last hit (the outside), or the first; None without one."""
        e1, e2 = self.b - self.a, self.c - self.a
        h = np.cross(d, e2)
        det = (e1 * h).sum(1)
        ok = np.abs(det) > 1e-14
        f = np.where(ok, 1.0 / np.where(ok, det, 1.0), 0.0)
        s = o - self.a
        u = f * (s * h).sum(1)
        q = np.cross(s, e1)
        v = f * (q @ d)
        x = f * (e2 * q).sum(1)
        x = x[ok & (u >= -1e-9) & (v >= -1e-9) & (u + v <= 1 + 1e-9) & (x > 1e-6)]
        return None if len(x) == 0 else float(x.max() if last else x.min())


def smoothstep(a, b, x):
    k = np.clip((x - a) / (b - a), 0.0, 1.0)
    return k * k * (3 - 2 * k)


# ------------------------------------------------------------------ the tee's mesh

class Cloth:
    """The tee's places (points at one place are one), its triangles, edges and open rings."""

    def __init__(self, p, t):
        self.places, inv = np.unique(np.round(p, 5), axis=0, return_inverse=True)
        self.of = inv.ravel()
        self.t = self.of[t]
        e = np.sort(np.concatenate([self.t[:, [0, 1]], self.t[:, [1, 2]], self.t[:, [2, 0]]]), 1)
        self.e, n = np.unique(e, axis=0, return_counts=True)
        links = {}
        for a, b in self.e[n == 1]:
            links.setdefault(a, []).append(b)
            links.setdefault(b, []).append(a)
        self.rings = []
        while links:
            ring = [min(links)]
            while True:
                nxt = [k for k in links.pop(ring[-1], []) if k in links]
                if not nxt:
                    break
                ring.append(nxt[0])
            self.rings.append(np.array(ring))
        self.count = np.bincount(self.e.ravel(), minlength=len(self.places)).astype(float)

    def ring(self, pick):
        """The open ring whose middle is the greatest by `pick`."""
        return max(self.rings, key=lambda r: pick(self.places[r].mean(0)))

    def mean(self, x):
        """Each place's neighbours' mean of x."""
        s = np.zeros_like(x)
        np.add.at(s, self.e[:, 0], x[self.e[:, 1]])
        np.add.at(s, self.e[:, 1], x[self.e[:, 0]])
        return s / self.count.reshape((-1,) + (1,) * (x.ndim - 1))

    def even(self, x, rounds, k=0.5, keep=None):
        for _ in range(rounds):
            y = x + (self.mean(x) - x) * k
            if keep is not None:
                y[keep] = x[keep]
            x = y
        return x

    def even_ring(self, ring, x, rounds):
        """x along a closed ring, evened out."""
        for _ in range(rounds):
            x = 0.5 * x + 0.25 * (np.roll(x, 1, 0) + np.roll(x, -1, 0))
        return x

    def normals(self, p):
        a, b, c = (p[self.t[:, k]] for k in range(3))
        n = np.cross(b - a, c - a)
        out = np.zeros_like(p)
        for u, v, w, k in ((a, b, c, 0), (b, c, a, 1), (c, a, b, 2)):
            x, y = v - u, w - u
            ang = np.arccos(np.clip((x * y).sum(1) / np.maximum(np.linalg.norm(x, axis=1) * np.linalg.norm(y, axis=1), 1e-12), -1, 1))
            np.add.at(out, self.t[:, k], n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12) * ang[:, None])
        return out / np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-12)


def shape(f):
    """(the tee's new points, normals, weights by bone) for each of its points."""
    names, joints = f.bones()
    at = dict(zip(names, joints))
    p0, t, w0 = f.mesh(TEE)
    cl = Cloth(p0, t)
    skin = Surface([f.mesh(n) for n in SKIN])
    under = Surface([f.mesh(n) for n in SKIN + [SHORTS]])
    trunk = Surface([f.mesh(n) for n in ("Body_Torso", "Body_LegsUpper", SHORTS)])
    p = cl.places.copy()
    hem, neck = cl.ring(lambda m: -m[1]), cl.ring(lambda m: m[1])
    arm = []
    for side, s in (("l", 1.0), ("r", -1.0)):
        a = at["upperarm_" + side]
        d = at["lowerarm_" + side] - a
        arm.append((cl.ring(lambda m: s * m[0]), a, d / np.linalg.norm(d)))

    # the neckline nearer the neck: the ring goes in, the cloth round it with it, less and less
    move = np.zeros_like(p)
    mid = np.array([0.0, 0.0, 0.015])
    r = p[neck] - mid
    ang = np.arctan2(r[:, 0], r[:, 2])
    k = np.where(np.cos(ang) > 0, NECK[1], NECK[2]) * np.cos(ang) ** 2 + NECK[0] * np.sin(ang) ** 2
    move[neck] = (r * np.array([1.0, 0.0, 1.0])) * (k - 1)[:, None]
    dist = np.min(np.linalg.norm(p[:, None] - p[neck][None], axis=2), 1)
    far = np.where(dist > NECK_REACH)[0]
    fixed = np.concatenate([neck, far])
    move = cl.even(move, 400, 0.9, keep=fixed)
    p = p + move

    # on the skin: SHOULDER_OFF at the shoulders, CHEST_OFF further down
    def lie(p, off, body=skin):
        out = np.empty_like(p)
        for i, x in enumerate(p):
            q, n, _ = body.near(x)
            d = x - q
            l = np.linalg.norm(d)
            d = d / l if l > 0.002 and d @ n > 0.3 * l else n
            out[i] = q + d * off[i]
        return out
    off = SHOULDER_OFF + (CHEST_OFF - SHOULDER_OFF) * (1 - smoothstep(1.33, 1.43, p[:, 1]))
    blade = smoothstep(1.2, 1.26, p[:, 1]) * (1 - smoothstep(1.40, 1.46, p[:, 1])) * smoothstep(0.06, 0.1, np.abs(p[:, 0])) * (1 - smoothstep(-0.01, 0.03, p[:, 2]))
    off = off + (BLADE_OFF - off) * blade
    back = np.linalg.norm(np.c_[np.abs(p[:, 0]), p[:, 1:]] - np.array(ARM_BACK), axis=1)
    off = off + ARM_BACK_OFF * np.exp(-(back / 0.035) ** 2)
    laid = lie(p, off)

    # the sleeves: longer, square to the arm, a little off it on the outside
    out = laid.copy()
    sleeve = np.zeros(len(p))
    for ring, a, d in arm:
        up = np.array([0.0, 1.0, 0.0]) - d * d[1]
        up /= np.linalg.norm(up)
        fwd = np.cross(d, up)
        rel = cl.places - a
        s = rel @ d
        phi = np.arctan2(rel @ fwd, rel @ up)
        rs, rp = s[ring], phi[ring]
        o = np.argsort(rp)
        end = np.interp(phi, np.r_[rp[o] - 2 * np.pi, rp[o], rp[o] + 2 * np.pi], np.tile(rs[o], 3))
        mine = (s > SLEEVE_FROM) & (np.sign(cl.places[:, 0]) == np.sign(a[0])) & (np.abs(cl.places[:, 0]) > 0.19) & (np.linalg.norm(rel - np.outer(s, d), axis=1) < 0.1)
        for i in np.where(mine)[0]:
            ns = SLEEVE_FROM + (s[i] - SLEEVE_FROM) * (SLEEVE_END - SLEEVE_FROM) / max(end[i] - SLEEVE_FROM, 0.02)
            c = a + d * ns
            v = up * np.cos(phi[i]) + fwd * np.sin(phi[i])
            h = skin.ray(c, v, False)
            if h is None or h > 0.09:
                continue
            k = smoothstep(SLEEVE_FROM, SLEEVE_END, ns)
            new = c + v * (h + CHEST_OFF + (SLEEVE_OFF - CHEST_OFF) * k)
            m = smoothstep(SLEEVE_FROM, SLEEVE_FROM + 0.03, s[i])
            out[i] = out[i] + (new - out[i]) * m
            sleeve[i] = max(sleeve[i], m)

    # the trunk: hangs from the chest and the shoulder blades to one level hem over the shorts
    axis_z = 0.01
    ring_a = np.arctan2(cl.places[hem][:, 0], cl.places[hem][:, 2] - axis_z)
    ring_y = cl.places[hem][:, 1]
    o = np.argsort(ring_a)
    ang = np.arctan2(cl.places[:, 0], cl.places[:, 2] - axis_z)
    was = np.interp(ang, np.r_[ring_a[o] - 2 * np.pi, ring_a[o], ring_a[o] + 2 * np.pi], np.tile(ring_y[o], 3))

    def radius(a, y):
        h = trunk.ray(np.array([0.0, y, axis_z]), np.array([np.sin(a), 0.0, np.cos(a)]), True)
        return 0.15 if h is None else h
    steps = np.linspace(-np.pi, np.pi, 73)
    top = np.array([radius(x, CHEST_Y - 0.02) for x in steps]) + CHEST_OFF
    low = np.array([max(radius(x, y) for y in np.linspace(HEM_Y[1], HEM_Y[1] + 0.05, 4)) for x in steps]) + HEM_OFF
    for _ in range(3):
        top[:-1] = 0.5 * top[:-1] + 0.25 * (np.roll(top[:-1], 1) + np.roll(top[:-1], -1))
        low[:-1] = np.maximum(low[:-1], 0.5 * low[:-1] + 0.25 * (np.roll(low[:-1], 1) + np.roll(low[:-1], -1)))
    top[-1], low[-1] = top[0], low[0]
    hang = np.where((cl.places[:, 1] < CHEST_Y) & (sleeve < 0.5) & (np.abs(cl.places[:, 0]) < 0.24))[0]
    for i in hang:
        hy = HEM_Y[1] + (HEM_Y[0] - HEM_Y[1]) * (0.5 + 0.5 * np.cos(ang[i]))
        y = CHEST_Y - (CHEST_Y - cl.places[i, 1]) * (CHEST_Y - hy) / (CHEST_Y - was[i])
        k = np.clip((CHEST_Y - y) / (CHEST_Y - hy), 0.0, 1.0)
        line = np.interp(ang[i], steps, top) * (1 - k) + np.interp(ang[i], steps, low) * k
        b = radius(ang[i], max(y, HEM_Y[1])) + CHEST_OFF + (HEM_OFF - CHEST_OFF) * k
        rr = max(b, b + (line - b) * (HANG + (1 - HANG) * smoothstep(0.75, 1.0, k)))
        new = np.array([np.sin(ang[i]) * rr, y, axis_z + np.cos(ang[i]) * rr])
        m = smoothstep(0.0, 0.05, CHEST_Y - cl.places[i, 1])
        out[i] = out[i] + (new - out[i]) * m

    # evened out, never nearer the body than it should be
    ends = np.concatenate(cl.rings)
    for _ in range(6):
        out = cl.even(out, 1, 0.5, keep=ends)
        for i in range(len(out)):
            q, n, _ = under.near(out[i])
            d = (out[i] - q) @ n
            if d < off[i]:
                out[i] += n * (off[i] - d)
    y = out[hem][:, 1]
    out[hem] = np.c_[cl.even_ring(hem, out[hem], 4)[:, 0], y, cl.even_ring(hem, out[hem], 4)[:, 2]]
    out[neck] = cl.even_ring(neck, out[neck], 2)

    # the bones of what lies under each place
    w = np.stack([under.near(x)[2] for x in out])
    # (evened out where it hangs and under the arms; on the shoulders, the chest and the back it goes with the skin)
    x, y = np.abs(out[:, 0]), out[:, 1]
    k = np.maximum(1 - smoothstep(1.12, 1.24, y), smoothstep(0.15, 0.185, x) * (1 - smoothstep(PIT_Y[0], PIT_Y[1], y)))[:, None]
    w = w + (cl.even(w, 4, 0.5) - w) * k
    least = np.sort(w, 1)[:, -4][:, None]
    w = np.where(w >= least, w, 0.0)
    w = np.where(w < 0.01, 0.0, w)
    w /= w.sum(1, keepdims=True)
    return cl, out, cl.normals(out), w


def level(f):
    """How uneven the tee's hem is (m), for telling stage B's tee from this one."""
    p, t, _ = f.mesh(TEE)
    cl = Cloth(p, t)
    hem = cl.places[cl.ring(lambda m: -m[1])]
    k = 0.5 + 0.5 * np.cos(np.arctan2(hem[:, 0], hem[:, 2] - 0.01))
    return float(np.abs(hem[:, 1] - (HEM_Y[1] + (HEM_Y[0] - HEM_Y[1]) * k)).max())


def main(args):
    check = "--check" in args
    files = [a for a in args if a != "--check"] or [GLB]
    bad = 0
    for path in files:
        f = File(path)
        off = level(f)
        if off < 0.002:
            print("%s: the tee hangs, its hem within %.1f mm of its line" % (path, off * 1000))
            continue
        if check:
            print("%s: the tee's hem is up to %.1f mm off its line" % (path, off * 1000))
            bad = 1
            continue
        cl, p, n, w = shape(f)
        at = f.prim(TEE)["attributes"]
        order = np.argsort(-w, axis=1, kind="stable")[:, :4]
        rows = np.take_along_axis(w, order, 1)
        order = np.where(rows > 0, order, 0)
        if f.js["accessors"][at["WEIGHTS_0"]]["componentType"] != 5126:
            raise SystemExit("weights are not floats")
        f.put(at["NORMAL"], n[cl.of])
        f.put(at["JOINTS_0"], order[cl.of])
        f.put(at["WEIGHTS_0"], rows[cl.of])
        f.put(at["POSITION"], p[cl.of])
        open(path, "wb").write(f.data)
        print("%s: the tee's %d points in their new places (the hem was up to %.1f mm off its line)" % (path, len(cl.of), off * 1000))
    return bad


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
