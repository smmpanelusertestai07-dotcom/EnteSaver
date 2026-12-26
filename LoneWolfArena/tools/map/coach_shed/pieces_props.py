"""COACH SHED: the things that stand in the hall and give cover. Each is built round the middle of the floor under its
solid box (x along the hall, y up, z to the south) and fills that box: nothing stands out of it by more than 5 cm, and
where a thing is open in real life (a rack, a bogie) a dark sheet closes it, because the server's box is closed."""
import math

import numpy as np

from shedlib import BLUE_DK, BRICK, BRICK_DK, CLAY, CREAM, CREAM_DK, HARBOUR, IRON, LIGHT, PALE_BLUE, SLATE, STEEL, STEEL_DK, Mesh, mix, rgb, rot, side

WOOD = rgb("BC996F")
WOOD_DK = rgb("967450")
SLEEPER = rgb("96826A")
DARK = rgb("4F5862")
JUTE = rgb("C2AF8A")


# ------------------------------------------------------------------ wheels

def wheel_face(m, at, out, r, n=12):
    """One side of a rail wheel standing in a rack: bright worn rim, rusty web, hub with a dark bore."""
    m.lathe(at, out, [(r, -0.10), (r - 0.012, 0.0), (r - 0.085, 0.0), (0.17, -0.045), (0.145, -0.004), (0.0, -0.004)], n if not m.low else 16,
            [STEEL_DK, mix(STEEL, LIGHT, 0.42), mix(BRICK_DK, STEEL, 0.40), IRON, STEEL], "steel", smooth=35)
    if not m.low:
        a = np.asarray(at, float) + np.asarray(out, float) * 0.001
        m.cyl(a, a + np.asarray(out, float) * 0.001, 0.075, 8, DARK, caps="1")


def wheel_rack(low=False):
    """Rack with sixteen wheels, two rows on each side of a closed steel wall."""
    m = Mesh("wheel_rack", low, 31)
    X, H, Z = 0.6, 2.4, 2.1
    f = PALE_BLUE
    for s in (-1, 1):
        L = "X" if s > 0 else "x"
        m.push((s * X, 0, 0), side(L))
        m.sheet((0, 0, -0.115), (1, 0, 0), (0, 1, 0), [-Z + 0.03, Z - 0.03], [0.0, 1.2, H - 0.05], tint=DARK, band="flat", fit=True, cell=1.1)
        for y in (0.07, 1.215, H - 0.05):
            m.box((0, y, -0.052), (2 * Z - 0.02, 0.13 if y < 2 else 0.10, 0.10), 0.014, f, skip="z", wear=0.4)
        for z in (-Z + 0.06, Z - 0.06):
            m.box((z, H / 2, -0.045), (0.12, H, 0.10), 0.014, f, skip="yY", wear=0.4)
        for y in (0.655, 1.80):
            for k in range(4):
                wheel_face(m, (-1.44 + 0.96 * k, y, -0.03), (0, 0, 1), 0.475, 16)
        if not m.low:
            for z in (-0.96, 0.0, 0.96):
                m.box((z, H / 2, -0.012), (0.05, H - 0.1, 0.014), 0, STEEL, skip="zyY", band="steel")
        m.pop()
    for s in (-1, 1):
        m.push((0, 0, s * Z), side("Z" if s > 0 else "z"))
        m.sheet((0, 0, -0.03), (1, 0, 0), (0, 1, 0), [-X + 0.03, X - 0.03], [0.05, 1.2, H - 0.05], tint=mix(f, LIGHT, 0.10), fit=False)
        for (y, h) in ((0.07, 0.14), (1.215, 0.12), (H - 0.05, 0.10)):
            m.box((0, y, -0.016), (2 * X - 0.22, h, 0.04), 0.012, f, skip="zxX", wear=0.4)
        for (a, b) in (((-0.48, 0.17), (0.48, 1.13)), ((-0.48, 1.31), (0.48, 2.27))):
            d = np.array([b[0] - a[0], b[1] - a[1]])
            t = math.degrees(math.atan2(d[1], d[0]))
            m.box(((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, -0.018), (np.hypot(*d), 0.07, 0.024), 0, f, R=rot("z", t), skip="zxX", band="steel")
        m.pop()
    m.sheet((-X + 0.02, H - 0.012, Z - 0.02), (1, 0, 0), (0, 0, -1), [0, X * 2 - 0.04], [0, 1.4, 2.8, Z * 2 - 0.04], tint=mix(SLATE, LIGHT, 0.2), band="tin", fit=True)
    return m


def wheel_frame(low=False):
    """A bogie on timber blocks: two axles, cast side frames with springs, boards laid on top."""
    m = Mesh("wheel_frame", low, 32)
    X, H, Z = 1.2, 1.0, 1.7
    paint = SLATE
    m.box((0, 0.46, 0), (2.02, 0.90, 2 * Z - 0.14), 0, DARK, skip="y", band="steel")            # nobody sees through it
    for z in (-1.18, 1.18):
        for s in (-1, 1):
            m.lathe((s * 1.00, 0.49, z), (s, 0, 0), [(0.36, -0.10), (0.47, -0.10), (0.475, 0.08), (0.39, 0.10), (0.13, 0.055), (0.0, 0.06)], 16,
                    [STEEL_DK, mix(STEEL, LIGHT, 0.30), mix(STEEL, LIGHT, 0.40), mix(BRICK_DK, STEEL, 0.40), IRON], "steel", smooth=50)
    # the cross beam with its round plate, boards on both sides of it
    m.box((0, 0.86, 0), (2 * X - 0.06, 0.24, 0.72), 0.03, paint, skip="y", band="steel", wear=0.4)
    m.cyl((0, 0.97, 0), (0, H + 0.012, 0), 0.30, 16, mix(STEEL, LIGHT, 0.2), caps="1", ch=0.012)
    m.cyl((0, H + 0.01, 0), (0, H + 0.02, 0), 0.11, 10, STEEL_DK, caps="1")
    for s in (-1, 1):
        for k in range(4 if not m.low else 1):
            w = 0.31 if not m.low else 1.24
            z = s * (0.36 + w * (k + 0.5))
            m.box((m.rng.uniform(-0.015, 0.015), H - 0.036, z), (1.95, 0.05, w - 0.014), 0, m.vary(WOOD, 0.08), "timber" if not m.low else "planks", skip="y")
    for s in (-1, 1):
        L = "X" if s > 0 else "x"
        m.push((s * X, 0, 0), side(L))
        m.prism([(-Z + 0.02, 0.70), (-1.50, 0.70), (-1.36, 0.76), (-1.00, 0.76), (-0.86, 0.66), (-0.56, 0.40), (0.56, 0.40), (0.86, 0.66), (1.00, 0.76),
                 (1.36, 0.76), (1.50, 0.70), (Z - 0.02, 0.70), (Z - 0.02, 0.955), (0.62, 0.985), (-0.62, 0.985), (-Z + 0.02, 0.955)],
                (0, 0, -0.24), (1, 0, 0), (0, 1, 0), 0.225, paint, "steel", caps="1")
        for z in (-1.18, 1.18):
            m.box((z, 0.56, -0.045), (0.30, 0.42, 0.11), 0.02, IRON, skip="z", band="steel", wear=0.4)
            m.cyl((z, 0.49, 0.005), (z, 0.49, 0.03), 0.10, 10, mix(IRON, LIGHT, 0.25), caps="1", ch=0.010)
            if not m.low:
                for q in (-0.235, 0.235):
                    m.cyl((z + q, 0.52, -0.045), (z + q, 0.77, -0.045), 0.05, 7, STEEL, caps="")
        for i in range(1 if m.low else 4):
            m.box((0, 0.64 - 0.055 * i, 0.004), (0.94 - 0.18 * i, 0.045, 0.03), 0, mix(STEEL_DK, LIGHT, 0.15), skip="z", band="steel")
        for z in (-0.52, 0.52):
            m.box((z, 0.15, -0.04), (0.42, 0.30, 0.08), 0.018, SLEEPER, skip="zy", band="timber", wear=0.25)
        m.pop()
        m.push((0, 0, s * Z), side("Z" if s > 0 else "z"))
        m.box((0, 0.8125, -0.05), (2 * X - 0.02, 0.265, 0.10), 0.02, paint, skip="z", band="steel", wear=0.4)
        m.box((0, 0.17, -0.04), (1.30, 0.34, 0.08), 0.016, SLEEPER, skip="zy", band="timber", wear=0.25)
        m.box((0, 0.52, -0.045), (0.9, 0.12, 0.05), 0.012, IRON, skip="z", band="steel")
        m.pop()
    return m


# ------------------------------------------------------------------ timber

def sleepers(low=False):
    """A stack of old sleepers, one layer along, one across, a little uneven."""
    m = Mesh("sleepers", low, 33)
    X, H, Z = 0.8, 2.4, 2.0
    n = 10
    h = H / n
    r = m.rng
    m.box((0, H / 2 - 0.02, 0), (2 * X - 0.17, H - 0.05, 2 * Z - 0.17), 0, DARK, skip="y", band="flat")
    for i in range(n):
        y = h * (i + 0.5)
        t = lambda: m.vary(mix(SLEEPER, CLAY, r.choice([0.0, 0.0, 0.25])), 0.09)          # noqa: E731
        if i % 2 == 0:                                   # along z: its side to the lanes, its ends to north and south
            for s in (-1, 1):
                o = r.uniform(-0.02, 0.012)
                m.box((s * (X - 0.13 + o), y, r.uniform(-0.012, 0.012)), (0.26, h - 0.012, 2 * Z - 0.03), 0.016, t(), "timber", skip=("X" if s < 0 else "x"),
                      bands={"z": "endgrain", "Z": "endgrain"}, wear=0.2)
            for s in (-1, 1):
                for x in (-0.405, -0.135, 0.135, 0.405) if not m.low else ():
                    m.box((x, y, s * (Z - 0.09 + r.uniform(-0.025, 0.012))), (0.255, h - 0.014, 0.16), 0, t(), "endgrain", skip="xXyY" + ("z" if s > 0 else "Z"))
                if m.low:
                    m.box((0, y, s * (Z - 0.09)), (1.07, h - 0.014, 0.16), 0, t(), "endgrain", skip="xXyY" + ("z" if s > 0 else "Z"))
        else:
            for s in (-1, 1):
                m.box((0, y, s * (Z - 0.13 + r.uniform(-0.02, 0.012))), (2 * X - 0.03, h - 0.012, 0.26), 0.016, t(), "timber", skip=("z" if s > 0 else "Z"),
                      bands={"x": "endgrain", "X": "endgrain"}, wear=0.2)
            for s in (-1, 1):
                z = -Z + 0.27
                while z < Z - 0.30:
                    k = r.choice([1, 1, 2, 3]) if not m.low else 5
                    k = min(k, int(round((Z - 0.27 - z) / 0.25)))
                    w = 0.2476 * k
                    m.box((s * (X - 0.09 + r.uniform(-0.035, 0.012)), y, z + w / 2), (0.16, h - 0.014, w - 0.008), 0, t(), "endgrain",
                          skip="zZyY" + ("x" if s > 0 else "X"), u0=0.25 * r.randrange(16))
                    z += w
    for k in range(8 if not m.low else 3):
        w = 2 * Z / (8 if not m.low else 3)
        m.box((0, H - 0.005, Z - w * (k + 0.5)), (2 * X - 0.05, 0.03, w - 0.012), 0, m.vary(SLEEPER, 0.10), "timber")
    return m


def crate_side(m, x0, x1, y0, y1, tint, boards=4, post=0.10, proud=0.02):
    """The boarded side of a strong crate, in the frame of its face: boards with gaps, a post at each end, a rail."""
    h = (y1 - y0) / boards
    m.sheet((0, 0, -0.03), (1, 0, 0), (0, 1, 0), [x0 + 0.02, x1 - 0.02], [y0, y1], tint=DARK, band="flat", fit=True)
    for i in range(boards):
        m.box(((x0 + x1) / 2, y0 + h * (i + 0.5), -0.016), (x1 - x0 - 0.02, h - 0.022, 0.03), 0, m.vary(tint, 0.07), "timber", skip="z")
    n = 2 if x1 - x0 < 1.6 else 3
    for k in range(n):
        x = x0 + post / 2 + (x1 - x0 - post) * k / (n - 1)
        m.box((x, (y0 + y1) / 2, proud / 2), (post, y1 - y0, proud), 0.010, mix(tint, WOOD_DK, 0.35), "timber", skip="z", turn="Z", wear=0.35)


def deck_load(low=False):
    """A long crate of axle boxes on the open wagon."""
    m = Mesh("deck_load", low, 34)
    X, H, Z = 1.5, 1.0, 0.6
    for (L, at, w) in (("Z", (0, 0, Z), X), ("z", (0, 0, -Z), X), ("X", (X, 0, 0), Z), ("x", (-X, 0, 0), Z)):
        m.push(at, side(L))
        crate_side(m, -w + (0.02 if L in "xX" else 0), w - (0.02 if L in "xX" else 0), 0.0, 0.84, WOOD, 4)
        m.pop()
    m.sheet((-X + 0.03, 0.836, Z - 0.03), (1, 0, 0), (0, 0, -1), [0, 2 * X - 0.06], [0, 2 * Z - 0.06], tint=DARK, band="flat", fit=True)
    # boards between the axle boxes, as in a real crate: nobody looks through
    m.box((0, 0.88, 0), (2 * X - 0.10, 0.17, 0.03), 0, WOOD_DK, "timber", skip="y")
    for x in (-0.97 + 0.485, 0.0, 0.97 - 0.485) if not m.low else (0.0,):
        for z in (-0.29, 0.29):
            m.box((x, 0.88, z), (0.03, 0.17, 0.56), 0, WOOD_DK, "timber", skip="y")
    for i in range(6):
        for k in range(2):
            x, z = -1.21 + 0.485 * i, -0.27 + 0.54 * k
            o = m.rng.uniform(-0.015, 0.0)
            m.box((x, 0.90 + o, z), (0.42, 0.20, 0.44), 0.03, m.vary(IRON if (i + k) % 3 else mix(BRICK_DK, IRON, 0.4), 0.08), "steel", skip="y", wear=0.3)
            if not m.low:
                m.cyl((x, 0.99 + o, z), (x, 1.02 + o, z), 0.12, 8, STEEL, caps="1")
    return m


def trolley(low=False):
    """A flat hand trolley, loaded: a crate and three sacks; its handle stands up."""
    m = Mesh("trolley", low, 35)
    X, H, Z = 1.0, 1.0, 0.5
    m.box((0, 0.36, 0), (2 * X, 0.09, 2 * Z), 0.014, WOOD_DK, "planks", wear=0.35)
    m.box((0, 0.16, 0), (2 * X - 0.12, 0.31, 2 * Z - 0.12), 0, DARK, "steel", skip="yY")
    for x in (-0.70, 0.70):
        for s in (-1, 1):
            m.lathe((x, 0.17, s * (Z - 0.10)), (0, 0, s), [(0.17, -0.02), (0.17, 0.08), (0.12, 0.095), (0.11, 0.075), (0.0, 0.08)], 12,
                    [rgb("2B2C2C"), rgb("343635"), CLAY, CLAY], "steel", smooth=50)
    m.push((-0.40, 0.405, 0))
    for (L, at, w) in (("Z", (0, 0, Z - 0.03), 0.55), ("z", (0, 0, -Z + 0.03), 0.55), ("X", (0.55, 0, 0), Z - 0.03), ("x", (-0.55, 0, 0), Z - 0.03)):
        m.push(at, side(L))
        crate_side(m, -w, w, 0.0, 0.58, mix(WOOD, CLAY, 0.4), 3, 0.09)
        m.pop()
    m.box((0, 0.5805, 0), (1.10, 0.027, 2 * Z - 0.06), 0, m.vary(WOOD), "planks")
    m.pop()
    m.box((0.49, 0.66, 0), (0.82, 0.54, 2 * Z - 0.24), 0, mix(JUTE, DARK, 0.45), "jute", skip="y")       # no gap between them
    for i in range(3):
        o = m.rng.uniform(-0.012, 0.012)
        sack(m, (0.58 + o, 0.405 + 0.098 + 0.194 * i, 0), (0.76, 0.205, 2 * Z - 0.05), m.vary(JUTE, 0.06), fine=True)
    for z in (-0.36, 0.36):
        m.cyl((-X + 0.025, 0.36, z), (-X + 0.025, 0.97, z), 0.022, 6, STEEL, caps="")
    m.cyl((-X + 0.025, 0.965, -0.40), (-X + 0.025, 0.965, 0.40), 0.026, 6, STEEL, caps="01")
    return m


def sack(m, c, s, tint, R=None, band="jute", skip="", fine=False):
    """A filled sack: a box whose sides swell and whose corners are drawn in."""
    c, h = np.asarray(c, float), np.asarray(s, float) / 2
    nx, ny = (3, 2) if m.low or not fine else (5, 3)
    P = []
    for j in range(ny + 1):
        v = -1 + 2 * j / ny
        ring = []
        k = math.sqrt(max(0.0, 1 - abs(v) ** 3 * 0.62))
        for i in range(4 * nx):
            e, t = divmod(i, nx)
            t = -1 + 2 * t / nx
            q = [(1, -t), (-t, -1), (-1, t), (t, 1)][e]
            r = 1 - 0.10 * (abs(q[0] * q[1]) ** 3)
            ring.append(np.array([q[0] * r * k * h[0], v * h[1], q[1] * r * k * h[2]]))
        P.append(ring)
    m.push(c, R)
    m.loft(P, tint, band)
    for (ring, up) in ((P[-1], 1), (P[0], -1)):
        if (up > 0 and "Y" in skip) or (up < 0 and "y" in skip):
            continue
        m.fan(ring if up > 0 else ring[::-1], mix(tint, LIGHT, 0.06), band)
    m.pop()


# ------------------------------------------------------------------ steel things

def bin_box(m, c, tint, lid, ribs=3):
    """A pressed steel parts bin, 1.2 m each way: rims, ribs, skids, a small plate for its paper."""
    a = 0.6
    m.push(c)
    m.box((0, a, 0), (2 * a - 0.07, 2 * a - 0.02, 2 * a - 0.07), 0.02, tint, skip="yY", wear=0.2)
    for (y, h, d) in ((2 * a - 0.055, 0.11, 0.0), (0.155, 0.09, 0.012), (0.62, 0.05, 0.02)):
        m.box((0, y, 0), (2 * a - d, h, 2 * a - d), 0.016, mix(tint, STEEL_DK, 0.12), wear=0.4,
              tints={"Y": lid})
    for L, at in (("Z", (0, 0, a)), ("z", (0, 0, -a)), ("X", (a, 0, 0)), ("x", (-a, 0, 0))):
        m.push(at, side(L))
        for k in range(ribs):
            x = -0.36 + 0.72 * k / (ribs - 1)
            for (y0, y1) in ((0.20, 0.595), (0.645, 1.09)):
                m.box((x, (y0 + y1) / 2, -0.022), (0.10, y1 - y0, 0.032), 0, mix(tint, LIGHT, 0.05), skip="z")
        for x in (-0.42, 0.42):
            m.box((x, 0.05, -0.05), (0.18, 0.12, 0.10), 0.012, IRON, "steel", skip="zy")
        m.sheet((0, 0, -0.07), (1, 0, 0), (0, 1, 0), [-a + 0.07, a - 0.07], [0, 0.12], tint=DARK, band="flat", fit=True)
        m.pop()
    m.pop()


def bins(low=False):
    """Two bins one on the other, a third one beside them as a step."""
    m = Mesh("bins", low, 36)
    bin_box(m, (0, 0, 0), SLATE, SLATE)
    bin_box(m, (0, 1.2, 0), mix(CLAY, SLATE, 0.25), mix(STEEL, LIGHT, 0.2))
    bin_box(m, (1.2, 0, 0), PALE_BLUE, mix(STEEL, LIGHT, 0.2))
    return m


def cupboards(low=False):
    """Four steel cupboards side by side, doors to both sides of the platform."""
    m = Mesh("cupboards", low, 37)
    X, H, Z = 0.5, 2.8, 1.6
    base = mix(PALE_BLUE, SLATE, 0.35)
    m.box((0, H / 2, 0), (2 * X - 0.06, H - 0.01, 2 * Z - 0.02), 0.012, mix(base, STEEL_DK, 0.55), skip="y", tints={"Y": mix(base, LIGHT, 0.12)}, wear=0.3, cell=1.5)
    m.box((0, 0.06, 0), (2 * X - 0.02, 0.12, 2 * Z - 0.01), 0.012, STEEL_DK, "steel", skip="yY")
    m.box((0, H - 0.05, 0), (2 * X, 0.10, 2 * Z), 0.018, base, wear=0.45, cell=1.6)
    tones = [base, mix(base, LIGHT, 0.10), mix(base, BRICK_DK, 0.32), mix(base, CREAM_DK, 0.42)]
    for s, order in ((-1, (0, 1, 3, 0)), (1, (1, 0, 2, 1))):
        m.push((s * X, 0, 0), side("X" if s > 0 else "x"))
        for k in range(4):
            x = -Z + 0.8 * (k + 0.5)
            t = m.vary(tones[order[k]], 0.03)
            for (y0, y1) in ((0.145, 1.85), (1.89, 2.68)):
                m.box((x, (y0 + y1) / 2, -0.014), (0.75, y1 - y0, 0.032), 0.012, t, skip="z", wear=0.4)
                yy = y1 - 0.18
                for i in range(0 if m.low else 3):
                    m.box((x, yy - 0.055 * i, 0.003), (0.34, 0.018, 0.006), 0, mix(t, STEEL_DK, 0.75), "flat", skip="zxX")
            m.box((x + 0.27, 1.02, 0.014), (0.045, 0.22, 0.03), 0.010, mix(STEEL, LIGHT, 0.3), "steel", skip="z")
            m.box((x + 0.27, 2.10, 0.010), (0.045, 0.10, 0.02), 0, mix(STEEL, LIGHT, 0.3), "steel", skip="z")
        m.pop()
    return m


def tool_rack(low=False):
    """Shelves with tool boxes, cans, coils and crates; closed in the middle."""
    m = Mesh("tool_rack", low, 38)
    X, H, Z = 0.6, 2.4, 1.5
    r = m.rng
    frame = mix(SLATE, BLUE_DK, 0.3)
    levels = [0.10, 0.66, 1.22, 1.78, H]
    for s in (-1, 1):
        m.push((s * X, 0, 0), side("X" if s > 0 else "x"))
        m.sheet((0, 0, -0.17), (1, 0, 0), (0, 1, 0), [-Z + 0.05, -0.5, 0.5, Z - 0.05], [0.0, 1.2, H - 0.04], tint=DARK, band="flat", fit=True)
        for y in levels:
            m.box((0, y - 0.035, -0.10), (2 * Z, 0.07, 0.20), 0.012, frame, "steel", skip="z", wear=0.45)
        m.sheet((0, 0, -0.03), (1, 0, 0), (0, 1, 0), [-Z + 0.05, Z - 0.05], [0.0, 0.04], tint=DARK, band="flat", fit=True)
        for z in (-Z + 0.04, -0.5, 0.5, Z - 0.04):
            m.box((z, H / 2, -0.10), (0.07, H - 0.02, 0.19), 0.012, frame, "steel", skip="zyY", wear=0.45)
        kinds = ["chest", "crates", "cans", "coil", "jacks", "crates", "chest", "sacks", "cans", "chest", "crates", "jacks"]
        r.shuffle(kinds)
        for b in range(3):
            for l in range(4):
                fill_shelf(m, kinds[b * 4 + l], -1.0 + b, levels[l], 0.49)
        m.pop()
    for s in (-1, 1):
        m.push((0, 0, s * Z), side("Z" if s > 0 else "z"))
        m.sheet((0, 0, -0.012), (1, 0, 0), (0, 1, 0), [-X + 0.03, X - 0.03], [0.03, 1.2, H - 0.03], tint=mix(frame, LIGHT, 0.14))
        for x in (-X + 0.045, X - 0.045):
            m.box((x, H / 2, 0.0), (0.09, H, 0.04), 0.012, frame, "steel", skip="zyY", wear=0.45)
        m.box((0, 1.2, 0.0), (2 * X - 0.18, 0.09, 0.03), 0, frame, "steel", skip="z")
        m.pop()
    m.box((0, H - 0.008, 0), (2 * X - 0.03, 0.04, 2 * Z - 0.03), 0, mix(frame, LIGHT, 0.2), "tin", skip="y")
    return m


def fill_shelf(m, kind, x, y, h):
    """Things on one shelf field, 0.9 m wide, their fronts just behind the solid box' face."""
    r = m.rng
    if kind == "chest":
        t = r.choice([BRICK_DK, HARBOUR, mix(BLUE_DK, SLATE, 0.4)])
        m.box((x - 0.05, y + 0.17, -0.09), (0.70, 0.34, 0.16), 0.016, t, skip="zy", wear=0.45)
        m.box((x - 0.05, y + 0.26, -0.005), (0.72, 0.03, 0.02), 0, mix(t, STEEL_DK, 0.4), "steel", skip="z")
        m.box((x - 0.05, y + 0.38, -0.10), (0.26, 0.04, 0.05), 0, STEEL, "steel", skip="z")
    elif kind == "crates":
        for k in range(2):
            w = 0.41
            m.box((x - 0.225 + 0.45 * k, y + 0.15 + 0.02 * k, -0.09), (w, 0.30 + 0.04 * k, 0.17), 0.012, m.vary(mix(WOOD, CLAY, 0.3 * k), 0.08), "timber", skip="zy", wear=0.25)
            m.box((x - 0.225 + 0.45 * k, y + 0.17, 0.0), (w + 0.01, 0.05, 0.012), 0, WOOD_DK, "timber", skip="z")
    elif kind == "cans":
        for k in range(3):
            t = [CREAM_DK, SLATE, BRICK_DK][(k + int(x + 2)) % 3]
            m.cyl((x - 0.29 + 0.29 * k, y, -0.115), (x - 0.29 + 0.29 * k, y + 0.34 - 0.05 * (k % 2), -0.115), 0.12, 9, m.vary(t, 0.06), "paint", caps="1", cap=mix(t, STEEL_DK, 0.35))
    elif kind == "coil":
        for k in range(2):
            m.lathe((x - 0.22 + 0.44 * k, y + 0.21, -0.07), (0, 0, 1), [(0.205, -0.08), (0.20, 0.03), (0.15, 0.065), (0.095, 0.03), (0.0, -0.03)], 11,
                    [JUTE, JUTE, mix(JUTE, DARK, 0.3), DARK], "jute", smooth=60)
    elif kind == "jacks":
        for k in range(3):
            p = np.array([x - 0.28 + 0.28 * k, y, -0.09])
            m.box(p + (0, 0.04, 0), (0.2, 0.08, 0.16), 0, IRON, "steel", skip="zy")
            m.cyl(p + (0, 0.08, 0), p + (0, 0.36, 0), 0.055, 7, mix(BRICK, IRON, 0.35), caps="1", r1=0.045)
    else:
        for k in range(2):
            sack(m, (x, y + 0.085 + 0.16 * k, -0.09), (0.84 - 0.06 * k, 0.17, 0.19), m.vary(JUTE, 0.08), skip="y")


def tractor(low=False):
    """A small rail tractor, a plain box on four wheels with a cab at one end; it points along z."""
    m = Mesh("tractor", low, 39)
    X, H, Z = 1.2, 2.6, 2.3
    body, upper, rf = HARBOUR, mix(CREAM, LIGHT, 0.12), mix(SLATE, LIGHT, 0.15)
    foot, belt, top = 0.60, 1.46, H - 0.10
    r = 0.10
    n = 2 if m.low else 4

    def ring(i, y, rr=r):
        out = []
        for (sx, sz, a0) in ((1, 1, 90), (1, -1, 0), (-1, -1, -90), (-1, 1, 180)):
            for k in range(n + 1):
                t = math.radians(a0 - 90 * k / n)
                q = max(rr - i, 0.0)
                e = max(i - rr, 0.0)
                out.append((sx * (X - rr) + q * math.cos(t) - sx * e, y, sz * (Z - rr) + q * math.sin(t) - sz * e))
        return out

    b = 0.014
    lines = [(foot, belt, body), (belt, top, upper)]
    for (y0, y1, t) in lines:
        # corners only; the four flat sides are sheets with their openings
        a, c = ring(b, y0), ring(b, y1)
        for q in range(4):
            i0 = q * (n + 1)
            m.loft([a[i0:i0 + n + 1], c[i0:i0 + n + 1]], t, "paint", closed=False)
    wins = {"X": [(-0.05, 0.85, 1.62, 2.28), (1.10, 1.95, 1.62, 2.28)], "x": [(-1.95, -1.10, 1.62, 2.28), (-0.85, 0.05, 1.62, 2.28)],
            "Z": [(-0.95, -0.14, 1.62, 2.28), (0.14, 0.95, 1.62, 2.28)], "z": [(-0.95, -0.14, 1.62, 2.28), (0.14, 0.95, 1.62, 2.28)]}
    for L, at, w in (("Z", (0, 0, Z), X), ("z", (0, 0, -Z), X), ("X", (X, 0, 0), Z), ("x", (-X, 0, 0), Z)):
        m.push(at, side(L))
        W = wins[L]
        xs = sorted({-w + r, w - r, *(v for h in W for v in h[:2])})
        m.sheet((0, 0, -b), (1, 0, 0), (0, 1, 0), [-w + r, w - r], [foot, belt], tint=body, fit=True, cell=1.6)
        m.sheet((0, 0, -b), (1, 0, 0), (0, 1, 0), xs, [belt, 1.62, 2.28, top], tint=upper, fit=True,
                keep=lambda x, y, W=W: not any(p < x < q and c < y < d for p, q, c, d in W))
        for (p, q, c, d) in W:
            m.sheet((0, 0, -0.045), (1, 0, 0), (0, 1, 0), [p, q], [c, d], tint=rgb("5A84A8"), band="glass", fit=True)
            m.ring(p - 0.05, q + 0.05, c - 0.05, d + 0.05, 0.055, -0.046, 0.006, STEEL_DK)
        m.box((0, belt, -0.004), (2 * w - 0.12, 0.08, 0.03), 0.012, LIGHT, skip="z", wear=0.3)
        m.box((0, foot + 0.02, -0.012), (2 * w - 0.02, 0.22, 0.05), 0.014, STEEL, "steel", skip="z", wear=0.4)
        m.sheet((0, 0, -0.05), (1, 0, 0), (0, 1, 0), [-w + 0.05, w - 0.05], [0, foot - 0.05], tint=DARK, band="flat", fit=True)
        if L in "zZ":
            # radiator slats, head lamp, foot plates of the buffers
            m.ring(-0.46, 0.46, 0.76, 1.36, 0.06, -b, 0.016, STEEL_DK)
            for i in range(2 if m.low else 6):
                h = 0.48 / (2 if m.low else 6)
                y = 0.82 + h * i
                m.quad((-0.40, y, 0.004), (0.40, y, 0.004), (0.40, y + h, -b + 0.002), (-0.40, y + h, -b + 0.002), mix(STEEL, LIGHT, 0.05), "steel")
            m.cyl((0, 1.92, -0.02), (0, 1.92, 0.03), 0.11, 12, STEEL_DK, caps="", ch=0.0)
            m.lathe((0, 1.92, -0.01), (0, 0, 1), [(0.11, 0.04), (0.09, 0.02), (0.0, 0.03)], 12, [STEEL, rgb("E9DFC2")], "flat")
            for s in (-0.78, 0.78):
                m.cyl((s, 0.62, 0.0), (s, 0.62, 0.035), 0.15, 12, IRON, caps="1", ch=0.010)
                m.box((s, 0.25, -0.02), (0.30, 0.34, 0.06), 0.014, STEEL_DK, "steel", skip="z")
            m.box((0, 0.36, -0.01), (0.34, 0.30, 0.07), 0.016, IRON, "steel", skip="z", wear=0.4)
        else:
            s = 1 if L == "X" else -1
            for z in (-1.25, 1.25):
                m.lathe((z, 0.40, -0.05), (0, 0, 1), [(0.40, 0.0), (0.385, 0.075), (0.31, 0.075), (0.30, 0.05), (0.13, 0.045), (0.0, 0.085)], 16,
                        [STEEL_DK, mix(STEEL, LIGHT, 0.35), STEEL, BRICK_DK, STEEL], ["steel", "steel", "steel", "paint", "steel"], smooth=50)
            for z in (-0.35, 0.35):
                m.box((z, 0.30, -0.015), (0.46, 0.05, 0.07), 0.010, STEEL, "steel", skip="z", wear=0.45)
            # the cab's door and the louvres over the engine
            m.ring(s * 1.52 - 0.50, s * 1.52 + 0.50, foot + 0.12, 2.36, 0.03, -b, 0.004, STEEL_DK, open_foot=True)
            m.box((s * 1.18, 1.22, 0.016), (0.04, 0.26, 0.03), 0, mix(STEEL, LIGHT, 0.4), "steel", skip="z")
            for q in (-1.55, -0.65):
                x = -s * abs(q)
                m.ring(x - 0.38, x + 0.38, 0.80, 1.36, 0.04, -b, 0.012, mix(body, STEEL_DK, 0.3))
                for i in range(0 if m.low else 5):
                    y = 0.84 + 0.096 * i
                    m.quad((x - 0.34, y, 0.010), (x + 0.34, y, 0.010), (x + 0.34, y + 0.096, -b + 0.002), (x - 0.34, y + 0.096, -b + 0.002), mix(body, LIGHT, 0.08))
        m.pop()
    seg = 2 if m.low else 3
    rings = [ring(0.10 * (1 - math.cos(a)) + b, top + 0.10 * math.sin(a) - 0.004) for a in np.radians(np.linspace(0, 90, seg + 1))]
    m.loft(rings, rf, "paint", span=0.5)
    e = X - 0.10 - b
    y = rings[-1][0][1]
    m.sheet((0, y, 0), (1, 0, 0), (0, 0, -1), [-e, e], [-Z + 0.114, 0, Z - 0.114], tint=rf)
    if not m.low:
        m.box((0, y + 0.012, -0.9), (1.5, 0.03, 1.6), 0.012, mix(rf, STEEL_DK, 0.15), skip="y", wear=0.4)
        m.cyl((0.0, y, 1.2), (0.0, y + 0.04, 1.2), 0.16, 12, STEEL_DK, caps="1", ch=0.012)
    return m


def store(low=False):
    """The closed parts store in the corner: two tin shutters to the hall, its walls two-tone like the hall's."""
    m = Mesh("store", low, 40)
    X, H, Z = 3.05, 2.6, 1.2
    cream = mix(CREAM, LIGHT, 0.1)
    m.push((0, 0, Z), side("Z"))
    doors = [(-2.72, -0.28), (0.12, 2.56)]
    xs = sorted({-X, X, *(v for d in doors for v in d)})
    m.sheet((0, 0, -0.02), (1, 0, 0), (0, 1, 0), xs, [0, 1.30, 2.14, H - 0.06], keep=lambda x, y: y > 2.14 or not any(a < x < b for a, b in doors),
            paint=lambda x, y: (HARBOUR if y < 1.3 else cream, "plaster"))
    for i, (a, b) in enumerate(doors):
        shutter(m, a, b, 0.0, 2.14, -0.045, mix(SLATE, LIGHT, 0.12) if i == 0 else mix(PALE_BLUE, LIGHT, 0.10), 0.165)
        m.ring(a - 0.07, b + 0.07, 0.0, 2.21, 0.08, -0.044, 0.014, STEEL, open_foot=True, ch=0.012)
        m.box(((a + b) / 2, 0.05, -0.012), (b - a, 0.09, 0.04), 0.012, STEEL_DK, "steel", skip="zy", wear=0.4)
        m.box(((a + b) / 2, 0.34, -0.008), (0.30, 0.05, 0.03), 0, STEEL_DK, "steel", skip="z")
    m.box((0, H - 0.05, -0.005), (2 * X, 0.10, 0.05), 0.014, WOOD_DK, "planks", skip="z", wear=0.35)
    m.box((-X + 0.05, 1.27, 0.0), (0.10, H - 0.14, 0.03), 0, WOOD_DK, "planks", skip="zyY", turn="Z")
    m.box((X - 0.05, 1.27, 0.0), (0.10, H - 0.14, 0.03), 0.012, WOOD_DK, "planks", skip="zyY", turn="Z", wear=0.35)
    m.pop()
    m.push((X, 0, 0), side("X"))
    m.sheet((0, 0, -0.02), (1, 0, 0), (0, 1, 0), [-Z, -0.1, Z], [0, 1.30, H - 0.06], paint=lambda x, y: (HARBOUR if y < 1.3 else cream, "plaster"))
    m.box((0, H - 0.05, -0.005), (2 * Z, 0.10, 0.05), 0.014, WOOD_DK, "planks", skip="z", wear=0.35)
    m.box((-Z + 0.05, 1.27, 0.0), (0.10, H - 0.14, 0.03), 0.012, WOOD_DK, "planks", skip="zyY", turn="Z", wear=0.35)
    m.box((Z - 0.05, 1.27, 0.0), (0.10, H - 0.14, 0.03), 0, WOOD_DK, "planks", skip="zyY", turn="Z")
    m.box((0, 1.30, 0.0), (2 * Z - 0.2, 0.07, 0.03), 0, WOOD_DK, "planks", skip="z")
    m.pop()
    m.sheet((-X + 0.02, H - 0.015, -Z), (0, 0, 1), (1, 0, 0), [0, 2 * Z - 0.02], [0, 2.0, 4.0, 2 * X - 0.04], tint=mix(SLATE, LIGHT, 0.28), band="tin", fit=True)
    return m


def shutter(m, x0, x1, y0, y1, z, tint, pitch=0.2, deep=0.022):
    """A roll-up door of tin slats, each a sloping and a level face (their light and dark lines are real)."""
    n = max(2, int(round((y1 - y0) / pitch)))
    if m.low:
        n = max(2, n // 3)
    h = (y1 - y0) / n
    for i in range(n):
        y = y0 + h * i
        t = m.vary(tint, 0.025)
        m.quad((x0, y, z + deep), (x1, y, z + deep), (x1, y + h * 0.82, z), (x0, y + h * 0.82, z), t, "paint")
        m.quad((x0, y + h * 0.82, z), (x1, y + h * 0.82, z), (x1, y + h, z + deep), (x0, y + h, z + deep), mix(t, STEEL_DK, 0.35), "flat")


ALL = dict(wheel_rack=wheel_rack, wheel_frame=wheel_frame, sleepers=sleepers, deck_load=deck_load, trolley=trolley, bins=bins, cupboards=cupboards,
           tool_rack=tool_rack, tractor=tractor, store=store)

if __name__ == "__main__":
    for name, f in ALL.items():
        print("%-12s %5d  low %5d" % (name, f().tris(), f(True).tris()))
