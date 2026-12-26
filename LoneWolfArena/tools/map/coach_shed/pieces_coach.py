"""COACH SHED: the two old coaches (brick red with a 1, cobalt blue with a 2). A closed half with doors, one open window,
an empty inside, and an open flat half; both on one frame with wheels. Built on side A's place in the hall's metres."""
import numpy as np

from shedlib import (BLUE, BLUE_DK, COBALT, COBALT_DK, BRICK, BRICK_DK, CREAM, CREAM_DK, GLOW, HARBOUR, IRON, LIGHT, PALE_BLUE, SLATE, STEEL, STEEL_DK,
                     Mesh, mix, rgb, side)

X0, XE, X1 = -10.0, -1.0, 5.0       # closed end, end of the closed half, end of the flat half
Z0, Z1 = 2.6, 6.0                   # platform side, lane side
DECK, HEAD, TOP = 1.2, 3.6, 4.2     # floor, ceiling, roof
ORIGIN = np.array([-2.5, 0.0, 4.3])
WOOD = rgb("BC996F")
WOOD_DK = rgb("967450")
GLASS = rgb("7FA6C4")
DARK = rgb("4F5862")


def louvre(m, x0, x1, y0, y1, z, tint, n=7, deep=0.018):
    """Slats of a closed shutter (each a sloping and a level face)."""
    if m.low:
        m.sheet((x0, y0, z), (1, 0, 0), (0, 1, 0), [0, x1 - x0], [0, y1 - y0], tint=mix(tint, STEEL_DK, 0.25), fit=True)
        return
    h = (y1 - y0) / n
    for i in range(n):
        a = y0 + h * i
        m.quad((x0, a, z + deep), (x1, a, z + deep), (x1, a + h * 0.8, z), (x0, a + h * 0.8, z), m.vary(tint), "paint", span=0.12)
        m.quad((x0, a + h * 0.8, z), (x1, a + h * 0.8, z), (x1, a + h, z + deep), (x0, a + h, z + deep), mix(tint, STEEL_DK, 0.55),
               "paint", span=0.05)


def reveal(m, x0, x1, y0, y1, depth, tint, sill=None, head=True, floor=True):
    """The inner faces of an opening through a wall: from its outer face (z 0) back to z -depth."""
    e = 0.012
    m.quad((x0, y0, -e), (x0, y0, -depth), (x0, y1, -depth), (x0, y1, -e), tint, "steel", span=0.4)
    m.quad((x1, y0, -depth), (x1, y0, -e), (x1, y1, -e), (x1, y1, -depth), tint, "steel", span=0.4)
    if head:
        m.quad((x0, y1, -depth), (x1, y1, -depth), (x1, y1, -e), (x0, y1, -e), mix(tint, STEEL_DK, 0.3), "steel", span=0.2)
    if floor:
        m.quad((x0, y0, -e), (x1, y0, -e), (x1, y0, -depth), (x0, y0, -depth), tint if sill is None else sill, "steel", span=0.2)


def body_side(m, x0, x1, holes, windows, lights, paint, accent, trim):
    """One long side of the closed half, seen from outside: x along it, y up, z out of it (0 = the solid box' face).
    holes: open doors and windows; windows: closed ones, with shutters; lights: the small upper row."""
    back = -0.012
    cut = list(holes) + [(a + 0.05, b - 0.05, c + 0.05, d - 0.05) for a, b, c, d in windows]

    def field(y0, y1, cuts, lines):
        xs = sorted({x0, x1, *(v for h in cuts for v in h[:2] if x0 < v < x1)})
        ys = sorted({y0, y1, *lines, *(v for h in cuts for v in h[2:] if y0 < v < y1)})
        m.sheet((0, 0, back), (1, 0, 0), (0, 1, 0), xs, ys, fit=False, cell=0 if m.low else 1.7, paint=lambda x, y: (paint(x, y), "paint"),
                keep=lambda x, y: not any(a < x < b and c < y < d for a, b, c, d in cuts))

    field(DECK, HEAD + 0.02, cut + [h for h in lights if h[2] < HEAD], [2.1, 3.24])
    field(HEAD + 0.02, TOP - 0.1, [h for h in lights if h[2] > HEAD], [])
    # the long mouldings: at the waist, over the windows, under the roof; a door stops them
    for (y, h, out, t) in ((2.1, 0.07, 0.014, trim), (3.24, 0.05, 0.010, trim), (HEAD + 0.02, 0.07, 0.016, accent), (DECK + 0.05, 0.09, 0.010, accent)):
        a = x0
        for (h0, h1, c, d) in sorted(holes) + [(x1, x1, 0, 9)]:
            if h1 > h0 and not c < y < d + 0.03:
                continue
            if h0 - a > 0.02:
                m.box(((a + h0) / 2, y, (out + back) / 2), (h0 - a, h, out - back), 0.010, t, skip="z", wear=0.35)
            a = h1
    for (a, b, c, d) in windows:
        m.ring(a, b, c, d, 0.06, back, 0.010, trim)
        a, b, c, d = a + 0.05, b - 0.05, c + 0.05, d - 0.05
        louvre(m, a, b, c, d, -0.044, mix(paint(0, 1.5), CREAM_DK, 0.35), n=6)
        for q in (((a, c, back), (a, c, -0.046), (a, d, -0.046), (a, d, back)), ((b, c, -0.046), (b, c, back), (b, d, back), (b, d, -0.046)),
                  ((a, c, back), (b, c, back), (b, c, -0.046), (a, c, -0.046)), ((a, d, -0.046), (b, d, -0.046), (b, d, back), (a, d, back))):
            m.quad(*q, mix(trim, STEEL_DK, 0.3), "flat")
    for (a, b, c, d) in lights:
        m.sheet((0, 0, -0.035), (1, 0, 0), (0, 1, 0), [a, b], [c, d], tint=GLASS, band="glass", fit=True)
        for (p, q, r, s) in ((a, b, c, c), (a, b, d, d)):
            up = p == a and r == c
            y = r
            m.quad((a, y, back if up else -0.035), (b, y, back if up else -0.035), (b, y, -0.035 if up else back), (a, y, -0.035 if up else back),
                   trim, "flat")
        m.quad((a, c, back), (a, c, -0.035), (a, d, -0.035), (a, d, back), accent, "flat")
        m.quad((b, c, -0.035), (b, c, back), (b, d, back), (b, d, -0.035), accent, "flat")
    for (a, b, c, d) in holes:
        door = c <= DECK + 0.01
        reveal(m, a, b, c, d, 0.2, STEEL if door else trim, sill=LIGHT if door else trim, floor=not door)
        w = 0.08
        # a worn light frame: an opening is seen from far away
        m.ring(a - w, b + w, c if door else c - w, d + w, w, back, 0.020, trim, ch=0.012, wear=0.4, open_foot=door)


def corner(m, cx, cz, a0, r, y0, y1, paint):
    """A rounded corner post of the closed half (a quarter of a round), painted like the sides."""
    n = 2 if m.low else 4
    th = np.radians(np.linspace(a0, a0 - 90, n + 1))
    ys = [y0, 2.1, 3.24, HEAD, y1]
    for c, d in zip(ys, ys[1:]):
        P, N, T = [], [], []
        for y, dn in ((c, min(1.0, d - c)), (d, 0.0)):
            for k, t in enumerate(th):
                v = np.array([np.cos(t), 0, np.sin(t)])
                P.append(np.array([cx, y, cz]) + v * r)
                N.append(v)
                T.append(m.uv("paint", 1.0 + 0.1 * k, dn))
        F = []
        for k in range(n):
            F += [(k, k + 1, n + 1 + k + 1), (k, n + 1 + k + 1, n + 1 + k)]
        m.add(P, N, T, paint(0, (c + d) / 2), F)


def wheel(m, x, y, r, z, tint, face=0.0):
    """A wheel's outer face in relief: rim, web, hub (z out of the side; z = how far the rim stands out)."""
    if m.low:
        m.lathe((x, y, -0.05), (0, 0, 1), [(r, 0.0), (r - 0.015, z + 0.05), (r - 0.10, z + 0.05), (0.0, z + 0.03)], 14,
                [STEEL_DK, mix(STEEL, LIGHT, 0.35), mix(BRICK_DK, STEEL, 0.40)], "steel", smooth=50)
        return
    m.lathe((x, y, -0.05), (0, 0, 1), [(r, 0.0), (r - 0.015, z + 0.05), (r - 0.085, z + 0.05), (r - 0.10, z + 0.030),
                                      (0.14, z + 0.026), (0.0, z + 0.055)], 16,
            [STEEL_DK, mix(STEEL, LIGHT, 0.35), STEEL, mix(BRICK_DK, STEEL, 0.40), STEEL], "steel", smooth=50)


def bogie_side(m, x, tone):
    """Two wheels with axle boxes, springs and the long side frame, all in relief before a dark plate."""
    for dx in (-1.15, 1.15):
        wheel(m, x + dx, 0.45, 0.45, 0.03, IRON)
        # axle box and its guide
        m.box((x + dx, 0.47, 0.025), (0.30, 0.34, 0.036), 0.010, tone, skip="z", band="steel", wear=0.35)
        m.box((x + dx, 0.47, 0.043), (0.17, 0.17, 0.012), 0.005, mix(tone, LIGHT, 0.25), skip="z", band="steel")
        for s in (-0.27, 0.27):
            m.cyl((x + dx + s, 0.46, 0.012), (x + dx + s, 0.74, 0.012), 0.036, 6, STEEL, caps="")
    m.prism([(-1.75, 0.70), (-1.45, 0.62), (-0.62, 0.62), (-0.42, 0.42), (0.42, 0.42), (0.62, 0.62), (1.45, 0.62), (1.75, 0.70),
             (1.75, 0.84), (-1.75, 0.84)], (x, 0, -0.03), (1, 0, 0), (0, 1, 0), 0.068, tone, "steel", caps="1")
    # the leaf spring in the middle
    for i in range(1 if m.low else 4):
        w = 0.72 - 0.15 * i
        m.box((x, 0.70 - 0.05 * i if not m.low else 0.66, 0.036), (w, 0.04 if not m.low else 0.14, 0.022), 0.006, mix(STEEL_DK, LIGHT, 0.12), skip="z", band="steel")


def underframe(m, body, body_dk):
    """The shared frame: its lane side, both ends; the platform side is never seen."""
    e = 0.05
    # the dark plate behind everything: nobody can see or shoot under the coach
    m.push((0, 0, Z1), side("Z"))
    m.sheet((0, 0, -e), (1, 0, 0), (0, 1, 0), [X0 + e, X1 - e], [0.0, 0.92], tint=DARK, band="flat", fit=True, cell=1.5)
    # the long beam under the floor, light at its upper edge
    for (a, b, t, y) in ((X0, XE, body_dk, 1.21), (XE, X1, STEEL, 1.17)):         # (it reaches the closed half's wall)
        m.box(((a + b) / 2, (0.87 + y) / 2, -0.016), (b - a, y - 0.87, 0.05), 0.012, t, skip="z", band="steel", wear=0.3, cell=1.5)
    m.box(((X0 + X1) / 2, 0.86, -0.02), (X1 - X0, 0.04, 0.09), 0.008, STEEL_DK, skip="z", band="steel")
    bogie_side(m, -7.3, SLATE)
    bogie_side(m, 2.4, SLATE)
    if not m.low:
        # between the bogies: battery boxes, an air tank, a pipe
        for (x, w) in ((-4.55, 0.9), (0.02, 0.8)):
            m.box((x, 0.58, -0.012), (w, 0.44, 0.07), 0.014, HARBOUR, skip="z", band="paint", wear=0.35)
            m.box((x, 0.60, 0.026), (w - 0.16, 0.28, 0.012), 0.005, mix(HARBOUR, LIGHT, 0.12), skip="z", band="paint")
        m.cyl((-1.35, 0.60, -0.10), (-0.62, 0.60, -0.10), 0.14, 10, mix(BRICK_DK, STEEL, 0.4), "steel", caps="01", ch=0.03)
        m.cyl((X0 + 0.5, 0.80, 0.0), (X1 - 0.5, 0.80, 0.0), 0.022, 6, STEEL_DK, caps="")
        # stake pockets of the flat half
        for x in (-0.45, 0.75, 1.95, 3.15, 4.35):
            m.box((x, 1.02, 0.022), (0.13, 0.22, 0.04), 0.008, IRON, skip="z", band="steel", wear=0.35)
    m.pop()
    m.quad((X0, DECK - 0.012, Z0 + 0.24), (X1, DECK - 0.012, Z0 + 0.24), (X1, DECK - 0.012, Z0 - 0.03), (X0, DECK - 0.012, Z0 - 0.03), DARK, "flat")     # no slit beside the platform
    for (letter, x, t, y, u) in (("x", X0, body_dk, 1.21, (-1.72, 1.7 - e)), ("X", X1, STEEL, 1.17, (e - 1.7, 1.74))):
        m.push((x, 0, (Z0 + Z1) / 2), side(letter))
        m.sheet((0, 0, -e), (1, 0, 0), (0, 1, 0), u, [0, 0.9], tint=DARK, band="flat", fit=True)
        m.box((0, (0.87 + y) / 2, -0.016), (3.4, y - 0.87, 0.05), 0.012, t, skip="z", band="steel", wear=0.3)
        m.box((0, 0.52, -0.02), (3.2, 0.16, 0.05), 0.010, STEEL_DK, skip="z", band="steel")
        for s in (-0.9, 0.9):
            # the buffers are off: only their round foot plates and bolts are left
            m.cyl((s, 1.02, 0.0), (s, 1.02, 0.03), 0.17, 12, IRON, caps="1", ch=0.008)
            m.cyl((s, 1.02, 0.02), (s, 1.02, 0.044), 0.085, 8, STEEL_DK, caps="1")
            wheel(m, s, 0.45, 0.45, 0.0, IRON)
        m.box((0, 0.98, 0.012), (0.42, 0.34, 0.05), 0.012, IRON, skip="z", band="steel", wear=0.35)
        m.box((0, 0.98, 0.036), (0.16, 0.20, 0.012), 0.004, rgb("363C42"), skip="z", band="steel")
        m.pop()


def inside(m):
    """The empty inside: boards, two-tone walls, folded racks, lamps, light spots where the seats stood."""
    a, b, c, d = X0 + 0.2, XE - 0.2, Z0 + 0.2, Z1 - 0.2
    seat = lambda x, z: (abs(z - (c + 0.45)) < 0.45 or abs(z - (d - 0.45)) < 0.45) and any(        # noqa: E731
        s < x < s + 0.95 for s in (-6.3, -4.75, -3.9)) and not (z > 4.8 and -3.6 < x)
    xs = sorted({a, b, -6.3, -5.35, -4.75, -3.9, -3.8, -2.95})
    zs = sorted({c, c + 0.9, d - 0.9, d})
    m.sheet((0, DECK, 0), (1, 0, 0), (0, 0, -1), xs, [-z for z in zs[::-1]], cell=1.1, band="planks",
            paint=lambda x, v: (mix(WOOD, LIGHT, 0.22) if seat(x, -v) else WOOD, "planks"))
    # thresholds under the doors
    for (x0, x1, z0, z1) in ((-8.4, -6.6, Z0, c), (-3.4, -1.6, d, Z1), (b, XE, 3.4, 5.2)):
        m.sheet((x0, DECK, z1), (1, 0, 0), (0, 0, -1), [0, x1 - x0], [0, z1 - z0], tint=LIGHT, band="steel", fit=True)
    # ceiling, its ribs
    m.sheet((0, HEAD, 0), (1, 0, 0), (0, 0, 1), [a, b], [c, d], tint=mix(CREAM, LIGHT, 0.3), band="paint", cell=1.4)
    for i in range(0 if m.low else 7):
        x = a + 0.7 + 1.2 * i
        m.box((x, HEAD - 0.02, (c + d) / 2), (0.06, 0.04, d - c), 0.01, CREAM, skip="Yz" + "Z", wear=0.4)
    old = m.mat
    for x in (-8.3, -5.9, -3.2):
        if not m.low:
            m.cyl((x, HEAD - 0.001, 4.3), (x, HEAD - 0.03, 4.3), 0.17, 12, STEEL_DK, caps="", r1=0.15)
        m.mat, m.noshade = GLOW, True
        m.cyl((x, HEAD - 0.029, 4.3), (x, HEAD - 0.031, 4.3), 0.15, 12, rgb("FFE9C4"), "flat", caps="1")
        m.mat, m.noshade = old, False

    def wall(letter, at, u0, u1, holes, shutters=(), racks=()):
        m.push(at, side(letter))
        xs = sorted({u0, u1, *(v for h in holes for v in h[:2])})
        ys = sorted({DECK, 2.12, HEAD, *(v for h in holes for v in h[2:])})
        keep = lambda x, y: not any(p < x < q and r < y < s for p, q, r, s in holes)          # noqa: E731
        m.sheet((0, 0, 0), (1, 0, 0), (0, 1, 0), xs, ys, keep=keep, cell=1.2,
                paint=lambda x, y: (PALE_BLUE if y < 2.12 else mix(CREAM, LIGHT, 0.2), "paint"))
        p = u0
        for (h0, h1, r, s) in sorted(holes) + [(u1, u1, 0, 9)]:
            if h1 > h0 and not (r < 2.12 < s):
                continue
            if h0 - p > 0.05:
                m.box(((p + h0) / 2, 2.12, 0.014), (h0 - p, 0.09, 0.03), 0.008, WOOD_DK, "planks", skip="z", wear=0.3)
                m.box(((p + h0) / 2, DECK + 0.05, 0.010), (h0 - p, 0.10, 0.02), 0.006, WOOD_DK, "planks", skip="zy", wear=0.3)
            p = h1
        for (p, q) in shutters:
            m.ring(p, q, 2.2, 3.1, 0.06, 0.0, 0.03, WOOD_DK, "planks")
            louvre(m, p + 0.06, q - 0.06, 2.26, 3.04, 0.004, mix(WOOD, CREAM_DK, 0.3), n=7, deep=0.016)
        for (p, q) in racks:
            # the luggage racks are folded up against the wall
            if m.low:
                m.box(((p + q) / 2, 3.31, 0.018), (q - p, 0.28, 0.012), 0, STEEL_DK, skip="z", band="steel")
                continue
            for y in (3.18, 3.44):
                m.cyl((p, y, 0.028), (q, y, 0.028), 0.016, 6, STEEL, caps="01")
            n = int((q - p) / 0.16)
            for i in range(n + 1):
                x = p + (q - p) * i / max(n, 1)
                m.box((x, 3.31, 0.022), (0.018, 0.27, 0.012), 0.0, STEEL_DK, skip="zyY", band="steel")
            for x in (p + 0.12, q - 0.12):
                m.box((x, 3.31, 0.026), (0.05, 0.36, 0.036), 0.008, IRON, skip="z", band="steel")
        m.pop()

    # seen from inside: the lane side looks north, the platform side south
    wall("z", (0, 0, d), -b, -a, [(1.6, 3.4, DECK, 3.3), (6.6, 8.2, 2.2, 3.1)], [(3.62, 4.85), (4.95, 6.18), (8.45, 9.6)], [(3.7, 6.2)])
    wall("Z", (0, 0, c), a, b, [(-8.4, -6.6, DECK, 3.3)], [(-6.3, -5.55), (-4.8, -3.65), (-3.5, -2.35)], [(-4.8, -2.4)])
    wall("X", (a, 0, 0), -d, -c, [], [], [])
    wall("x", (b, 0, 0), c, d, [(3.4, 5.2, DECK, 3.3)], [], [])
    # a closed inner door in the end wall
    m.push((a, 0, 4.3), side("X"))
    m.ring(-0.5, 0.5, DECK, 3.25, 0.08, 0.0, 0.035, WOOD_DK, "planks", open_foot=True)
    m.box((0, 2.2, 0.008), (0.84, 1.86, 0.02), 0.0, mix(WOOD, BRICK_DK, 0.25), "planks", skip="z", turn="Z")
    m.box((0.30, 2.15, 0.028), (0.05, 0.16, 0.03), 0.006, STEEL, skip="z", band="steel")
    m.pop()


def half_wall(m):
    """The half wall inside: a wooden wall with a cupboard door on each side and a rounded post at its free end."""
    x0, x1, z0, z1 = -5.45, -4.95, Z0 + 0.2, 4.3
    for letter, x in (("x", x0), ("X", x1)):
        m.push((x, 0, 0), side(letter))
        a, b = (z0, z1 - 0.10) if letter == "x" else (-(z1 - 0.10), -z0)
        m.sheet((0, 0, 0), (1, 0, 0), (0, 1, 0), [a, b], [DECK, 2.12, HEAD], cell=0.8,
                paint=lambda u, y: (PALE_BLUE if y < 2.12 else mix(CREAM, LIGHT, 0.2), "paint"))
        m.box(((a + b) / 2, 2.12, 0.012), (b - a, 0.09, 0.028), 0.008, WOOD_DK, "planks", skip="z", wear=0.3)
        m.box(((a + b) / 2, DECK + 0.05, 0.010), (b - a, 0.10, 0.02), 0.006, WOOD_DK, "planks", skip="zy", wear=0.3)
        m.ring((a + b) / 2 - 0.42, (a + b) / 2 + 0.42, 2.3, 3.2, 0.05, 0.0, 0.03, STEEL)
        m.box(((a + b) / 2, 2.75, 0.014), (0.70, 0.76, 0.014), 0.006, SLATE, "paint", skip="z", wear=0.35)
        m.box(((a + b) / 2 + 0.24, 2.72, 0.028), (0.04, 0.14, 0.02), 0.005, STEEL_DK, "steel", skip="z")
        m.pop()
    m.box(((x0 + x1) / 2, (DECK + HEAD) / 2, z1 - 0.05), (x1 - x0 + 0.03, HEAD - DECK, 0.12), 0.03, WOOD_DK, "planks", skip="yY", turn="xXZ", wear=0.35)


def roof(m, tint, accent):
    """The roof over the closed half: rounded edges, seams, nearly flat (it can be stood on)."""
    r = 0.1
    seg = 2 if m.low else 3
    rc = 0.09
    nc = 2 if m.low else 4

    def ring(inset, y):
        out = []
        for (cx, cz, a0) in ((XE - rc, Z1 - rc, 90), (XE - rc, Z0 + rc, 0), (X0 + rc, Z0 + rc, -90), (X0 + rc, Z1 - rc, 180)):
            for k in range(nc + 1):
                t = np.radians(a0 - 90 * k / nc)
                q = max(rc - inset, 0.0)
                sx, sz = np.sign(cx - (X0 + XE) / 2), np.sign(cz - (Z0 + Z1) / 2)
                extra = max(inset - rc, 0.0)
                out.append((cx + q * np.cos(t) - sx * extra, y, cz + q * np.sin(t) - sz * extra))
        return out

    rings = [ring(r * (1 - np.cos(a)) + 0.012, TOP - r + r * np.sin(a) - 0.004) for a in np.radians(np.linspace(0, 90, seg + 1))]
    m.loft(rings, tint, "paint", span=0.5)
    top = rings[-1]
    y = top[0][1]
    x0, x1 = min(p[0] for p in top), max(p[0] for p in top)
    z0, z1 = min(p[2] for p in top), max(p[2] for p in top)
    m.sheet((0, y, 0), (1, 0, 0), (0, 0, -1), [x0, *np.linspace(X0 + 0.9, XE - 0.9, 9), x1], [-z1, z0 * 0 - 4.3, -z0], band="paint", fit=False,
            paint=lambda u, v: (m.vary(tint, 0.03), "paint"), cell=1.8)
    for x in np.linspace(X0 + 0.9, XE - 0.9, 5 if m.low else 9):
        m.box((x, y + 0.008, 4.3), (0.06, 0.024, z1 - z0 - 0.02), 0, mix(tint, LIGHT, 0.25), skip="y", band="steel")
    if not m.low:
        for z in (3.55, 5.05):
            m.box(((X0 + XE) / 2, y + 0.012, z), (7.6, 0.03, 0.34), 0.008, WOOD, "planks", skip="y", wear=0.3)


def deck(m):
    """The open flat half: boards across, a light worn edge all round."""
    w = 0.14
    m.sheet((0, DECK, 0), (0, 0, 1), (1, 0, 0), [Z0 + w, Z1 - w], list(np.arange(XE, X1 - w + 0.01, 0.8)) + [X1 - w], band="planks", fit=False, cell=1.2,
            paint=lambda z, x: (m.vary(WOOD, 0.05), "planks"))
    e = 0.006
    for (x0, x1, z0, z1) in ((XE, X1, Z0, Z0 + w), (XE, X1, Z1 - w, Z1), (X1 - w, X1, Z0 + w, Z1 - w)):
        m.box(((x0 + x1) / 2, DECK - 0.06 + e, (z0 + z1) / 2), (x1 - x0, 0.12, z1 - z0), 0.012, mix(CREAM, LIGHT, 0.3), "concrete", skip="y", cell=1.5)
    if not m.low:
        for x in (0.4, 2.0, 3.6):
            for z in (Z0 + 0.32, Z1 - 0.32):
                m.cyl((x, DECK - 0.001, z), (x, DECK + 0.012, z), 0.07, 8, STEEL_DK, caps="1")


def side_ramp(m):
    """The wooden ramp to the lane-side door."""
    a, b = -3.4, -1.6
    y0, y1, z0, z1 = 0.0, DECK, 8.6, Z1
    n = np.array([0, (z0 - z1), (y1 - y0)]) / np.hypot(z0 - z1, y1 - y0)
    up = np.array([0, y1 - y0, z1 - z0]) / np.hypot(z0 - z1, y1 - y0)
    ln = np.hypot(z0 - z1, y1 - y0)
    rows = 5 if m.low else 14
    m.sheet((a + 0.10, y0, z0), (1, 0, 0), up, [0, b - a - 0.2], list(np.linspace(0, ln, 4)), band="planks", fit=False, cell=0.8,
            paint=lambda u, v: (m.vary(WOOD, 0.05), "planks"))
    for i in range(rows):
        t = (i + 0.7) / rows * ln
        p = np.array([(a + b) / 2, y0, z0]) + up * t + n * 0.010
        m.box(p, (b - a - 0.24, 0.022, 0.045), 0.006, WOOD_DK, "planks", R=np.stack([np.array([1.0, 0, 0]), n, np.cross([1.0, 0, 0], n)], 1), skip="y")
    for (x0, x1, letter) in ((a, a + 0.10, "x"), (b - 0.10, b, "X")):
        # a light kerb along each side, and the closed side under it
        q = [np.array([0, y0, z0]), np.array([0, y1, z1])]
        lo, hi = q[0] + n * 0.02, q[1] + n * 0.02
        X = lambda x, p: np.array([x, p[1], p[2]])         # noqa: E731
        m.quad(X(x0, lo), X(x1, lo), X(x1, hi), X(x0, hi), mix(CREAM, LIGHT, 0.3), "concrete", span=0.1)
        m.quad(X(x1, q[0]), X(x1, q[1]), X(x1, hi), X(x1, lo), mix(CREAM, LIGHT, 0.1), "concrete", span=0.05) if letter == "x" else \
            m.quad(X(x0, q[1]), X(x0, q[0]), X(x0, lo), X(x0, hi), mix(CREAM, LIGHT, 0.1), "concrete", span=0.05)
        x = x0 if letter == "x" else x1
        ring = [(x, 0, z0), (x, 0, z1), (x, hi[1], z1), (x, lo[1], lo[2])]
        m.fan(ring[::-1] if letter == "x" else ring, STEEL, "planks")
        if not m.low:
            s = -1 if letter == "x" else 1
            for z in (7.7, 6.9, 6.25):
                h = (z0 - z) / (z0 - z1) * DECK
                m.box((x + s * 0.008, h / 2 - 0.02, z), (0.03, h - 0.04, 0.09), 0.008, STEEL_DK, "steel", skip="X" if s < 0 else "x")
        m.quad(X(x0, q[0]), X(x1, q[0]), X(x1, lo), X(x0, lo), STEEL, "steel", span=0.03)


def coach(which=1, low=False):
    body, dark = (BRICK, BRICK_DK) if which == 1 else (COBALT, COBALT_DK)
    m = Mesh("coach_%d" % which, low, seed=11)
    m.push(-ORIGIN)
    band = mix(CREAM, LIGHT, 0.15)
    trim = mix(CREAM, LIGHT, 0.5)

    def paint(solid):
        def f(x, y):
            if y < 2.1 or 3.24 < y < HEAD:
                return body
            if y > HEAD:
                return dark
            return body if any(p < x < q for p, q in solid) else band
        return f

    r = 0.09
    # lane side: the open window, the door with the ramp, a plain sheet for the big number
    m.push((0, 0, Z1), side("Z"))
    lights = [(x, x + 0.62, 3.74, 4.0) for x in np.arange(-9.62, -1.5, 0.94)]
    body_side(m, X0 + r, XE - r, [(-8.2, -6.6, 2.2, 3.1), (-3.4, -1.6, DECK, 3.3)], [(-9.72, -8.42, 2.2, 3.12)], lights, paint([(-6.45, -3.5)]), dark, trim)
    m.pop()
    # platform side: the door, two closed windows, the big number between them and the far end
    m.push((0, 0, Z0), side("z"))
    lights = [(x, x + 0.62, 3.74, 4.0) for x in np.arange(1.3, 9.2, 0.94)]
    body_side(m, -(XE - r), -(X0 + r), [(6.6, 8.4, DECK, 3.3)], [(4.95, 6.35, 2.2, 3.12), (1.25, 2.3, 2.2, 3.12)], lights, paint([(2.4, 4.85)]), dark, trim)
    m.pop()
    # the closed end
    m.push((X0, 0, 4.3), side("x"))
    body_side(m, -1.7 + r, 1.7 - r, [], [], [(-1.35, -0.75, 2.35, 3.05), (0.75, 1.35, 2.35, 3.05)], paint([(-0.6, 0.6)]), dark, trim)
    m.pop()
    # the end towards the flat half, with its door
    m.push((XE, 0, 4.3), side("X"))
    body_side(m, -1.7 + r, 1.7 - r, [(-0.9, 0.9, DECK, 3.3)], [], [], paint([]), dark, trim)
    m.pop()
    for (cx, cz, a0) in ((XE - r, Z1 - r, 90), (XE - r, Z0 + r, 0), (X0 + r, Z0 + r, -90), (X0 + r, Z1 - r, 180)):
        corner(m, cx, cz, a0, r - 0.012, DECK, TOP - 0.1, paint([]))
    underframe(m, body, dark)
    inside(m)
    half_wall(m)
    roof(m, mix(SLATE, LIGHT, 0.45), dark)
    deck(m)
    side_ramp(m)
    m.pop()
    return m


if __name__ == "__main__":
    for q in (False, True):
        print("coach low" if q else "coach", coach(1, q).tris())
