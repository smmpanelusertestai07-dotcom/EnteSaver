"""COACH SHED: the hall itself: platform, walls with their doors, saw-tooth roof, floor with its rails, what stands outside.
Everything here is one half, in the hall's own metres; the other half is the same thing turned by 180 degrees."""
import math

import numpy as np

from shedlib import (BRICK_DK, CLAY, CREAM, CREAM_DK, FLOOR, GLOW, INK, LIGHT, PALE_BLUE, SLATE, STEEL, STEEL_DK, WALL_LOW, WALL_HIGH,
                     Mesh, mix, rgb, side, unit)
from pieces_props import DARK, WOOD_DK, shutter

LX, LZ, H = 21.0, 14.0, 9.0         # half the hall's length and width, height of its walls
OPEN = 4.6                          # from here up the long sides are open
BAND = 2.2                          # apricot below, warm white above
CREAM_WALL = WALL_HIGH
SIGN = (7.65, 6.9, 10.5, 1.9, 0.042)          # the hall's name on the end wall: its middle, its size, how far its face stands off the wall: both starts see it whole
ROOM_SIGN = (4.80, 2.80, 2.1, 1.0, 0.042)     # the coach's number and the way out, on the start room's wall
KERB = mix(CREAM, LIGHT, 0.55)
COLUMNS = (1.8, 8.2, 14.6)          # the roof's girders and the columns under them
GROUND = np.array([0.90, 0.925, 0.95])
TOPS = np.array([0.91, 0.92, 0.925])


def soft_patch(x, z, seed=0.0):
    """Large soft light and dark patches of an old floor (the same everywhere it is asked)."""
    a = math.sin(x * 0.31 + 1.3 + seed) * math.cos(z * 0.37 - 0.6) + 0.6 * math.sin(x * 0.63 - z * 0.52 + 2.1 + seed) + 0.4 * math.cos(x * 1.05 + z * 0.9 + seed)
    b = math.sin(x * 0.21 - z * 0.27 + 0.8 + seed)
    return np.array([1 + 0.035 * a + 0.018 * b, 1 + 0.035 * a, 1 + 0.035 * a - 0.018 * b])


def ground(m, x0, x1, z0, z1, y, tint, step=1.5, xs=(), zs=(), seed=0.0):
    """A level piece of floor in fields of about step metres, each corner with its own soft tone."""
    X = sorted({x0, x1, *xs, *np.linspace(x0, x1, max(1, int(math.ceil((x1 - x0) / step))) + 1)})
    Z = sorted({z0, z1, *zs, *np.linspace(z0, z1, max(1, int(math.ceil((z1 - z0) / step))) + 1)})
    nx, nz = len(X), len(Z)
    P = [(x, y, z) for z in Z for x in X]
    C = [tint * soft_patch(x, z, seed) for z in Z for x in X]
    F = []
    for j in range(nz - 1):
        for i in range(nx - 1):
            a = j * nx + i
            F += [(a, a + nx, a + nx + 1), (a, a + nx + 1, a + 1)] if (i + j) % 2 else [(a, a + nx, a + 1), (a + 1, a + nx, a + nx + 1)]
    m.add(P, np.tile((0.0, 1.0, 0.0), (len(P), 1)), [(p[0] / 4.0, p[2] / 4.0) for p in P], C, F, FLOOR)


# ------------------------------------------------------------------ platform

def platform(low=False):
    """The west half of the platform with its ramp: a light worn edge with round studs all round."""
    m = Mesh("platform", low, 51)
    W, Z, Y, K = -10.0, 2.6, 1.2, 0.36
    ground(m, W + K, 0.0, -Z + K, Z - K, Y, TOPS, 1.6 if not low else 3.2, seed=2.0)
    ground(m, W, W + K, -0.4, Z - K, Y, TOPS, 1.6, seed=2.0)

    def kerb(a, b, along, out, lit=True):
        """Edge stones from a to b: along the edge, out of the platform."""
        a, b = np.asarray(a, float), np.asarray(b, float)
        ln = np.linalg.norm(b - a)
        n = 1 if low else max(1, int(round(ln / 1.25)))
        if n > 1:                                       # the mortar under the joints between two stones
            m.push((a + b) / 2, np.stack([np.asarray(along, float), np.array([0, 1.0, 0]), np.cross(along, [0, 1.0, 0])], 1))
            m.box((0, -0.135, K / 2 - 0.012), (ln, 0.23, K), 0, mix(KERB, CLAY, 0.7), "flat", skip="yzxX")
            m.pop()
        for i in range(n):
            w = ln / n
            c = a + (b - a) * (i + 0.5) / n
            R = np.stack([np.asarray(along, float), np.array([0, 1.0, 0]), np.cross(along, [0, 1.0, 0])], 1)
            m.push(c, R)
            m.box((0, -0.125, K / 2), (w - (0 if low else 0.008), 0.25, K), 0.022, m.vary(KERB, 0.03), "concrete", skip="z", bands={"Y": "kerb"}, wear=0.1)
            m.pop()

    # the kerb function builds stones that grow along +z of their frame: out of the platform
    kerb((W, Y, Z - K), (0, Y, Z - K), (1, 0, 0), None)
    kerb((0, Y, -Z + K), (W, Y, -Z + K), (-1, 0, 0), None)
    kerb((W + K, Y, -Z + K), (W + K, Y, -0.4), (0, 0, 1), None)
    # the wall under the edge, where no coach hides it
    m.push((0, 0, -Z), side("z"))
    m.sheet((0, 0, -0.04), (1, 0, 0), (0, 1, 0), [4.94, 9.96], [0, 0.96], tint=WALL_LOW, band="plaster", fit=True, cell=1.3)
    for i in range(5):
        m.box((5.09 + 1.195 * i, 0.475, -0.015), (0.18, 0.95, 0.05), 0.014, mix(WALL_LOW, CREAM_DK, 0.3), "concrete", skip="zyY", wear=0.3)
    m.box((7.5, 0.06, -0.01), (5.0, 0.12, 0.05), 0.014, CLAY, "concrete", skip="zy", wear=0.25)
    m.pop()
    m.push((W, 0, 0), side("x"))
    m.sheet((0, 0, -0.04), (1, 0, 0), (0, 1, 0), [-Z + 0.04, -0.4], [0, 0.96], tint=WALL_LOW, band="plaster", fit=True, cell=1.3)
    m.box((-1.5, 0.06, -0.01), (2.2, 0.12, 0.05), 0.014, CLAY, "concrete", skip="zy", wear=0.25)
    m.pop()
    # the ramp: a rough slab between two light edges
    x0, x1, z0, z1 = -12.6, W, -0.4, Z
    m.quad((x1, 0, z1), (x1 + 0.06, 0, z1), (x1 + 0.06, Y - 0.01, z1), (x1, Y - 0.01, z1), WALL_LOW, "plaster")        # up to the coach beside it
    ln = math.hypot(x1 - x0, Y)
    up = np.array([x1 - x0, Y, 0]) / ln
    n = np.array([-up[1], up[0], 0])
    e = 0.24
    for i in range(3):
        P = []
        for t in (i / 3, (i + 1) / 3):
            for z in (z1 - e, z0 + e):
                P.append(np.array([x0, 0, z]) + up * ln * t)
        k = [P[0], P[2], P[3], P[1]]
        m.add(k, np.tile(n, (4, 1)), [(q[0] / 4, q[2] / 4) for q in k], TOPS * (0.94 + 0.03 * i), [(0, 1, 2), (0, 2, 3)], FLOOR)
    for i in range(3 if low else 8):
        t = ln * (i + 0.6) / (3 if low else 8)
        c = np.array([x0, 0, (z0 + z1) / 2]) + up * t + n * 0.006
        m.box(c, (0.05, 0.016, z1 - z0 - 2 * e), 0, mix(CLAY, STEEL_DK, 0.35), "concrete", R=np.stack([up, n, np.cross(up, n)], 1), skip="yzZ")
    for (a, b) in ((z0, z0 + e), (z1 - e, z1)):
        lift = n * 0.022
        p = [np.array([x0, 0, b]), np.array([x0, 0, a]), np.array([x1, Y, a]), np.array([x1, Y, b])]
        m.quad(p[0] + lift, p[3] + lift, p[2] + lift, p[1] + lift, KERB, "concrete", span=e)
        inner, s = (b, 1) if a == z0 else (a, -1)
        q0, q1 = np.array([x0, 0, inner]), np.array([x1, Y, inner])
        m.quad(*((q0, q1, q1 + lift, q0 + lift) if s > 0 else (q1, q0, q0 + lift, q1 + lift)), mix(KERB, CLAY, 0.4), "concrete", span=0.04)
        outer = a if a == z0 else b
        ring = [np.array([x0, 0, outer]), np.array([x1, 0, outer]), np.array([x1, Y, outer]) + lift, np.array([x0, 0, outer]) + lift]
        m.fan(ring if s < 0 else ring[::-1], WALL_LOW, "plaster")
        m.quad(p[1], p[0], p[0] + lift, p[1] + lift, KERB, "concrete", span=0.03)               # its foot and its head
        m.quad(p[3], p[2], p[2] + lift, p[3] + lift, KERB, "concrete", span=0.03)
    return m


# ------------------------------------------------------------------ walls

def wall_panel(m, a, b, holes=(), y0=0.0, y1=OPEN, cell=2.6, back=-0.03):
    """A plain two-tone wall field in the frame of its wall, holes left out (doors stand down to the floor)."""
    xs = {a, b, *(v for h in holes for v in h[:2])}
    ys = {y0, 0.55, BAND, y1, *(h[2] for h in holes)}               # (the shade of the floor stays near the floor)
    if m.low:                                                       # (few corners: that of the columns and of the ledge stays near them too)
        xs |= {v for v in (a + 0.6, b - 0.6) if all(abs(v - x) > 0.3 for x in xs)}
        ys |= {v for v in (y1 - 0.6,) if all(abs(v - y) > 0.3 for y in ys)}
    xs, ys = sorted(xs), sorted(ys)
    m.sheet((0, 0, back), (1, 0, 0), (0, 1, 0), xs, ys, cell=cell if not m.low else 0, keep=lambda x, y: not any(p < x < q and y < t for p, q, t in holes),
            paint=lambda x, y: (WALL_LOW if y < BAND else CREAM_WALL, "plaster"))
    p = a
    for (h0, h1, _) in sorted(holes) + [(b, b, 0)]:
        if h0 - p > 0.05:
            w = h0 - p
            m.box(((p + h0) / 2, BAND, -0.012), (w, 0.07, 0.04), 0, mix(CREAM, WOOD_DK, 0.35), "flat", skip="zxX")
            m.box(((p + h0) / 2, 0.09, -0.004), (w, 0.18, 0.06), 0.014, mix(CLAY, SLATE, 0.4), "concrete", skip="zyxX", wear=0.2)
        p = h1


def column(m, x, y0, y1, w=0.34, depth=0.075, tint=PALE_BLUE, foot=True):
    """A steel column let into the wall: a flat web between two flanges, a foot plate."""
    c = (y0 + y1) / 2
    m.box((x, c, 0.045 - depth / 2), (w, y1 - y0, depth), 0.016, tint, "paint", skip="zyY", wear=0.35, cell=2.4)
    if not m.low:
        a = 0.42 if foot else 0.0
        m.box((x, c + a / 2, 0.046), (w - 0.16, y1 - y0 - 0.02 - a, 0.006), 0, mix(tint, STEEL_DK, 0.45), "paint", skip="zyYxX")
    if foot:
        m.box((x, 0.20, 0.009), (w + 0.10, 0.40, 0.078), 0.014, mix(tint, STEEL_DK, 0.35), "steel", skip="zy", wear=0.4)


def door(m, x, w, h, tint, bags=True):
    """A roll-up door in its steel frame, sand bags against the water packed before its sill."""
    a, b = x - w / 2, x + w / 2
    shutter(m, a, b, 0.0 if not bags else 0.58, h, -0.048, tint, 0.24, 0.024)
    m.ring(a - 0.14, b + 0.14, 0.0, h + 0.14, 0.15, -0.046, 0.030, STEEL, ch=0.014, open_foot=True)
    m.box((x, h + 0.30, -0.006), (w + 0.36, 0.34, 0.09), 0.018, mix(tint, STEEL_DK, 0.25), "paint", skip="z", wear=0.35)
    m.box((x, 0.07 if not bags else 0.62, -0.012), (w - 0.02, 0.10, 0.04), 0, STEEL_DK, "steel", skip="z")
    m.quad((a - 0.14, 0.003, 0.03), (b + 0.14, 0.003, 0.03), (b + 0.14, 0.003, -0.05), (a - 0.14, 0.003, -0.05), mix(CLAY, STEEL_DK, 0.4), "concrete")
    if bags:
        jute = rgb("BCA984")
        m.quad((a, 0, -0.0495), (b, 0, -0.0495), (b, 0.60, -0.0495), (a, 0.60, -0.0495), jute * 0.42, "jute")      # dark between them
        n, hh = (3, 0.26) if m.low else (int(round(w / 0.55)), 0.17)
        for r in range(2 if m.low else 3):
            ends = np.linspace(a, b, n + 1)
            if r % 2 and not m.low:                                      # laid like bricks: half a bag at each end
                ends = np.concatenate([[a], (ends[1:] + ends[:-1]) / 2, [b]])
            for p, q in zip(ends, ends[1:]):
                bag(m, ((p + q) / 2, hh * (r + 0.5) * 0.95, -0.042), (q - p) * 1.02, hh * 1.06, 0.090, m.vary(jute, 0.11))


def bag(m, c, w, h, d, tint):
    """The front half of a packed sand bag (its back is in the door): full in the middle, flat where it lies on others."""
    c = np.asarray(c, float)
    U, W = ((-1, -0.5, 0.5, 1), (-1, 0.1, 1)) if m.low else ((-1, -0.84, -0.42, 0.42, 0.84, 1), (-1, -0.55, 0.45, 1))
    nx, ny = len(U) - 1, len(W) - 1
    P, N, T, C, F = [], [], [], [], []
    u0 = m.rng.uniform(0, 1)
    for v in W:
        for u in U:
            C.append(tint * (0.60 if max(abs(u), -v) == 1 else 0.84 if v == 1 or abs(u) > 0.8 else 1.0))      # dark where it meets the next
            k = (1 - abs(u) ** 5) ** 0.5 if abs(u) < 1 else 0.0
            q = (1 - abs(v) ** 3) ** 0.5 if abs(v) < 1 else 0.0
            P.append(c + (u * w / 2, v * h / 2 * (0.74 + 0.26 * k), d * k * q))
            N.append(unit((u ** 5 * 1.5, v * 1.05, 0.72)))
            T.append(m.uv("jute", u0 + u * w / 2, 0.1 - v * 0.08))
    for j in range(ny):
        for i in range(nx):
            a = j * (nx + 1) + i
            F += [(a, a + 1, a + nx + 2), (a, a + nx + 2, a + nx + 1)]
    m.add(P, N, T, C, F)


def walls(low=False):
    """The north wall over the hall's whole length (the south wall is its turned copy), the west wall, the start room."""
    m = Mesh("walls", low, 52)
    # ---- north wall, x -21..21, seen from the hall
    m.push((0, 0, -LZ), side("Z"))
    doors = [(16.4, 3.0, 3.7, mix(SLATE, LIGHT, 0.12)), (-11.4, 3.6, 3.7, mix(PALE_BLUE, LIGHT, 0.10))]
    stops = [-LX - 0.06, *(-c for c in COLUMNS[::-1]), *COLUMNS, LX + 0.06]        # (a little into the corner)
    for a, b in zip(stops, stops[1:]):
        inside = [(x - w / 2, x + w / 2, h) for x, w, h, _ in doors if a < x < b]
        wall_panel(m, a, b, inside)
    for x, w, h, t in doors:
        door(m, x, w, h, t)
    for x in stops[1:-1]:
        column(m, x, 0.0, OPEN - 0.26)
    m.box((0, OPEN - 0.13, -0.0), (2 * LX, 0.26, 0.10), 0.022, mix(CREAM, CLAY, 0.35), "concrete", skip="zxXyY", wear=0.3, cell=6)
    m.sheet((0, OPEN, 0.05), (1, 0, 0), (0, 0, -1), [-LX, 0, LX], [0, 0.45], tint=mix(CREAM, CLAY, 0.25), band="concrete", fit=True)
    m.quad((-LX, OPEN - 0.26, -0.03), (LX, OPEN - 0.26, -0.03), (LX, OPEN - 0.26, 0.05), (-LX, OPEN - 0.26, 0.05), CREAM_DK, "concrete")
    for a in (-LX - 0.6, LX + 0.06):                                    # behind the corners: nobody looks out beside the start room
        m.sheet((0, 0, -0.03), (1, 0, 0), (0, 1, 0), [a, a + 0.54], [0, OPEN], tint=CREAM_DK, band="plaster", fit=True)
    # a pair of pipes over the painted part, high enough to walk under
    if not low:
        for y, r, t in ((3.98, 0.055, mix(PALE_BLUE, LIGHT, 0.1)), (3.80, 0.04, mix(BRICK_DK, CLAY, 0.4))):
            m.cyl((-8.4, y, 0.05 - r), (14.2, y, 0.05 - r), r, 8, t, "steel", caps="01")
    # ---- the open side: columns to the roof, the beam that carries it, a tin awning outside
    for x in (*(-c for c in COLUMNS), *COLUMNS):
        for dz in (-0.03, -0.31):
            m.box((x, (OPEN + H) / 2, dz), (0.34, H - OPEN, 0.05), 0, PALE_BLUE, skip="yY", cell=2.3)
        m.box((x, (OPEN + H) / 2, -0.17), (0.06, H - OPEN, 0.24), 0, mix(PALE_BLUE, STEEL_DK, 0.3), skip="yYzZ")
    m.box((0, H - 0.26, -0.17), (2 * LX, 0.52, 0.30), 0.03, mix(PALE_BLUE, STEEL_DK, 0.15), "steel", skip="xX", wear=0.3, cell=7)
    m.quad((-LX, H - 0.75, -2.3), (LX, H - 0.75, -2.3), (LX, H - 0.28, -0.3), (-LX, H - 0.28, -0.3), mix(SLATE, LIGHT, 0.15), "tin", span=4.0)
    m.pop()
    # ---- west wall, z -14..8, closed up to the roof (u = -z)
    m.push((-LX, 0, 0), side("X"))
    gate = (-4.3, 4.2, 3.9, mix(PALE_BLUE, LIGHT, 0.10))
    cols = [-7.1, 1.4, 8.2]
    st = [-8.0, *cols, 14.06]
    for a, b in zip(st, st[1:]):
        wall_panel(m, a, b, [(gate[0] - gate[1] / 2, gate[0] + gate[1] / 2, gate[2])] if a < gate[0] < b else [])
    door(m, *gate)
    for u in cols:
        column(m, u, 0.0, OPEN - 0.26)
        if abs(u - SIGN[0]) < SIGN[2] / 2:                              # (the board lies in the column, not before it)
            column(m, u, OPEN, SIGN[1] - SIGN[3] / 2 + 0.02, foot=False)
            column(m, u, SIGN[1] + SIGN[3] / 2 - 0.02, H, foot=False)
        else:
            column(m, u, OPEN, H, foot=False)
    m.box((3.0, OPEN - 0.13, 0.0), (22.0, 0.26, 0.10), 0.022, mix(CREAM, CLAY, 0.35), "concrete", skip="zxX", wear=0.3, cell=6)
    m.sheet((0, 0, -0.03), (1, 0, 0), (0, 1, 0), [-14.06, -8.0, *cols, 14.06], [OPEN, 6.8, H + 0.1], tint=mix(CREAM_WALL, SLATE, 0.12), band="plaster", cell=0 if low else 3.2)
    # two round louvres high up, and the board with the hall's name in its clamps
    for u in (-5.4, -1.6):
        louvre_round(m, u, 7.25, 0.62)
    x, y, w, h, d = SIGN
    m.box((x, y, d - 0.035), (w, h, 0.07), 0.012, INK, "paint", skip="z", wear=0.25)
    for u in (() if low else (x - w / 2 + 0.9, x - 1.6, x + 1.6, x + w / 2 - 0.9)):
        for e in (-1, 1):
            m.box((u, y + e * (h / 2 + 0.02), d - 0.026), (0.16, 0.16, 0.066), 0.01, STEEL, "steel", skip="z")
    # the mouth of the start room: a broad light frame
    m.box((-7.8615, OPEN / 2, -0.0075), (0.283, OPEN, 0.105), 0.022, KERB, "concrete", skip="zy", wear=0.1, turn="Z")
    m.box((-10.82, OPEN + 0.15, 0.08), (6.44, 0.30, 0.24), 0.022, KERB, "concrete", skip="zxy", wear=0.1)
    m.sheet((-14.0, OPEN, 0.20), (1, 0, 0), (0, 0, 1), [0, 6.4], [-0.60, 0.0], tint=mix(KERB, CLAY, 0.4), band="concrete", fit=True)
    m.pop()
    room(m)
    return m


def louvre_round(m, x, y, r):
    m.lathe((x, y, -0.03), (0, 0, 1), [(r + 0.12, 0.0), (r + 0.10, 0.075), (r, 0.075), (r - 0.02, 0.01)], 18,
            [STEEL_DK, mix(PALE_BLUE, LIGHT, 0.1), STEEL_DK], ["steel", "paint", "steel"], smooth=30)
    m.lathe((x, y, -0.024), (0, 0, 1), [(r, 0.0), (0.0, 0.0)], 18, DARK, "steel")
    n = 4 if m.low else 7
    for i in range(n):
        q = -r + 2 * r * (i + 0.5) / n
        w = 2 * math.sqrt(max(0.0, r * r - q * q)) - 0.04
        h = 2 * r / n
        m.quad((x - w / 2, y + q - h * 0.30, -0.018), (x + w / 2, y + q - h * 0.30, -0.018), (x + w / 2, y + q + h * 0.46, 0.035), (x - w / 2, y + q + h * 0.46, 0.035),
               mix(PALE_BLUE, SLATE, 0.4), "paint")                          # (they lean to the hall: it is seen from far below)


def room(m):
    """The start room at the west end: x -27..-21, z 8..14."""
    X0, X1, Z0, Z1 = -27.0, -LX, 8.0, 14.0
    c = 0 if m.low else 2.2

    def faces(letter, at, a, b):
        m.push(at, side(letter))
        m.sheet((0, 0, 0), (1, 0, 0), (0, 1, 0), [a, b], [0, BAND, OPEN], cell=c, paint=lambda x, y: (WALL_LOW if y < BAND else CREAM_WALL, "plaster"))
        m.box(((a + b) / 2, BAND, 0.010), (b - a, 0.07, 0.03), 0, mix(CREAM, WOOD_DK, 0.35), "flat", skip="zxX")
        m.box(((a + b) / 2, 0.09, 0.012), (b - a, 0.18, 0.05), 0.014, mix(CLAY, SLATE, 0.4), "concrete", skip="zyxX", wear=0.2)
        return m

    faces("X", (X0, 0, 0), -Z1, -Z0)
    # a tool board and a closed locker wall in relief at the back
    for i in range(0 if m.low else 5):
        m.box((-12.9 + 0.62 * i, 1.12, 0.012), (0.58, 1.84, 0.05), 0.012, m.vary(mix(PALE_BLUE, SLATE, 0.3), 0.05), skip="zy", wear=0.4)
        m.box((-12.9 + 0.62 * i + 0.20, 1.10, 0.042), (0.04, 0.16, 0.016), 0, STEEL, "steel", skip="z")
    m.pop()
    faces("Z", (0, 0, Z0), X0, X1 - 0.05)
    x, y, w, h, d = ROOM_SIGN
    m.box((X0 + x, y, d / 2), (w, h, d), 0.012, INK, "paint", skip="z", wear=0.25)
    m.pop()
    faces("z", (0, 0, Z1), -X1, -X0)
    m.pop()
    m.sheet((X0, OPEN, 0), (1, 0, 0), (0, 0, 1), [0, 6.0 - 0.4], [Z0, Z1], tint=mix(CREAM_WALL, CLAY, 0.2), band="planks", cell=c)
    for z in (9.5, 12.5):
        m.box((-24.2, OPEN - 0.024, z), (5.6, 0.048, 0.14), 0, WOOD_DK, "planks", skip="YxX")
    old, m.mat, m.noshade = m.mat, GLOW, True
    m.box((-24.2, OPEN - 0.036, 11.0), (1.5, 0.024, 0.16), 0, rgb("FFE9C4"), "flat", skip="Y")
    m.mat, m.noshade = old, False
    m.box((-24.2, OPEN - 0.012, 11.0), (1.7, 0.024, 0.30), 0, STEEL_DK, "steel", skip="Y")


# ------------------------------------------------------------------ roof

TEETH = [(-21.0, -14.6), (-14.6, -8.2), (-8.2, -1.8)]
LOW_EDGE, RIDGE = 9.05, 11.35


def roof(low=False):
    """Three teeth of the saw-tooth roof: tin slopes that rise to the middle, upright glass behind a steel girder. Seen from
    a team's own end the glass shines towards it. A flat strip closes the middle; lamps hang from the girders."""
    m = Mesh("roof", low, 53)
    tin = rgb("74899A")
    beam = mix(PALE_BLUE, SLATE, 0.45)
    zs = list(np.linspace(-LZ, LZ, 9 if not low else 5))
    for (a, b) in TEETH:
        a -= 0.05 if a < -20 else 0.03                                  # under the wall's top, under the glass before it
        sl = math.hypot(b - a, RIDGE - LOW_EDGE)
        up = np.array([b - a, RIDGE - LOW_EDGE, 0]) / sl
        nn = np.array([up[1], -up[0], 0])                              # out of its underside
        # the tin from below: no sun ever gets here, so its light is painted on: lighter towards the glass, where the day falls on it
        rows = 3 if low else 4
        old, m.mat, m.noshade = m.mat, GLOW, True
        for i in range(rows):
            for z0, z1 in zip(zs, zs[1:]):
                P, C, T = [], [], []
                for (z, t) in ((z0, i / rows), (z1, i / rows), (z1, (i + 1) / rows), (z0, (i + 1) / rows)):
                    P.append(np.array([a, LOW_EDGE, z]) + up * sl * t)
                    C.append(np.clip(tin * (0.80 + 0.45 * t ** 1.5), 0, 1))
                    T.append(m.uv("tin", z, 4.0 * (1 - t)))
                m.add(P, np.tile(nn, (4, 1)), T, C, [(0, 2, 1), (0, 3, 2)] if np.dot(np.cross(P[2] - P[0], P[1] - P[0]), nn) > 0 else [(0, 1, 2), (0, 2, 3)])
        m.mat, m.noshade = old, False
        R = np.stack([up, -nn, np.cross(up, -nn)], 1)
        for t in ((0.5,) if low else (0.22, 0.5, 0.78)):                # purlins along the hall's width
            m.box(np.array([a, LOW_EDGE, 0]) + up * sl * t + nn * 0.06, (0.08, 0.12, 2 * LZ), 0, beam, "steel", R=R, skip="YzZ")
        for z in zs[1:-1] if low else zs:
            m.box(np.array([a, LOW_EDGE, z]) + up * (sl * 0.5 - 0.05) + nn * 0.17, (sl - 0.2, 0.18, 0.10), 0, mix(beam, LIGHT, 0.08), "steel", R=R, skip="YX")
        # the glass
        old, m.mat, m.noshade = m.mat, GLOW, True
        for r, (y0, y1) in enumerate(((LOW_EDGE + (0.02 if b == TEETH[-1][1] else 0.002), 10.2), (10.2, RIDGE + 0.02))):
            m.sheet((b - 0.02, 0, 0), (0, 0, 1), (0, 1, 0), [-LZ, -7.0, 0.0, 7.0, LZ], [y0, y1], fit=True, u0=0.0,
                    paint=lambda u, v, r=r: (np.array([0.90, 0.95, 1.00]) * (0.90 + 0.08 * r) * (1 + 0.02 * math.sin(u * 1.7)), "glass"))
        m.mat, m.noshade = old, False
        # the girder before it
        gx = b - 0.22
        m.box((gx, LOW_EDGE - 0.02, 0), (0.18, 0.24, 2 * LZ), 0, beam, "steel", skip="zZ", cell=7 if not low else 0)
        m.box((gx, RIDGE - 0.12, 0), (0.12, 0.14, 2 * LZ), 0, beam, "steel", skip="zZ")
        m.box((gx, 10.2, 0), (0.05, 0.07, 2 * LZ), 0, mix(beam, LIGHT, 0.1), "steel", skip="zZ")
        for i, z in enumerate(zs):
            m.box((gx, (LOW_EDGE + RIDGE) / 2, max(-LZ + 0.06, min(LZ - 0.06, z))), (0.09, RIDGE - LOW_EDGE - 0.2, 0.09), 0, beam, "steel", skip="yY")
        for i, (z0, z1) in enumerate(zip(zs, zs[1:])):
            y0, y1 = (LOW_EDGE + 0.1, RIDGE - 0.18) if i % 2 == 0 else (RIDGE - 0.18, LOW_EDGE + 0.1)
            d = np.array([0, y1 - y0, z1 - z0])
            ln = np.linalg.norm(d)
            e = d / ln
            m.box((gx, (y0 + y1) / 2, (z0 + z1) / 2), (0.06, 0.07, ln - 0.1), 0, mix(beam, STEEL_DK, 0.15), "steel",
                  R=np.stack([np.array([1.0, 0, 0]), np.cross(e, [1.0, 0, 0]), e], 1), skip="zZ")
        # tin cheeks at both ends of a tooth
        for z, s in ((-LZ, 1), (LZ, -1)):
            ring = [np.array([a, LOW_EDGE - 0.1, z]), np.array([b, LOW_EDGE - 0.1, z]), np.array([b, RIDGE, z]), np.array([a, LOW_EDGE, z])]
            m.fan(ring if s > 0 else ring[::-1], mix(CREAM, SLATE, 0.35), "plaster")
    # the flat strip in the middle, with its gutter beam
    m.sheet((-1.84, LOW_EDGE + 0.02, 0), (1, 0, 0), (0, 0, 1), [0, 1.84], [-14, -7, 0, 7, 14], tint=mix(CREAM, SLATE, 0.3), band="planks", fit=False, cell=0 if low else 3.5)
    m.box((-0.9, LOW_EDGE - 0.05, 0), (0.12, 0.16, 2 * LZ), 0, beam, "steel", skip="YzZ")
    for z in zs:
        m.box((-0.9, LOW_EDGE - 0.03, max(-LZ + 0.08, min(LZ - 0.08, z))), (1.8, 0.12, 0.10), 0, beam, "steel", skip="YX")
    # beams along the hall that tie the girders, with the lamps
    for z in (-10.5, 0.0, 10.5):
        m.box((-10.5, LOW_EDGE - 0.24, z), (21.0, 0.16, 0.12), 0, mix(beam, LIGHT, 0.05), "steel", skip="xX", cell=7 if not low else 0)
    for x in (-16.4, -9.8, -3.6):
        for z in (-10.5, 0.0, 10.5):
            lamp(m, x, LOW_EDGE - 0.30, z)
    return m


def lamp(m, x, y, z):
    """A bell lamp on a short rod."""
    d = 0.55
    m.box((x, y - d / 2, z), (0.03, d, 0.03), 0, STEEL_DK, "steel", skip="yY")
    c = (x, y - d - 0.30, z)
    m.lathe(c, (0, 1, 0), [(0.36, 0.0), (0.30, 0.10), (0.13, 0.22), (0.09, 0.32), (0.0, 0.34)], 12, [PALE_BLUE, PALE_BLUE, PALE_BLUE, STEEL_DK], "paint", smooth=50)
    old, m.mat, m.noshade = m.mat, GLOW, True
    m.lathe(c, (0, 1, 0), [(0.0, 0.03), (0.36, 0.0)], 12, rgb("FFEBC8"), "flat")
    m.mat, m.noshade = old, False


# ------------------------------------------------------------------ floor

GAUGE = 0.84


def rail(m, p, d, ln, w_in):
    """One rail let into the floor: a worn bright head with a dark groove on its inner side. p: where it starts, d: the way
    it runs, w_in: the direction of the track's middle."""
    p, d, q = np.asarray(p, float), unit(d), unit(w_in)
    n = max(1, int(ln / 5.0)) if not m.low else 1

    def strip(o0, o1, y, tint, band):
        a, b = p + q * o0 + (0, y, 0), p + q * o1 + (0, y, 0)
        for i in range(n):
            s0, s1 = ln * i / n, ln * (i + 1) / n
            k = [a + d * s0, a + d * s1, b + d * s1, b + d * s0]
            if np.cross(k[1] - k[0], k[3] - k[0])[1] < 0:
                k = [k[1], k[0], k[3], k[2]]
            m.quad(*k, tint, band, span=0.08)

    strip(-0.065, 0.12, 0.004, DARK, "steel")
    strip(-0.04, 0.035, 0.008, mix(STEEL, LIGHT, 0.45), "steel")


def floor(low=False):
    """The west half of the floor with the start room's, its rails (one track for the coach, one across for the tractor), the
    round plate."""
    m = Mesh("floor", low, 54)
    ground(m, -LX, 0.0, -LZ, LZ, 0.0, GROUND, 1.5 if not low else 3.5)
    ground(m, -27.0, -LX, 8.0, 14.0, 0.0, GROUND * 0.97, 1.5 if not low else 3.0)
    for s in (-1, 1):
        rail(m, (-LX, 0, 4.3 + s * GAUGE), (1, 0, 0), 11.0, (0, 0, -s))
        rail(m, (-9.0, 0, -4.3 + s * GAUGE), (1, 0, 0), 4.0, (0, 0, -s))
        rail(m, (-16.4 + s * GAUGE, 0, 14.0), (0, 0, -1), 24.0, (-s, 0, 0))
    # the turning plate where the two tracks cross
    c = np.array([-16.4, 0.010, 4.3])
    r = 1.75
    n = 14 if low else 26
    m.lathe(c, (0, 1, 0), [(r + 0.06, 0.0), (r, 0.0)], n, DARK, "steel")
    m.lathe(c + (0, 0.001, 0), (0, 1, 0), [(r, 0.0), (r - 0.10, 0.0)], n, mix(STEEL, LIGHT, 0.25), "steel")
    m.lathe(c + (0, 0.001, 0), (0, 1, 0), [(r - 0.10, 0.0), (1.1, 0.0), (0.55, 0.0), (0.0, 0.0)] if not low else [(r - 0.10, 0.0), (0.8, 0.0), (0.0, 0.0)],
            n, mix(STEEL, CLAY, 0.35), "steel")
    y = 0.007
    q = math.sqrt((r - 0.10) ** 2 - (GAUGE + 0.12) ** 2)
    for s in (-1, 1):
        rail(m, (c[0] - q, c[1] + y - 0.004, 4.3 + s * GAUGE), (1, 0, 0), 2 * q, (0, 0, -s))
        rail(m, (c[0] + s * GAUGE, c[1] + y, 4.3 + q), (0, 0, -1), 2 * q, (-s, 0, 0))
    # two iron covers over the drain
    for (x, z) in ((-8.6, 8.6), (-13.8, -11.4)):
        m.box((x, 0.004, z), (0.9, 0.016, 0.6), 0, STEEL_DK, "steel", skip="y")
        for i in range(0 if low else 5):
            m.box((x, 0.014, z - 0.22 + 0.11 * i), (0.78, 0.008, 0.035), 0, STEEL, "steel", skip="yxX")
    return m


# ------------------------------------------------------------------ outside

def outside(low=False):
    """What is seen through the open side to the north, on a sunny morning: coconut palms, a far shed, a pale headland, one white cloud; no light on them."""
    m = Mesh("outside", low, 55)
    m.mat, m.noshade = GLOW, True
    r = m.rng
    near, far, trees = rgb("4E8A62"), rgb("8DB4A0"), rgb("9DBBD0")

    def palm(x, z, h, t, lean):
        top = np.array([x + lean, h, z])
        seg = 2 if low else 4
        pts = [np.array([x + lean * (k / seg) ** 2, h * k / seg, z]) for k in range(seg + 1)]
        for a, b, w0, w1 in zip(pts, pts[1:], np.linspace(0.20, 0.12, seg), np.linspace(0.18, 0.10, seg)):
            m.quad(a - (w0, 0, 0), a + (w0, 0, 0), b + (w1, 0, 0), b - (w1, 0, 0), t * 0.92, "flat")
        n = 7 if low else 11
        for i in range(n):
            ang = math.radians(-28 + 236 * (i + r.uniform(-0.25, 0.25)) / (n - 1))
            ln = r.uniform(2.5, 3.3)
            d = np.array([math.cos(ang), math.sin(ang), 0])
            mid = 3 if low else 5
            spine = []
            for k in range(mid + 1):
                q = k / mid
                spine.append(top + d * ln * q + np.array([0, -1.0 * q * q * (0.5 + 0.9 * abs(d[0])), -0.02 * i]))
            wid = [0.05, 0.34, 0.40, 0.30, 0.17, 0.0] if mid == 5 else [0.05, 0.40, 0.26, 0.0]
            tt = t * r.uniform(0.92, 1.07)
            for k in range(mid):
                a, b = spine[k], spine[k + 1]
                e = unit(b - a)
                s = np.array([-e[1], e[0], 0])
                if s[1] > 0:
                    s = -s
                q = [a, b, b + s * wid[k + 1], a + s * wid[k]]
                if np.cross(q[1] - q[0], q[2] - q[0])[2] < 0:
                    q = q[::-1]
                if k == mid - 1:
                    q = [q[0], q[1], q[3]] if np.linalg.norm(q[2] - q[3]) > 1e-6 and np.linalg.norm(q[1] - q[2]) < 1e-6 else q
                    q = [p for j, p in enumerate(q) if j == 0 or np.linalg.norm(p - q[j - 1]) > 1e-6][:4]
                F = []
                for t3 in ((0, 1, 2), (0, 2, 3))[:len(q) - 2]:
                    k3 = np.cross(q[t3[1]] - q[t3[0]], q[t3[2]] - q[t3[0]])[2]
                    F.append(t3 if k3 > 0 else t3[::-1])
                m.add(q, np.tile((0.0, 0, 1), (len(q), 1)), [m.uv("flat", 0.5, 0.5)] * len(q), tt, F)

    for (x, z, h, tone, lean) in ((-17.5, -27, 9.4, 0, 0.8), (-12.0, -33, 11.6, 1, -0.7), (-4.5, -26, 8.6, 0, -0.9), (2.2, -36, 12.2, 1, 1.1),
                                  (8.8, -28, 9.8, 0, 0.6), (14.5, -34, 11.4, 1, -0.6), (19.6, -26, 8.8, 0, -0.8), (-23.5, -34, 11.0, 1, 0.5)):
        palm(x, z, h, far if tone else near, lean)
    # a far shed with the same roof over a pale wall, and the low headland across the water, pale with the air before it
    roof_red, wall = rgb("CB7358"), WALL_HIGH * 0.97
    for i in range(5):
        x = -30.0 + 5.2 * i
        m.quad((x, 0, -52), (x + 5.2, 0, -52), (x + 5.2, 10.4, -52), (x, 8.1, -52), wall * (1 + 0.01 * i), "flat")
        m.quad((x, 8.1, -52), (x + 5.2, 10.4, -52), (x + 5.2, 12.9, -52), (x, 10.6, -52), roof_red * (1 + 0.02 * (i % 2)), "flat")
    xs = np.linspace(-6, 40, 13 if low else 24)
    hs = [10.0 + 1.3 * math.sin(i * 1.7) + r.uniform(-0.7, 0.7) for i in range(len(xs))]
    for i in range(len(xs) - 1):
        m.quad((xs[i], 0, -55), (xs[i + 1], 0, -55), (xs[i + 1], hs[i + 1], -55), (xs[i], hs[i], -55), trees, "flat")
    # one long cloud behind them, puff by puff: white, its round tops in the sun, its foot lost in the haze
    body, lit, foot = rgb("C3D8E8"), rgb("FCFAF4"), rgb("E4E8E6")
    x, dip, k = -62.0, 15.0, 2 if low else 5
    while x < 62.0:
        w, dip2 = r.uniform(5.0, 13.0), 14.2 + r.uniform(0.0, 1.5)
        q = np.linspace(0, 1, k + 1)
        dome = 2 * np.sqrt(q * (1 - q))
        px, up = x + w * q, dip + (dip2 - dip) * q + 0.27 * w * dome
        edge = up - 0.13 * w * dome
        for i in range(k):
            for (p0, p1, q1, q0, c0, c1) in ((12.2, 12.2, edge[i + 1], edge[i], foot, body), (edge[i], edge[i + 1], up[i + 1], up[i], body, lit)):
                P = [np.array(p, float) for p in ((px[i], p0, -60), (px[i + 1], p1, -60), (px[i + 1], q1, -60), (px[i], q0, -60))]
                m.add(P, np.tile((0.0, 0, 1), (4, 1)), [m.uv("flat", 0.5, 0.5)] * 4, [c0, c0, c1, c1], [(0, 1, 2), (0, 2, 3)])
        x, dip = x + w, dip2
    return m


ALL = dict(platform=platform, walls=walls, roof=roof, floor=floor, outside=outside)

if __name__ == "__main__":
    for name, f in ALL.items():
        print("%-12s %5d  low %5d" % (name, f().tris(), f(True).tris()))
