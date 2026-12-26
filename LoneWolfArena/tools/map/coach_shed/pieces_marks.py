"""COACH SHED: everything painted, spilled or rusted, as thin quads a little off the surfaces, for the whole hall in one mesh
(one draw). Numbers and short plain words only: no railway's name, no crest, no maker's sign."""
import numpy as np

from pieces_hall import LX, LZ, ROOM_SIGN, SIGN
from shedlib import CREAM, INK, LIGHT, MARIGOLD, MARK_CELLS, MARKS, PANEL, PANEL_TOP, PAPER, WHITE, Mesh, boxes, mix, rgb, rot, side

PAINT = mix(LIGHT, WHITE, 0.20)
OLD = mix(CREAM, LIGHT, 0.4)
DULL = rgb("4E5A54")
CHALK = rgb("DDD8CB")


def shade_ring(m, x0, x1, z0, z1, y, d=0.6, a=1.0, open_sides=""):
    """Soft contact shade on the floor round a footprint."""
    x, yy = MARK_CELLS["shade"][:2]
    c, inner, outer = 64.0, 13.0, 62.0
    U = [(x + c - outer) / 1024, (x + c - inner) / 1024, (x + c + inner) / 1024, (x + c + outer) / 1024]
    V = [(yy + c - outer) / 1024, (yy + c - inner) / 1024, (yy + c + inner) / 1024, (yy + c + outer) / 1024]
    X = [x0 - d, x0, x1, x1 + d]
    Z = [z0 - d, z0, z1, z1 + d]
    for i in range(3):
        for j in range(3):
            if i == 1 and j == 1:
                continue
            if (i == 0 and "x" in open_sides) or (i == 2 and "X" in open_sides) or (j == 0 and "z" in open_sides) or (j == 2 and "Z" in open_sides):
                continue
            P = [(X[i], y, Z[j + 1]), (X[i + 1], y, Z[j + 1]), (X[i + 1], y, Z[j]), (X[i], y, Z[j])]
            T = [(U[i], V[j + 1]), (U[i + 1], V[j + 1]), (U[i + 1], V[j]), (U[i], V[j])]
            m.add(P, np.tile((0.0, 1, 0), (4, 1)), T, [1, 1, 1, a], [(0, 1, 2), (0, 2, 3)], MARKS)


def strip(m, cell, a, b, y0, y1, depth, tint=WHITE, alpha=1.0, tile=8.0, flip=False):
    """A strip mark along a wall in the wall's frame, from a to b, y0 to y1."""
    m.mark(cell, ((a + b) / 2, (y0 + y1) / 2, depth), (1, 0, 0), (0, 1, 0), b - a, y1 - y0, tint, alpha, off=0.0, tile=tile)


def half(m, second):
    """The marks of one half (side A's place; the caller turns them for side B). second: this is side B."""
    low = m.low
    boxs = {b["name"]: b for b in boxes() if b["side"] == "A"}

    # ---- soft shade under everything that stands somewhere
    def foot(name, y=0.006, d=0.6, a=0.95, sides=""):
        b = boxs[name]
        c, s = b["c"], b["size"]
        shade_ring(m, c[0] - s[0] / 2, c[0] + s[0] / 2, c[2] - s[2] / 2, c[2] + s[2] / 2, y, d, a, sides)

    foot("coach_base", d=0.8)
    for n in ("tractor", "tool_rack", "wheel_rack", "frame_1", "frame_2", "sleepers", "bins", "bin_step", "store"):
        foot(n)
    foot("cupboards", 1.206, 0.4, 0.8, "z")         # (not past the platform's edge)
    foot("trolley", 1.206, 0.28, 0.8)
    foot("deck_load", 1.212, 0.18, 0.8)
    shade_ring(m, -10.0, -5.0, -2.6, 2.6, 0.006, 0.7, 0.9, "XZ")
    shade_ring(m, -12.6, -10.0, -0.4, 2.6, 0.007, 0.5, 0.6, "xX")
    shade_ring(m, -3.4, -1.6, 6.0, 8.6, 0.007, 0.5, 0.6, "zZ")
    # along the walls: the shade of the angle between floor and wall
    for (x0, x1, z0, z1, s) in ((-LX, LX, -LZ - 0.4, -LZ, "zxX"), (-LX - 0.4, -LX, -LZ, 8.0, "xzZ"), (-27.4, -27.0, 8, 14, "xzZ"), (-27.0, -21.0, 7.6, 8.0, "zxX"),
                                (-27.0, -21.0, 14.0, 14.4, "ZxX")):
        shade_ring(m, x0, x1, z0, z1, 0.005, 0.9, 0.7, s)

    # ---- north wall
    m.push((0, 0, -LZ), side("Z"))
    fields = [(-LX, -14.78), (-14.42, -13.34), (-9.46, -8.38), (-8.02, -1.98), (-1.62, 1.62), (1.98, 8.02), (8.38, 14.42), (18.04, LX)]
    for a, b in fields:
        if b - a > 1.5 or not low:
            strip(m, "panel", a, b, 0.0, PANEL_TOP, -0.024, tile=PANEL)
    if not low:
        for a, b in ((-8.0, -5.2), (2.4, 6.4), (9.2, 13.4)):
            strip(m, "leak", a, b, 2.9, 4.32, -0.022, WHITE, 0.8, 9.0)
    for i, x in enumerate((-5.0, 5.0, 11.4)):                       # (where one is: on every graphics level)
        m.text("BAY %d" % (i + (4 if second else 1)), (x, 3.12, -0.030), (1, 0, 0), (0, 1, 0), 0.75, INK, 0.9)
    if not low:
        m.text("HIGH WATER", (-5.9, 1.62, -0.030), (1, 0, 0), (0, 1, 0), 0.17, OLD, 0.85)
        m.mark("arrow", (-4.62, 1.60, -0.030), (0, -1, 0), (1, 0, 0), 0.26, 0.13, OLD, 0.85)
    for x, g in ((16.4, "36"[second]), (-11.4, "45"[second])):
        m.text(g, (x, 2.25, -0.022), (1, 0, 0), (0, 1, 0), 1.5, OLD, 0.8)
    if not low:
        for x, w in ((16.4, 2.9), (-11.4, 3.5)):
            strip(m, "rust", x - w / 2, x + w / 2, 0.55, 0.80, -0.017, WHITE, 0.5, 5.0)
    m.pop()

    # ---- west wall
    m.push((-LX, 0, 0), side("X"))
    for a, b in ((-7.7, -7.28), (-6.92, -6.42), (-2.18, 1.22), (1.58, 8.02), (8.38, 14.0)):
        if b - a > 1.5 or not low:
            strip(m, "panel", a, b, 0.0, PANEL_TOP, -0.024, tile=PANEL)
    x, y, w, _, d = SIGN
    m.text("COACH SHED", (x, y + 0.10, d), (1, 0, 0), (0, 1, 0), 1.5, PAPER)
    m.mark((918, 214, 20, 20), (x, y - 0.75, d + 0.006), (1, 0, 0), (0, 1, 0), w - 1.3, 0.12, MARIGOLD, off=0)
    m.text("2" if second else "1", (-4.3, 2.3, -0.022), (1, 0, 0), (0, 1, 0), 1.7, OLD, 0.85)
    if not low:
        for a, b, y in ((-7.0, -1.5, 8.9), (4.0, 13.5, 8.9), (-1.6, 1.2, 4.32)):
            strip(m, "leak", a, b, y - 1.5, y, -0.024, WHITE, 0.75, 9.0)
        strip(m, "rust", -6.4, -2.2, 0.55, 0.80, -0.017, WHITE, 0.5, 5.0)
    m.pop()

    # ---- start room: which coach is ours, and the way out
    m.push((-27.0, 0, 8.0), side("Z"))
    x, y, _, _, d = ROOM_SIGN
    m.text("12"[second], (x - 0.62, y, d), (1, 0, 0), (0, 1, 0), 0.9, PAPER)
    m.mark("arrow", (x + 0.36, y, d + 0.006), (1, 0, 0), (0, 1, 0), 1.10, 0.55, PAPER, off=0)
    strip(m, "panel", 0.0, 5.95, 0.0, PANEL_TOP, 0.006, tile=PANEL)
    m.pop()
    m.push((-21.0, 0, 14.0), side("z"))
    strip(m, "panel", 0.0, 6.0, 0.0, PANEL_TOP, 0.006, tile=PANEL)
    m.pop()
    m.push((-27.0, 0, 14.0), side("X"))
    strip(m, "panel", 0.0, 6.0, 0.0, PANEL_TOP, 0.006, tile=PANEL)
    m.pop()

    # ---- the coach: its number on both long sides and on the closed end
    big = "two" if second else "one"
    m.push((0, 0, 6.0), side("Z"))
    m.mark(big, (-4.98, 2.36, 0.018), (1, 0, 0), (0, 1, 0), 1.40, 2.10, PAINT, 1.0, off=0)
    if not low:
        for a, b in ((-9.9, -8.3), (-6.45, -3.6)):
            strip(m, "leak", a, b, 2.62 if a > -8 else 1.45, 3.58 if a > -8 else 2.10, -0.004, WHITE, 0.7, 6.0)
        strip(m, "rust", -9.9, -3.5, 1.24, 1.42, -0.002, WHITE, 0.55, 4.0)
        strip(m, "rust", -9.9, 4.95, 0.875, 1.02, 0.013, WHITE, 0.6, 4.0)
        m.mark("chalk_c", (-9.0, 1.72, -0.004), (1, 0.05, 0), (-0.05, 1, 0), 0.72, 0.36, CHALK, 0.8, off=0)
        m.mark("chalk_a", (0.75, 1.02, 0.024), (1, 0, 0), (0, 1, 0), 0.44, 0.22, CHALK, 0.8, off=0)
    m.pop()
    m.push((0, 0, 2.6), side("z"))
    m.mark(big, (3.62, 2.36, 0.018), (1, 0, 0), (0, 1, 0), 1.40, 2.10, PAINT, 1.0, off=0)
    if not low:
        strip(m, "leak", 2.5, 4.8, 2.62, 3.58, -0.004, WHITE, 0.7, 6.0)
        strip(m, "rust", 1.15, 6.5, 1.24, 1.42, -0.002, WHITE, 0.55, 4.0)
        strip(m, "rust", 8.5, 9.9, 1.24, 1.42, -0.002, WHITE, 0.55, 4.0)
        m.mark("chalk_b", (9.2, 1.72, -0.004), (1, 0, 0), (0, 1, 0), 0.60, 0.30, CHALK, 0.8, off=0)
    m.pop()
    m.push((-10.0, 0, 4.3), side("x"))
    m.mark(big, (0.0, 2.36, 0.018), (1, 0, 0), (0, 1, 0), 1.16, 1.74, PAINT, 1.0, off=0)
    if not low:
        strip(m, "rust", -1.6, 1.6, 1.24, 1.42, -0.002, WHITE, 0.55, 4.0)
    m.pop()

    # ---- words and numbers on the things
    m.push((-17.95, 0, -11.6), side("Z"))
    m.text("PARTS", (1.34, 2.36, -0.014), (1, 0, 0), (0, 1, 0), 0.26, DULL, 0.9, off=0)
    m.text("7" if second else "8", (-1.5, 1.22, -0.016), (1, 0, 0), (0, 1, 0), 1.25, OLD, 0.85, off=0)
    if not low:
        strip(m, "tide", -3.0, 3.0, 0.62, 1.42, -0.012, WHITE, 0.8, 9.0)
    m.pop()
    m.push((-14.9, 0, -12.8), side("X"))
    strip(m, "tide", -1.18, 1.18, 0.62, 1.42, -0.012, WHITE, 0.9, 9.0)
    m.text("KEEP DRY", (0.0, 1.88, -0.014), (1, 0, 0), (0, 1, 0), 0.26, DULL, 0.85, off=0)
    m.pop()
    if not low:
        for z, L, s in ((11.2, "Z", 1), (8.2, "z", -1)):
            m.push((-11.4, 0, z), side(L))
            m.text("TOOLS", (0.0, 1.78, -0.006), (1, 0, 0), (0, 1, 0), 0.24, OLD, 0.9, off=0)
            m.pop()
        for z, L in ((-4.7, "Z"), (-8.9, "z")):
            m.push((-12.4, 0, z), side(L))
            m.text("WHEELS", (0.0, 1.80, 0.004), (1, 0, 0), (0, 1, 0), 0.22, OLD, 0.9, off=0)
            m.pop()
        for x, L, o in ((-6.0, "x", "1234"), (-5.0, "X", "4321")):
            m.push((x, 1.2, -1.0), side(L))
            for k in range(4):
                m.text(o[k], (-1.6 + 0.8 * (k + 0.5) - 0.18, 1.45, 0.005), (1, 0, 0), (0, 1, 0), 0.24, OLD, 0.85, off=0)
            m.pop()
        for (x, y, z, L, t) in ((-19.2, 0, -2.8, "Z", "NUTS"), (-20.4, 1.2, -2.8, "Z", "BOLTS"), (-18.6, 0, -3.4, "X", "NUTS"), (-19.8, 1.2, -3.4, "X", "BOLTS"),
                                (-20.4, 1.2, -4.0, "z", "BOLTS"), (-19.2, 0, -4.0, "z", "NUTS")):
            m.push((x, y, z), side(L))
            m.text(t, (0.0, 0.86, 0.001), (1, 0, 0), (0, 1, 0), 0.20, OLD, 0.9, off=0)
            m.pop()
        for x, L in ((-17.6, "x"), (-15.2, "X")):
            m.push((x, 0, 1.9), side(L))
            m.text("T%s" % "12"[second], (-0.9 if L == "X" else 0.9, 1.92, -0.008), (1, 0, 0), (0, 1, 0), 0.52, DULL, 0.9, off=0)
            m.pop()
        m.push((-4.6, 0, 12.0), side("x"))
        m.mark("chalk_a", (0.4, 1.32, 0.014), (1, 0, 0), (0, 1, 0), 0.40, 0.20, CHALK, 0.8, off=0)
        m.pop()
        m.push((-3.0, 0, 12.0), side("X"))
        m.mark("chalk_d", (-0.6, 1.32, 0.014), (1, 0, 0), (0, 1, 0), 0.44, 0.22, CHALK, 0.8, off=0)
        m.pop()
        # the platform's side wall
        m.push((0, 0, -2.6), side("z"))
        strip(m, "tide", 5.0, 10.0, 0.42, 0.98, -0.034, WHITE, 0.9, 7.0)
        m.pop()

    # ---- on the floor: puddles by the doors and in the lanes, oil by the machines
    def spot(cell, x, z, w, h, deg, y=0.010, tint=WHITE, a=1.0):
        r = rot("y", deg)
        m.mark(cell, (x, y, z), r @ np.array([1.0, 0, 0]), r @ np.array([0, 0, -1.0]), w, h, tint, a, off=0)

    spot("puddle_a", -18.6, 9.6, 3.1, 2.1, 12)
    spot("puddle_b", -7.6, 10.4, 3.0, 2.0, -18)
    if not low:
        spot("puddle_b", -9.6, -11.6, 2.8, 1.9, 24)
        spot("puddle_a", -13.6, 12.7, 2.3, 1.5, 170)
        spot("oil", -15.9, 5.9, 1.3, 1.0, 30, 0.021)
        spot("oil", -8.6, -8.0, 1.2, 1.0, 80)
        spot("oil", -14.4, -3.2, 1.5, 1.1, 140)
        spot("oil", -3.2, -9.0, 1.1, 0.9, 10)
        spot("chalk_c", -9.2, -6.2, 0.9, 0.45, 60, 0.009, CHALK, 0.6)
        spot("chalk_b", -6.0, 8.0, 0.8, 0.4, -30, 0.009, CHALK, 0.6)
        # painted lines beside the coach: keep clear
        spot("arrow", -19.2, 12.9, 1.5, 0.75, 0, 0.009, OLD, 0.7)


def marks(low=False):
    m = Mesh("marks", low, 61)
    m.mat = MARKS
    m.noshade = True
    half(m, 0)
    m.push((0, 0, 0), rot("y", 180))
    half(m, 1)
    m.pop()
    return m


ALL = dict(marks=marks)

if __name__ == "__main__":
    print("marks", marks().tris(), "low", marks(True).tris())
