"""COACH SHED: the small geometry kit all its models are made with (plain Python and numpy, no Blender).

Space: the game's own (x to the right along the hall, y up, z to the south), metres, a front face is counter-clockwise:
the same as glTF, so a model is written as it is built. Every face has its own corners with a normal, a place in the
atlas and a colour. The atlas (make_textures.py) is nearly neutral; the colour of a thing is its corner colour, so that
the whole hall needs one material. build.py bakes the soft shade into the same colours (bake_shade.py).
"""
import json
import math
import os
import random
import struct

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.environ.get("SHED_OUT", os.path.normpath(os.path.join(
    HERE, "..", "..", "..", "Unity", "Assets", "WolfArena", "Resources", "Art", "map", "coach_shed")))

ATLAS = 1024
# The atlas' bands, each as wide as the picture and tiling along it:
# name -> first row, rows, metres from its top to its bottom, metres along the whole picture.
BANDS = {
    "paint": (0, 192, 1.0, 4.0),        # painted sheet metal, neutral
    "plaster": (192, 144, 1.5, 8.0),    # lime-washed wall, neutral
    "planks": (336, 160, 0.8, 4.0),     # four boards
    "timber": (496, 64, 0.25, 3.0),     # rough sleeper, long side
    "endgrain": (560, 64, 0.25, 4.0),   # sixteen sawn ends side by side
    "steel": (624, 96, 0.5, 2.0),       # bare or greasy steel, neutral
    "rust": (720, 32, 0.25, 2.0),
    "tin": (752, 64, 4.0, 4.0),         # sixteen ribs, the same from top to bottom
    "concrete": (816, 48, 0.4, 4.0),    # plinths and ramp edges, neutral
    "kerb": (864, 48, 0.36, 4.0),       # the platform's edge from above: a row of round studs
    "edge": (912, 16, 0.03, 1.5),       # the worn edge of a painted thing
    "jute": (928, 32, 0.2, 1.0),
    "glass": (960, 48, 1.0, 4.0),       # a row of eight dusty panes
    "flat": (1008, 16, 1.0, 4.0),       # plain white: the corner colour alone
}
WHOLE = ("tin", "endgrain", "kerb", "edge", "flat", "glass")      # bands that are always shown from top to bottom
PAD = 3.0       # rows kept free at a band's borders (the neighbour shows through in the small copies of the picture)

MATERIALS = ["Shed", "ShedFloor", "ShedGlow", "ShedMarks"]
SHED, FLOOR, GLOW, MARKS = range(4)
FLOOR_TILE = 4.0        # metres the floor's own concrete picture covers

# The marks sheet (make_textures.py): name -> x, y, width, height in pixels of its 1024.
MARK_CELLS = {
    "one": (0, 0, 256, 384), "two": (256, 0, 256, 384),
    "puddle_a": (512, 0, 256, 192), "puddle_b": (768, 0, 256, 192),
    "shade": (512, 192, 128, 128), "glowspot": (640, 192, 128, 128), "oil": (768, 192, 128, 128), "stud": (896, 192, 64, 64),
    "ring": (960, 192, 64, 64), "arrow": (896, 256, 128, 64),
    "chalk_a": (512, 320, 128, 64), "chalk_b": (640, 320, 128, 64), "chalk_c": (768, 320, 128, 64), "chalk_d": (896, 320, 128, 64),
    "tide": (0, 576, 1024, 128), "rust": (0, 704, 1024, 64), "leak": (0, 768, 1024, 128),
    "panel": (0, 896, 1024, 128),       # the face of the lower walls, PANEL metres of it, as high as PANEL_TOP
}
PANEL, PANEL_TOP = 8.0, 2.17
GLYPHS = "ABCDEFGHIKLMNOPRSTUVWY0123456789"      # two rows of sixteen, 64 x 96 pixels each
GLYPH_ROW = 384


def rgb(h):
    """'8F8069' -> its three values, 0..1 (as written: sRGB)."""
    if not isinstance(h, str):
        return np.asarray(h, float)
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)])


def mix(a, b, t):
    return rgb(a) * (1.0 - t) + rgb(b) * t


# The game's palette, a harbour town on a sunny day: light, clean and clear, and nothing large is green or teal.
CREAM = rgb("EBE4D2")
CREAM_DK = rgb("CBC0A9")
HARBOUR = rgb("3F74AC")
PALE_BLUE = rgb("86AECD")
SLATE = rgb("A6B4C0")
BRICK = rgb("C55A43")
BRICK_DK = rgb("96432F")
BLUE = rgb("4C84B8")
BLUE_DK = rgb("3A648E")
CLAY = rgb("B5A488")
STEEL = rgb("88939C")
STEEL_DK = rgb("56606A")
IRON = rgb("5A5D62")
LIGHT = rgb("F2EDE0")
WHITE = np.ones(3)
# this hall's own face, a warm morning: apricot walls under warm white, pale blue steel, a brick red coach and a cobalt one, signs in the
# game's ink, paper and marigold
WALL_LOW = rgb("DDA27E")
WALL_HIGH = rgb("F0E7D3")
COBALT = rgb("3D72B0")
COBALT_DK = rgb("2C5688")
INK = rgb("0E2329")
PAPER = rgb("F3EBD8")
MARIGOLD = rgb("F0A21C")

# face letter -> axis, sign, right, up (right x up = the face's normal)
FACES = {
    "X": (0, 1, (0, 0, -1), (0, 1, 0)), "x": (0, -1, (0, 0, 1), (0, 1, 0)),
    "Y": (1, 1, (1, 0, 0), (0, 0, -1)), "y": (1, -1, (1, 0, 0), (0, 0, 1)),
    "Z": (2, 1, (1, 0, 0), (0, 1, 0)), "z": (2, -1, (-1, 0, 0), (0, 1, 0)),
}


def unit(v):
    v = np.asarray(v, float)
    n = np.linalg.norm(v)
    return v / n if n > 1e-12 else v


def side(letter):
    """The frame of a face: x along it, y up, z out of it."""
    _, _, right, up = FACES[letter]
    return np.stack([np.array(right, float), np.array(up, float), np.cross(right, up).astype(float)], 1)


def rot(axis, degrees):
    """Rotation about an axis ('x', 'y', 'z' or a vector), counter-clockwise as seen from its tip."""
    a = {"x": (1, 0, 0), "y": (0, 1, 0), "z": (0, 0, 1)}.get(axis, axis) if isinstance(axis, str) else axis
    a = unit(a)
    t = math.radians(degrees)
    K = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
    return np.eye(3) + math.sin(t) * K + (1 - math.cos(t)) * K @ K


class Mesh:
    """Triangles with their own corners. low: the simple version for the LOW level (no worn edges, fewer sides)."""

    def __init__(self, name, low=False, seed=1):
        self.name, self.low = name, low
        self.rng = random.Random(seed)
        self.P, self.N, self.T, self.C, self.F, self.G = [], [], [], [], [], []
        self.count = 0
        self.mat = SHED
        self.frames = [(np.eye(3), np.zeros(3))]
        self.noshade = False            # corners added while this is set keep their colour when the shade is baked
        self.S = []

    # ---- the frame parts are built in (nested)
    def push(self, at=(0, 0, 0), R=None):
        r0, t0 = self.frames[-1]
        self.frames.append((r0 @ (np.eye(3) if R is None else R), t0 + r0 @ np.asarray(at, float)))
        return self

    def pop(self):
        self.frames.pop()

    # ---- raw
    def add(self, P, N, T, C, F, mat=None):
        P, N, T, F = np.asarray(P, float), np.asarray(N, float), np.asarray(T, float), np.asarray(F, int)
        C = np.asarray(C, float)
        if C.ndim == 1:
            C = np.tile(C, (len(P), 1))
        if C.shape[1] == 3:
            C = np.hstack([C, np.ones((len(C), 1))])
        r, t = self.frames[-1]
        self.P.append(P @ r.T + t)
        self.N.append(N @ r.T)
        self.T.append(T)
        self.C.append(C)
        self.F.append(F + self.count)
        self.G.append(np.full(len(F), self.mat if mat is None else mat))
        self.S.append(np.full(len(P), 0.0 if self.noshade else 1.0))
        self.count += len(P)

    def arrays(self):
        if not self.P:
            z = np.zeros((0, 3))
            return z, z, np.zeros((0, 2)), np.zeros((0, 4)), np.zeros((0, 3), int), np.zeros(0, int), np.zeros(0)
        return (np.vstack(self.P), np.vstack(self.N), np.vstack(self.T), np.vstack(self.C), np.vstack(self.F),
                np.concatenate(self.G), np.concatenate(self.S))

    def tris(self):
        return sum(len(f) for f in self.F)

    def vary(self, tint, amount=0.04):
        """The tint a little lighter or darker, so that two boards or doors are never quite the same."""
        return np.clip(rgb(tint) * (1.0 + self.rng.uniform(-amount, amount)), 0, 1)

    # ---- a place in the atlas
    @staticmethod
    def uv(band, u_m, down_m):
        """u_m metres along the band, down_m metres below its top edge."""
        y0, h, mv, mu = BANDS[band]
        return u_m / mu, (y0 + PAD + np.clip(down_m / mv, 0, 1) * (h - 2 * PAD)) / ATLAS

    # ---- flat sheets
    def sheet(self, o, right, up, us, vs, tint=WHITE, band="paint", u0=None, fit=False, keep=None, cell=0.0, paint=None, part=None):
        """A flat sheet: o its lower left corner, us and vs the lines (metres) along right and up. keep(u, v) leaves a
        field out (a door, a window); paint(u, v) gives a field its (tint, band). fit: the band's height is stretched
        over the whole sheet (else the band repeats, every second time upside down); part: only so much of the band is
        shown (metres below its top, metres). cell: more lines, at most so far apart (for the soft shade)."""
        o, right, up = np.asarray(o, float), unit(right), unit(up)
        n = np.cross(right, up)
        if u0 is None:
            u0 = self.rng.uniform(0, 4)
        if band == "endgrain":                   # a sawn end is never cut in two
            u0 = 0.25 * round(u0 / 0.25)
        mv = BANDS[band][2]
        us, vs = list(us), list(vs)
        if self.mat == FLOOR:
            fit = True
        if not fit:
            k, end = math.ceil((vs[0] + 1e-6) / mv), vs[-1]
            while k * mv < end - 1e-6:
                if min(abs(k * mv - v) for v in vs) > 1e-4:
                    vs.append(k * mv)
                k += 1
            vs.sort()
        if cell:
            us, vs = _split(us, cell), _split(vs, cell)
        P, T, C, F = [], [], [], []
        for i in range(len(us) - 1):
            for j in range(len(vs) - 1):
                a, b, c, d = us[i], us[i + 1], vs[j], vs[j + 1]
                mu, mvm = (a + b) / 2, (c + d) / 2
                if keep and not keep(mu, mvm):
                    continue
                t, bd = (tint, band) if paint is None else paint(mu, mvm)
                k = len(P)
                for (u, v) in ((a, c), (b, c), (b, d), (a, d)):
                    P.append(o + right * u + up * v)
                    if self.mat == FLOOR:
                        p = P[-1]
                        T.append(_floor_uv(p, n))
                    else:
                        T.append(self.uv(bd, u + u0, part[0] + part[1] * (vs[-1] - v) / (vs[-1] - vs[0]) if part else
                                         _down(v, c, d, BANDS[bd][2], (vs[0], vs[-1]) if fit else None)))
                    C.append(rgb(t))
                F += [(k, k + 1, k + 2), (k, k + 2, k + 3)]
        if P:
            self.add(P, np.tile(n, (len(P), 1)), T, C, F)

    def quad(self, a, b, c, d, tint=WHITE, band="paint", u0=None, n=None, span=None):
        """One field a (lower left), b (lower right), c, d. span: metres of the band it shows downwards."""
        a, b, c, d = (np.asarray(p, float) for p in (a, b, c, d))
        n = unit(np.cross(b - a, d - a)) if n is None else n
        if u0 is None:
            u0 = self.rng.uniform(0, 4)
        w, h = np.linalg.norm(b - a), np.linalg.norm(d - a)
        mv = BANDS[band][2]
        s = min(h, mv) if span is None else span
        top = self.rng.uniform(0, mv - s) if s < mv else 0.0
        T = [self.uv(band, u0, top + s), self.uv(band, u0 + w, top + s), self.uv(band, u0 + w, top), self.uv(band, u0, top)]
        self.add([a, b, c, d], np.tile(n, (4, 1)), T, rgb(tint), [(0, 1, 2), (0, 2, 3)])

    # ---- boxes with worn edges
    def box(self, c, s, ch=0.02, tint=WHITE, band="paint", skip="", R=None, cell=0.0, tints=None, bands=None, edge=None,
            turn="", fit=True, u0=None, wear=0.22):
        """A box: centre, size; ch the width of its worn edges (0: sharp; the low version has none); skip: letters of
        faces nobody sees (x X y Y z Z: capital = the far side); turn: faces whose band runs upwards instead of along."""
        c, half = np.asarray(c, float), np.asarray(s, float) / 2
        if R is not None:
            self.push(c, R)
            c = np.zeros(3)
        if self.low or ch < 0.0095:         # a narrower worn edge is less than a pixel on a phone
            ch = 0.0
        ch = min(ch, 0.45 * 2 * half.min())
        has = {k: k not in skip for k in FACES}
        letter = {(0, 1): "X", (0, -1): "x", (1, 1): "Y", (1, -1): "y", (2, 1): "Z", (2, -1): "z"}
        u0 = self.rng.uniform(0, 4) if u0 is None else u0

        def corner(axis, sg):
            p = c + half * sg
            for k in range(3):
                if k != axis and has[letter[(k, sg[k])]]:
                    p[k] -= sg[k] * ch
            return p

        for name, (axis, sign, right, up) in FACES.items():
            if not has[name]:
                continue
            right, up = np.array(right, float), np.array(up, float)
            t = (tints or {}).get(name, tint)
            b = (bands or {}).get(name, band)
            n = np.zeros(3)
            n[axis] = sign
            sg = lambda a, e: np.array(n * 1 + right * a + up * e)        # noqa: E731
            q = [corner(axis, sg(-1, -1)), corner(axis, sg(1, -1)), corner(axis, sg(1, 1)), corner(axis, sg(-1, 1))]
            w, h = np.linalg.norm(q[1] - q[0]), np.linalg.norm(q[3] - q[0])
            if name in turn or (h > 3.0 * w and h > 1.45 * BANDS[b][2] and b != "tin"):      # a beam: the band runs along it
                q = q[1:] + q[:1]
            w, h = np.linalg.norm(q[1] - q[0]), np.linalg.norm(q[3] - q[0])
            if w < 1e-5 or h < 1e-5:
                continue
            e, f = (q[1] - q[0]) / w, (q[3] - q[0]) / h
            mv = BANDS[b][2]
            tall = h > 1.45 * mv and b != "tin"
            if h < 0.7 * mv and b not in WHOLE:
                step = 0.2 if b == "planks" and h < 0.19 else mv            # (inside one board)
                top = self.rng.randrange(int(round(mv / step))) * step + (step - h) * (0.5 if step < mv else self.rng.random())
                self.sheet(q[0], e, f, [0, w], [0, h], tint=t, band=b, u0=u0 + self.rng.uniform(0, 1), fit=True, cell=cell, part=(top, h))
                continue
            self.sheet(q[0], e, f, [0, w], [0, h] if not tall else list(np.linspace(0, h, max(2, round(h / mv)) + 1)),
                       tint=t, band=b, u0=u0 + self.rng.uniform(0, 1), fit=not tall, cell=cell) if fit and not tall else \
                self._rows(q[0], e, f, w, h, t, b, u0, cell)
        if ch > 0:
            tone = lambda nm: mix((tints or {}).get(nm, tint), LIGHT, wear) if edge is None else rgb(edge)   # noqa: E731
            for a in range(3):
                for b in range(a + 1, 3):
                    k = 3 - a - b
                    for sa in (-1, 1):
                        for sb in (-1, 1):
                            na, nb = letter[(a, sa)], letter[(b, sb)]
                            if not (has[na] and has[nb]):
                                continue
                            pts, ns = [], []
                            for (ax, sk) in ((a, -1), (a, 1), (b, 1), (b, -1)):
                                sg = np.zeros(3)
                                sg[a], sg[b], sg[k] = sa, sb, sk
                                pts.append(corner(ax, sg))
                                nn = np.zeros(3)
                                nn[ax] = sa if ax == a else sb
                                ns.append(nn)
                            ln = np.linalg.norm(pts[1] - pts[0])
                            u = u0 + self.rng.uniform(0, 1.5)
                            T = [self.uv("edge", u, 0), self.uv("edge", u + ln, 0), self.uv("edge", u + ln, 0.03), self.uv("edge", u, 0.03)]
                            col = [tone(na), tone(na), tone(nb), tone(nb)]
                            self._oriented(pts, ns, T, col)
            for sx in (-1, 1):
                for sy in (-1, 1):
                    for sz in (-1, 1):
                        sg = np.array([sx, sy, sz], float)
                        nm = [letter[(k, int(sg[k]))] for k in range(3)]
                        if not all(has[m] for m in nm):
                            continue
                        ns = [np.eye(3)[k] * sg[k] for k in range(3)]
                        u = self.rng.uniform(0, 1.5)
                        T = [self.uv("edge", u, 0), self.uv("edge", u + ch, 0), self.uv("edge", u, 0.03)]
                        self._oriented([corner(k, sg) for k in range(3)], ns, T, [tone(m) for m in nm])
        if R is not None:
            self.pop()

    def _rows(self, o, e, f, w, h, t, b, u0, cell):
        mv = BANDS[b][2]
        n = max(1, round(h / mv))
        for i in range(n):
            a, d = h * i / n, h * (i + 1) / n
            self.sheet(o + f * a, e, f, [0, w], [0, d - a], tint=t, band=b, u0=u0 + 0.37 * i, fit=True, cell=cell)

    def _oriented(self, pts, ns, T, col):
        nrm = np.cross(pts[1] - pts[0], pts[2] - pts[0])
        if np.dot(nrm, np.sum(ns, axis=0)) < 0:
            pts, ns, T, col = pts[::-1], ns[::-1], T[::-1], col[::-1]
        self.add(pts, ns, T, col, [(0, 1, 2), (0, 2, 3)] if len(pts) == 4 else [(0, 1, 2)])

    def ring(self, x0, x1, y0, y1, w, z0, z1, tint=WHITE, band="steel", ch=0.0, wear=0.35, u0=None, open_foot=False):
        """A flat frame round an opening in the plane x, y: outer edge x0..x1, y0..y1, w wide, standing out from z0 to
        z1, its corners mitred. open_foot: a door frame, without the lower bar."""
        ch = 0.0 if self.low else ch
        out = lambda i, z: [(x0 + i, y0 + (0 if open_foot else i), z), (x1 - i, y0 + (0 if open_foot else i), z),        # noqa: E731
                            (x1 - i, y1 - i, z), (x0 + i, y1 - i, z)]
        steps = [(0, z0), (0, z1 - ch)] + ([(ch, z1)] if ch else []) + [(w - ch, z1)] + ([(w, z1 - ch)] if ch else []) + [(w, z0)]
        if ch == 0:
            steps = [(0, z0), (0, z1), (w, z1), (w, z0)]
        u = self.rng.uniform(0, 4) if u0 is None else u0
        for (i0, a), (i1, b) in zip(steps, steps[1:]):
            slope = i0 != i1 and a != b
            p, q = out(i0, a), out(i1, b)
            for k in ((1, 2, 3) if open_foot else range(4)):
                j = (k + 1) % 4
                self.quad(p[k], p[j], q[j], q[k], mix(tint, LIGHT, wear) if slope else tint, "edge" if slope else band, u0=u + k)

    # ---- round things
    def lathe(self, o, axis, prof, n=14, tints=WHITE, bands="steel", smooth=40.0, a0=0.0, arc=360.0):
        """prof: (radius, height along axis) points, from the lower middle outwards, up and back in (the faces look
        away from the middle). tints / bands: one, or one for each ring. In the low version a third fewer sides."""
        o, w = np.asarray(o, float), unit(axis)
        h = np.array([0, 1, 0]) if abs(w[1]) < 0.9 else np.array([1, 0, 0])
        u = unit(np.cross(h, w))
        v = np.cross(w, u)
        if self.low:
            n = max(6, int(round(n * 0.62)))
        m = len(prof) - 1
        tints = tints if isinstance(tints, list) else [tints] * m
        bands = bands if isinstance(bands, list) else [bands] * m
        seg = []
        for i in range(m):
            dr, dh = prof[i + 1][0] - prof[i][0], prof[i + 1][1] - prof[i][1]
            seg.append(unit((dh, -dr)))                  # (radial, along)
        th = np.radians(a0 + arc * np.arange(n + 1) / n)
        cs, sn = np.cos(th), np.sin(th)
        run = 0.0
        u0 = self.rng.uniform(0, 2)
        lim = math.cos(math.radians(smooth))
        for i in range(m):
            (r0, h0), (r1, h1) = prof[i], prof[i + 1]
            ln = math.hypot(r1 - r0, h1 - h0)
            if ln < 1e-6:
                continue
            n0 = unit(seg[i] + seg[i - 1]) if i > 0 and np.dot(seg[i], seg[i - 1]) > lim else seg[i]
            n1 = unit(seg[i] + seg[i + 1]) if i < m - 1 and np.dot(seg[i], seg[i + 1]) > lim else seg[i]
            P, N, T, F = [], [], [], []
            mv = BANDS[bands[i]][2]
            rr = max(r0, r1)
            for (r, hh, nn, down) in ((r0, h0, n0, min(ln, mv)), (r1, h1, n1, 0.0)):
                for j in range(n + 1):
                    rad = u * cs[j] + v * sn[j]
                    P.append(o + rad * r + w * hh)
                    N.append(unit(rad * nn[0] + w * nn[1]))
                    T.append(self.uv(bands[i], u0 + math.radians(arc) * rr * j / n, down))
            k = n + 1
            for j in range(n):
                if r0 > 1e-6:
                    F.append((j, j + 1, k + j + 1) if r1 > 1e-6 else (j, j + 1, k + j))
                if r1 > 1e-6:
                    F.append((j, k + j + 1, k + j))
            self.add(P, N, T, rgb(tints[i]), F)
            run += ln

    def cyl(self, p0, p1, r, n=10, tint=WHITE, band="steel", caps="01", r1=None, ch=0.0, cap=None, cap_band=None):
        """A round bar from p0 to p1; caps: which ends are closed; ch: a small worn ring at the ends."""
        p0, p1 = np.asarray(p0, float), np.asarray(p1, float)
        ln = np.linalg.norm(p1 - p0)
        r1 = r if r1 is None else r1
        ch = 0.0 if self.low else ch
        prof, tt, bb = [], [], []
        ct, cb = tint if cap is None else cap, band if cap_band is None else cap_band
        if "0" in caps:
            prof.append((0.0, 0.0))
            tt.append(ct)
            bb.append(cb)
        if ch:
            prof += [(r - ch, 0.0), (r, ch)]
            tt.append(mix(tint, LIGHT, 0.2))
            bb.append("edge")
        else:
            prof.append((r, 0.0))
        tt.append(tint)
        bb.append(band)
        if ch:
            prof += [(r1, ln - ch), (r1 - ch, ln)]
            tt.append(mix(tint, LIGHT, 0.2))
            bb.append("edge")
        else:
            prof.append((r1, ln))
        if "1" in caps:
            prof.append((0.0, ln))
            tt.append(ct)
            bb.append(cb)
        self.lathe(p0, p1 - p0, prof, n, tt, bb)

    def pipe(self, pts, r, n=8, tint=WHITE, band="steel", closed_ends=True):
        """A round pipe along points (a cable, a hand rail, a hose)."""
        pts = [np.asarray(p, float) for p in pts]
        if self.low:
            n = max(4, int(n * 0.6))
        d = [unit(pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]) for i in range(len(pts))]
        ref = np.array([0, 1, 0]) if abs(d[0][1]) < 0.9 else np.array([1, 0, 0])
        P, N, T, F = [], [], [], []
        run, u0 = 0.0, self.rng.uniform(0, 2)
        mv = BANDS[band][2]
        for i, p in enumerate(pts):
            u = unit(np.cross(ref, d[i]))
            v = np.cross(d[i], u)
            ref = np.cross(d[i], u) if abs(np.dot(ref, d[i])) > 0.95 else ref
            run += np.linalg.norm(p - pts[i - 1]) if i else 0.0
            for j in range(n + 1):
                a = 2 * math.pi * j / n
                q = u * math.cos(a) + v * math.sin(a)
                P.append(p + q * r)
                N.append(q)
                T.append(self.uv(band, u0 + run, min(mv, 2 * math.pi * r) * j / n))
        k = n + 1
        for i in range(len(pts) - 1):
            for j in range(n):
                a, b = i * k + j, (i + 1) * k + j
                F += [(a, a + 1, b + 1), (a, b + 1, b)]
        self.add(P, N, T, rgb(tint), F)
        if closed_ends:
            for (i, s) in ((0, -1), (len(pts) - 1, 1)):
                ring = [P[i * k + j] for j in range(n)]
                if s < 0:
                    ring = ring[::-1]
                self.fan(ring, tint, band)

    def loft(self, rings, tint=WHITE, band="paint", closed=True, hard=(), u_scale=1.0, span=None, tints=None):
        """A skin over rings of points (each ring counter-clockwise as seen from the tip of the way the rings go, the
        outside looks away from their middle), smooth, except across the rings named in hard."""
        R = np.asarray(rings, float)
        k, n = R.shape[:2]
        idx = np.arange(n + 1) % n if closed else np.arange(n)
        R = R[:, idx]
        m = R.shape[1]
        L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(R.mean(0), axis=0), axis=1))]) * u_scale
        D = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(R, axis=0), axis=2).mean(1))])
        fn = np.zeros((k - 1, m - 1, 3))
        for i in range(k - 1):
            a = np.cross(R[i, 1:] - R[i, :-1], R[i + 1, :-1] - R[i, :-1])
            b = np.cross(R[i + 1, 1:] - R[i, 1:], R[i + 1, 1:] - R[i + 1, :-1])
            fn[i] = a - b * 0 + np.cross(R[i + 1, :-1] - R[i + 1, 1:], R[i, 1:] - R[i + 1, 1:])
        fn /= np.maximum(np.linalg.norm(fn, axis=2, keepdims=True), 1e-12)
        mv = BANDS[band][2]
        total = D[-1] if span is None else span
        u0 = self.rng.uniform(0, 4)
        for i in range(k - 1):
            P, N, T, C = [], [], [], []
            for e in (0, 1):
                r = i + e
                rows = [i] if (r in hard or r in (0, k - 1)) else [r - 1, r]
                g = fn[[q for q in rows if 0 <= q < k - 1]].sum(0)
                left = np.vstack([g[-1:] if closed else g[:1], g])
                right = np.vstack([g, g[:1] if closed else g[-1:]])
                nn = left + right
                nn /= np.maximum(np.linalg.norm(nn, axis=1, keepdims=True), 1e-12)
                P.append(R[r])
                N.append(nn)
                T += [self.uv(band, u0 + x, mv * (1 - D[r] / max(total, 1e-9))) for x in L]
                C.append(np.tile(rgb(tints[r]) if tints else rgb(tint), (m, 1)))
            F = []
            for j in range(m - 1):
                F += [(j, j + 1, m + j + 1), (j, m + j + 1, m + j)]
            self.add(np.vstack(P), np.vstack(N), T, np.vstack(C), F)

    # ---- polygons
    def fan(self, ring, tint=WHITE, band="steel", n=None, scale=1.0):
        """A flat convex polygon (counter-clockwise from its front)."""
        ring = np.asarray(ring, float)
        n = unit(np.cross(ring[1] - ring[0], ring[2] - ring[0])) if n is None else np.asarray(n, float)
        e = unit(ring[1] - ring[0])
        f = np.cross(n, e)
        q = np.stack([(ring - ring[0]) @ e, (ring - ring[0]) @ f], 1)
        q -= q.min(0)
        mv = BANDS[band][2]
        k = min(1.0, mv / max(q[:, 1].max(), 1e-6)) * scale
        u0 = self.rng.uniform(0, 4)
        T = [self.uv(band, u0 + a, mv - b * k) for a, b in q]
        self.add(ring, np.tile(n, (len(ring), 1)), T, rgb(tint), [(0, i, i + 1) for i in range(1, len(ring) - 1)])

    def prism(self, prof, o, ex, ey, depth, tint=WHITE, band="paint", caps="01", smooth=30.0, side=None, side_band=None, cap_tint=None,
              cap_band=None, cell=0.0, skip_side=()):
        """A polygon (points in the plane ex, ey, counter-clockwise as seen from the tip of ex x ey) drawn out along
        ex x ey by depth. caps: 0 = the back end, 1 = the front end."""
        o, ex, ey = np.asarray(o, float), unit(ex), unit(ey)
        ez = np.cross(ex, ey)
        pts = [o + ex * a + ey * b for a, b in prof]
        m = len(prof)
        seg = []
        for i in range(m):
            a, b = prof[i], prof[(i + 1) % m]
            d = unit((b[0] - a[0], b[1] - a[1]))
            seg.append(ex * d[1] - ey * d[0])
        lim = math.cos(math.radians(smooth))
        run = self.rng.uniform(0, 4)
        steps = np.linspace(0, depth, max(1, int(math.ceil(depth / cell))) + 1 if cell else 2)
        for i in range(m):
            j = (i + 1) % m
            ln = np.linalg.norm(pts[j] - pts[i])
            if i in skip_side or ln < 1e-6:
                continue
            n0 = unit(seg[i] + seg[i - 1]) if np.dot(seg[i], seg[i - 1]) > lim else seg[i]
            n1 = unit(seg[i] + seg[j]) if np.dot(seg[i], seg[j]) > lim else seg[i]
            st, sb = (side[i] if isinstance(side, (list, dict)) else side) if side is not None else tint, side_band or band
            mv = BANDS[sb][2]
            P, N, T, F = [], [], [], []
            for k, z in enumerate(steps):
                P += [pts[i] + ez * z, pts[j] + ez * z]
                N += [n0, n1]
                T += [self.uv(sb, run + z, 0.0), self.uv(sb, run + z, min(ln, mv))]
                if k:
                    a = 2 * (k - 1)
                    F += [(a, a + 1, a + 3), (a, a + 3, a + 2)]
            self.add(P, N, T, rgb(st), F)
        tr = triangulate(prof)
        lo, hi = np.min(prof, 0), np.max(prof, 0)
        cb = cap_band or band
        mv = BANDS[cb][2]
        k = min(1.0, mv / max(hi[1] - lo[1], 1e-6))
        for (end, z, s) in (("0", 0.0, -1), ("1", depth, 1)):
            if end in caps:
                T = [self.uv(cb, run + s * a, mv - (b - lo[1]) * k) for a, b in prof]
                self.add([p + ez * z for p in pts], np.tile(ez * s, (m, 1)), T, rgb(tint if cap_tint is None else cap_tint),
                         [t if s > 0 else t[::-1] for t in tr])

    # ---- marks: thin painted things, a little off the surface (their own sheet, blended)
    def mark(self, cell, at, right, up, w, h, tint=WHITE, alpha=1.0, off=0.006, tile=None, flip=False, crop=None):
        """A painted mark: its middle, right and up along the surface. tile: metres after which a strip repeats."""
        x, y, cw, chh = MARK_CELLS[cell] if isinstance(cell, str) else cell
        at, right, up = np.asarray(at, float), unit(right), unit(up)
        n = np.cross(right, up)
        at = at + n * off
        a, b = right * (w / 2), up * (h / 2)
        e = 1.0
        if tile:
            u0 = self.rng.uniform(0, 1)
            us = (u0, u0 + w / tile)
        else:
            us = ((x + e) / 1024, (x + cw - e) / 1024)
        if flip:
            us = us[::-1]
        t0, t1 = (0.0, 1.0) if crop is None else crop
        v0, v1 = (y + e + t0 * (chh - 2 * e)) / 1024, (y + e + t1 * (chh - 2 * e)) / 1024
        T = [(us[0], v1), (us[1], v1), (us[1], v0), (us[0], v0)]
        old, self.noshade = self.noshade, True
        self.add([at - a - b, at + a - b, at + a + b, at - a + b], np.tile(n, (4, 1)), T, list(rgb(tint)) + [alpha],
                 [(0, 1, 2), (0, 2, 3)], MARKS)
        self.noshade = old

    def text(self, s, at, right, up, h, tint=WHITE, alpha=1.0, off=0.006, gap=0.06, jitter=0.0):
        """Painted letters, h metres high, their row's middle at `at`."""
        right, up = unit(right), unit(up)
        w = h * 64 / 96
        step = w * (0.86 + gap)
        x = -step * (len(s) - 1) / 2
        for ch in s:
            if ch != " ":
                i = GLYPHS.index(ch)
                cell = ((i % 16) * 64, GLYPH_ROW + (i // 16) * 96, 64, 96)
                dy = self.rng.uniform(-jitter, jitter) * h
                self.mark(cell, np.asarray(at, float) + right * x + up * dy, right, up, w, h, tint, alpha, off)
            x += step


def _split(xs, cell):
    out = [xs[0]]
    for a, b in zip(xs, xs[1:]):
        k = max(1, int(math.ceil((b - a) / cell - 1e-6)))
        out += [a + (b - a) * i / k for i in range(1, k + 1)]
    return out


def _down(v, c, d, mv, whole):
    """How far below the band's top the height v lies: over the whole sheet, or in the band's turn the field c..d is in."""
    if whole:
        a, b = whole
        return mv * (1.0 - (v - a) / (b - a)) if b - a > 1e-9 else 0.0
    k = math.floor((c + d) / 2 / mv + 1e-6)
    x = v - k * mv
    return mv - x if k % 2 == 0 else x


def _floor_uv(p, n):
    """The floor's own picture lies in the hall's own metres, so that every floor face joins the next one."""
    if abs(n[1]) > 0.5:
        return p[0] / FLOOR_TILE, p[2] / FLOOR_TILE
    if abs(n[0]) > abs(n[2]):
        return p[2] / FLOOR_TILE, p[1] / FLOOR_TILE
    return p[0] / FLOOR_TILE, p[1] / FLOOR_TILE


def triangulate(prof):
    """Ear clipping of a simple polygon, counter-clockwise."""
    idx = list(range(len(prof)))
    out = []
    cross = lambda a, b, c: (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])      # noqa: E731
    guard = 0
    while len(idx) > 3 and guard < 4000:
        guard += 1
        best = None
        for k in range(len(idx)):
            i, j, l = idx[k - 1], idx[k], idx[(k + 1) % len(idx)]
            a, b, c = prof[i], prof[j], prof[l]
            ar = cross(a, b, c)
            if ar <= 1e-12:
                continue
            if any(cross(a, b, prof[q]) >= -1e-12 and cross(b, c, prof[q]) >= -1e-12 and cross(c, a, prof[q]) >= -1e-12
                   for q in idx if q not in (i, j, l)):
                continue
            per = math.dist(a, b) + math.dist(b, c) + math.dist(c, a)
            if best is None or ar / per > best[0]:
                best = (ar / per, k, (i, j, l))
        if best is None:
            break
        out.append(best[2])
        idx.pop(best[1])
    if len(idx) == 3:
        out.append(tuple(idx))
    return out


# ------------------------------------------------------------------ the file

def weld(P, N, T, C, F):
    """Corners that are the same in everything become one."""
    key = np.hstack([np.round(P * 5000), np.round(N * 500), np.round(T * 16384), np.round(C * 255)]).astype(np.int64)
    _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
    order = np.argsort(first)
    rank = np.empty_like(order)
    rank[order] = np.arange(len(order))
    F = rank[inv.reshape(-1)][F]
    k = first[order]
    good = (F[:, 0] != F[:, 1]) & (F[:, 1] != F[:, 2]) & (F[:, 0] != F[:, 2])
    return P[k], N[k], T[k], C[k], F[good]


def write_glb(path, name, arrays):
    """One node, one mesh, one primitive for each material that occurs; nothing but numbers in it. A material is only a name:
    the game makes its own four (build.py MATERIALS), so the marks' blending is not said here either (it would only bring one
    more variant of the importer's shader into the app)."""
    P, N, T, C, F, G, _ = arrays
    bumps = (G == FLOOR).any()              # the concrete has a normal map: tangents; on every part, or Unity's importer makes two meshes
    js = {"asset": {"version": "2.0", "generator": "coach_shed/shedlib.py"}, "scene": 0, "scenes": [{"nodes": [0]}],
          "nodes": [{"name": name, "mesh": 0}], "meshes": [{"name": name, "primitives": []}], "materials": [],
          "accessors": [], "bufferViews": [], "buffers": [{}]}
    blob = bytearray()

    def view(a, target):
        while len(blob) % 4:
            blob.append(0)
        js["bufferViews"].append({"buffer": 0, "byteOffset": len(blob), "byteLength": a.nbytes, "target": target})
        blob.extend(a.tobytes())
        return len(js["bufferViews"]) - 1

    def acc(a, ctype, kind, target, **more):
        js["accessors"].append({"bufferView": view(a, target), "componentType": ctype, "count": len(a), "type": kind, **more})
        return len(js["accessors"]) - 1

    verts = 0
    for g in sorted(set(G.tolist())):
        f = F[G == g]
        used = np.unique(f)
        back = np.full(len(P), -1)
        back[used] = np.arange(len(used))
        p, n, t, c, f = weld(P[used], N[used], T[used], C[used], back[f])
        verts += len(p)
        p = np.round(p, 5).astype("<f4") + 0.0
        n = (n / np.linalg.norm(n, axis=1, keepdims=True)).astype("<f4") + 0.0
        prim = {"attributes": {
            "POSITION": acc(p.astype("<f4"), 5126, "VEC3", 34962, min=p.min(0).tolist(), max=p.max(0).tolist()),
            "NORMAL": acc(n.astype("<f4"), 5126, "VEC3", 34962),
            "TEXCOORD_0": acc(np.round(t, 6).astype("<f4"), 5126, "VEC2", 34962),
            "COLOR_0": acc(np.clip(np.round(c * 255), 0, 255).astype("u1"), 5121, "VEC4", 34962, normalized=True)},
            "indices": acc(f.reshape(-1, 1).astype("<u2" if len(p) < 65536 else "<u4"), 5123 if len(p) < 65536 else 5125, "SCALAR", 34963),
            "material": len(js["materials"])}
        if bumps:                           # u runs along x on every floor, v along z
            axis = np.where(np.abs(n[:, :1]) < 0.9, [[1.0, 0.0, 0.0]], [[0.0, 0.0, 1.0]])
            along = axis - n * (n * axis).sum(1, keepdims=True)
            along /= np.linalg.norm(along, axis=1, keepdims=True)
            prim["attributes"]["TANGENT"] = acc(np.hstack([along, np.ones((len(p), 1))]).astype("<f4"), 5126, "VEC4", 34962)
        mat = {"name": MATERIALS[g], "pbrMetallicRoughness": {"metallicFactor": 0, "roughnessFactor": 1}}
        js["materials"].append(mat)
        js["meshes"][0]["primitives"].append(prim)
    while len(blob) % 4:
        blob.append(0)
    js["buffers"][0]["byteLength"] = len(blob)
    head = json.dumps(js, separators=(",", ":")).encode()
    head += b" " * (-len(head) % 4)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as fh:
        fh.write(struct.pack("<4sII", b"glTF", 2, 12 + 8 + len(head) + 8 + len(blob)))
        fh.write(struct.pack("<I4s", len(head), b"JSON") + head)
        fh.write(struct.pack("<I4s", len(blob), b"BIN\0") + bytes(blob))
    return verts, len(F)


def read_glb(path):
    """The primitives of a file write_glb wrote: a list of dicts name, has (what each corner carries), P, N, T, C, F."""
    data = open(path, "rb").read()
    n = struct.unpack_from("<I", data, 12)[0]
    js = json.loads(data[20:20 + n])
    blob = data[20 + n + 8:]
    kinds = {5126: "<f4", 5121: "u1", 5123: "<u2", 5125: "<u4"}
    wide = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}

    def get(i):
        a = js["accessors"][i]
        v = js["bufferViews"][a["bufferView"]]
        k = wide[a["type"]]
        return np.frombuffer(blob, kinds[a["componentType"]], a["count"] * k, v["byteOffset"]).reshape(-1, k)

    out = []
    for m in js["meshes"]:
        for pr in m["primitives"]:
            at = pr["attributes"]
            out.append({"name": js["materials"][pr["material"]]["name"], "has": sorted(at), "P": get(at["POSITION"]).astype(float),
                        "N": get(at["NORMAL"]).astype(float), "T": get(at["TEXCOORD_0"]).astype(float),
                        "C": get(at["COLOR_0"]).astype(float) / 255.0, "F": get(pr["indices"]).reshape(-1, 3).astype(int)})
    return out


def boxes():
    """The hall's 78 solid boxes (boxes.json): c, size, ax (the direction of its length, for the ramps), half, tag."""
    with open(os.path.join(HERE, "boxes.json"), encoding="utf-8") as fh:
        return json.load(fh)["boxes"]
