#!/usr/bin/env python3
"""MONSOON BAY, the big map: writes its files (python3 make_bay.py <folder Resources/Art/map/bay>).
bay.bytes = every shape, group, place, landing, loot spot, house, water and way of the bots; bay_ground.png = the ground seen
from above (north up); bay_map.png = the same with all that stands on it, for the small map and the map page; bay_detail.bytes
= sixteen small grey pictures (brick, planks, tiles ...).
x = west to east, z = north to south, y = up, in metres, the middle at 0, 0. A turn is a shape's yaw: from above against the
clock. Everything here is our own drawing."""
import math, os, random, struct, sys
from contextlib import contextmanager
import numpy as np
from PIL import Image, ImageDraw

R = random.Random(27)
H = dict(floor=2.0, t1=3.2, t2=4.4, t3=5.6, berm=6.8, path=8.0, bank1=9.0, bank=10.0, bridge=10.6, bed=4.4, keep=7.8, land=4.8)
SOLID, DETAIL, GROUND, LEAF, HIDDEN = 1, 2, 4, 8, 16
BOX, PRISM, POST, PALM, TREE, BANANA, BAMBOO, TUFT, WIRE, SIGN = range(10)
PLASTER, BRICK, PLANK, IRON, TILE, CONCRETE, EARTH, GRASS, ROAD, THATCH, STONE, CRATE, LEAVES, BARK, SACK, PANEL = range(16)
C = dict(clay=0x8F8069, river=0x6B7F70, cream=0xCFC4AB, slate=0x6E787C, brick=0x96685A, bottle=0x55695C, wood=0x8A6E50, dark=0x4B4038,
         teal=0x3E8C86, marigold=0xD29A3C, red=0xA5493A, white=0xDDD8C8, grey=0x8C8F8B, rust=0x8A5A44, grass=0x74864F, jute=0xA8946C, blue=0x5B7F92, bark=0x6A5745, palm=0x7A9A55, leaf=0x74955A, rice=0x8AA455, tea=0x5B8049, moss=0x6B7F70, sand=0xC2B08A, mud=0x7F6F58)
shapes, groups, places, landings, loot, houses, signs, waters = [], [('none', -1, -1)], [], [], [], [], [], []
tops, strokes, taken = [], [], []              # the ground's tops as painted from above | what is painted on them | the ground a thing stands on

# ---- frames: whatever is placed in one is moved and turned with it
TURN = (0.0, 0.0, 0.0)
def W(u, v): x, z, a = TURN; return x + u * math.cos(a) + v * math.sin(a), z - u * math.sin(a) + v * math.cos(a)
@contextmanager
def frame(u, v, a=0.0):
    global TURN
    old = TURN; x, z = W(u, v); TURN = (x, z, old[2] + a)
    try: yield
    finally: TURN = old
@contextmanager
def world(x, z, a=0.0):
    global TURN
    old = TURN; TURN = (x, z, a)
    try: yield
    finally: TURN = old
def quarter(k): return -k * math.pi / 2

def group(kind, a, b=-1):
    if (kind, a, b) not in groups: groups.append((kind, a, b))
    return groups.index((kind, a, b))
def add(t, c, h, col, layer=PLASTER, flags=SOLID, yaw=0.0, pitch=0.0, g=0):
    x, z = W(c[0], c[2])
    if t == WIRE: a, b = W(h[0], h[2]); h = (a, h[1], b)
    shapes.append((t, flags, layer, g, C.get(col, col) if isinstance(col, str) else col, (x, c[1], z), h, yaw + (TURN[2] if t != WIRE else 0.0), pitch))
def top_of(s):
    """the four corners of a box's top, seen from above"""
    t, fl, la, g, col, c, h, yaw, p = s; cy, sy, cp, sp = math.cos(yaw), math.sin(yaw), math.cos(p), math.sin(p)
    return [(c[0] + i * h[0] * cy * cp - h[1] * cy * sp + j * h[2] * sy, c[2] - i * h[0] * sy * cp + h[1] * sy * sp + j * h[2] * cy) for i, j in ((1, 1), (1, -1), (-1, -1), (-1, 1))]
def slab(x0, z0, x1, z1, top, bottom=0.0, col='clay', layer=EARTH, flags=SOLID, g=0, paint=None):
    x0, x1, z0, z1 = min(x0, x1), max(x0, x1), min(z0, z1), max(z0, z1)
    if x1 - x0 > 1e-6 and z1 - z0 > 1e-6 and top - bottom > 1e-6:
        add(BOX, ((x0 + x1) / 2, (top + bottom) / 2, (z0 + z1) / 2), ((x1 - x0) / 2, (top - bottom) / 2, (z1 - z0) / 2), col, layer, flags, g=g)
        if flags & GROUND: tops.append((top, top_of(shapes[-1]), paint or (120, 118, 84)))
def ramp(x0, z0, y0, x1, z1, y1, w, col='clay', layer=EARTH, g=0, thick=None, flags=SOLID, paint=None):
    if thick is None: thick = max(.4, min(4.4, abs(y1 - y0) * .8 + .3)) if flags & GROUND else .4        # (a way of stone or earth is a body down to the ground, planks are thin)
    run = math.hypot(x1 - x0, z1 - z0); L = math.hypot(run, y1 - y0); p = math.atan2(y1 - y0, run); yaw = math.atan2(-(z1 - z0), x1 - x0)
    up = (-math.cos(yaw) * math.sin(p), math.cos(p), math.sin(yaw) * math.sin(p))
    add(BOX, tuple(m - u * thick / 2 for m, u in zip(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), up)), (L / 2, thick / 2, w / 2), col, layer, flags, yaw, p, g)
    if flags & GROUND: tops.append(((y0 + y1) / 2, top_of(shapes[-1]), paint or (120, 118, 84)))
def drum(u, v, r, top, bottom, n, col, layer, g=0, flags=SOLID, paint=None):
    """a body with 2n sides: n boxes one walks on, each side as wide as its box"""
    b = math.pi / (2 * n)
    for i in range(n):
        with frame(u, v, i * math.pi / n): slab(-r * math.cos(b), -r * math.sin(b), r * math.cos(b), r * math.sin(b), top - .004 * i, bottom, col, layer, flags, g, paint)
def stroke(pts, rgb, alpha=255, y=2.05): strokes.append((y, [W(*p) for p in pts], rgb, alpha))
def lane(u0, v0, u1, v1, w, rgb, alpha=255, y=2.05):
    L = max(math.hypot(u1 - u0, v1 - v0), 1e-6); a, b = -(v1 - v0) / L * w / 2, (u1 - u0) / L * w / 2; stroke([(u0 + a, v0 + b), (u1 + a, v1 + b), (u1 - a, v1 - b), (u0 - a, v0 - b)], rgb, alpha, y)
def take(u, v, hw, hd, a=0.0): x, z = W(u, v); taken.append((x, z, hw, hd, TURN[2] + a))
def clear(x, z, r):
    """no thing stands nearer than r to a point of the world"""
    for tx, tz, hw, hd, a in taken:
        dx, dz = x - tx, z - tz
        if abs(dx) + abs(dz) < hw + hd + 2 * r + 8:
            p, q = dx * math.cos(a) - dz * math.sin(a), dx * math.sin(a) + dz * math.cos(a)
            if max(abs(p) - hw, 0) ** 2 + max(abs(q) - hd, 0) ** 2 < r * r: return False
    return True
def house(u, v, w, d, y, a, col, roof, rcol, floors=1, wall=PLASTER, trim='dark', spots=True):
    """w along the front, d deep, turned by a; two doors, windows; floors 2: stairs outside at its right; roof flat, gable or shed"""
    t, hh = 0.25, 2.8
    with frame(u, v, a):
        def b(x0, z0, x1, z1, y0, y1, **kw): slab(x0, z0, x1, z1, y + y1, y + y0, **kw)
        def run(along, p, q, at, y0, ops, c):                          # one wall with its openings
            def piece(a0, a1, h0, h1):
                if a1 - a0 > 0.01 and h1 - h0 > 0.01: b(*((a0, at, a1, at + t) if along else (at, a0, at + t, a1)), y0 + h0, y0 + h1, col=c, layer=wall)
            e = p
            for a0, a1, h0, h1 in sorted(ops): piece(e, a0, 0, hh); piece(a0, a1, 0, h0); piece(a0, a1, h1, hh); e = a1
            piece(e, q, 0, hh)
        for f in range(floors):
            y0 = f * (hh + 0.25); wx = min(1.4, w / 4)
            door = lambda s: (s - 0.9, s + 0.9, 0, 2.15) if f == 0 else (s - 0.8, s + 0.8, 0.9, 2.1)
            run(True, -w / 2, w / 2, d / 2 - t, y0, [door(-w / 4), (w / 4 - wx / 2, w / 4 + wx / 2, 0.95, 2.05)], col)
            run(True, -w / 2, w / 2, -d / 2, y0, [door(w / 4), (-w / 4 - wx / 2, -w / 4 + wx / 2, 0.95, 2.05)], col)
            run(False, -d / 2 + t, d / 2 - t, -w / 2, y0, [(-0.7, 0.7, 0.95, 2.05)], col)
            run(False, -d / 2 + t, d / 2 - t, w / 2 - t, y0, [(-d / 2 + 0.5, -d / 2 + 2.1, 0, 2.15)] if f else [(-0.7, 0.7, 0.95, 2.05)], col)
            if f + 1 < floors: b(-w / 2, -d / 2, w / 2, d / 2, y0 + hh, y0 + hh + 0.25, col='cream', layer=CONCRETE)
        if floors == 2:                                                 # the stairs along the short wall, a landing at the door
            ramp(w / 2 + 0.8, d / 2 + 0.4, y, w / 2 + 0.8, -d / 2 + 2.3, y + hh + 0.25, 1.5, 'cream', CONCRETE)
            b(w / 2, -d / 2 + 0.3, w / 2 + 1.6, -d / 2 + 2.35, hh + 0.05, hh + 0.25, col='cream', layer=CONCRETE)
        top = floors * (hh + 0.25) - 0.25
        o, dw = 0.02, 0.9                                               # the skirting: a band outside, open at the doors
        for s, at in ((1, -w / 4), (-1, w / 4)):
            for a0, a1 in ((-w / 2 - o, at - dw), (at + dw, w / 2 + o)): b(a0, s * d / 2 - o, a1, s * d / 2 + o, 0, 0.45, col=trim, layer=wall, flags=DETAIL)
        for s in (1, -1): b(s * w / 2 - o, -d / 2, s * w / 2 + o, d / 2, 0, 0.45, col=trim, layer=wall, flags=DETAIL)
        b(-w / 2 + t, -d / 2 + t, w / 2 - t, d / 2 - t, 0, 0.02, col='wood' if roof == 'gable' else 'cream', layer=PLANK if roof == 'gable' else CONCRETE, flags=DETAIL)
        if roof == 'gable':
            r = d / 2 + 0.6; rise = 0.52 * r
            for s in (1, -1): ramp(0, s * r, y + top - 0.25, 0, 0, y + top - 0.25 + rise + 0.05, w + 1.0, rcol, TILE if rcol in ('brick', 'red', 'rust') else IRON, thick=0.14)
            add(PRISM, (0, y + top + (rise - 0.32) / 2, 0), (w / 2, (rise - 0.32) / 2, d / 2), col, wall, 0)
            b(-w / 2, -d / 2, w / 2, d / 2, top - 0.02, top + 0.06, col='wood', layer=PLANK)
        elif roof == 'shed':
            ramp(0, d / 2 + 0.7, y + top + 0.1, 0, -d / 2 - 0.5, y + top + 1.3, w + 0.8, rcol, IRON, thick=0.12)
            b(-w / 2, -d / 2, w / 2, -d / 2 + t, top, top + 1.1, col=col, layer=wall)
            b(-w / 2, -d / 2, w / 2, d / 2, top - 0.02, top + 0.06, col='wood', layer=PLANK)
        else:
            b(-w / 2 - 0.15, -d / 2 - 0.15, w / 2 + 0.15, d / 2 + 0.15, top, top + 0.25, col=rcol, layer=CONCRETE)
            for q in ((-w / 2 - .15, -d / 2 - .15, w / 2 + .15, -d / 2 + .05), (-w / 2 - .15, d / 2 - .05, w / 2 + .15, d / 2 + .15)): b(*q, top + 0.25, top + 0.75, col=rcol, layer=CONCRETE)
        X, Z = W(0, 0); houses.append((X, y, Z, w, d, int(round(-TURN[2] / (math.pi / 2))) % 4, floors, TURN[2]))
        take(0.8 if floors == 2 else 0, 0, w / 2 + (1.0 if floors == 2 else .3), d / 2 + .4)
        for f in range(floors if spots else 0):
            for p, q in ((-w / 4 + 0.2, -d / 4), (w / 4, d / 4)) if w > 5.5 else ((0, 0),):
                X, Z = W(p, q); loot.append((X, y + f * (hh + 0.25), Z, 1 if f == 0 else 2))
def post(u, v, y0, y1, r, col, layer=CONCRETE, flags=SOLID, r1=None): add(POST, (u, (y0 + y1) / 2, v), (r, (y1 - y0) / 2, r if r1 is None else r1), col, layer, flags)
def palm(u, v, y, h=None): h = h or R.uniform(6.5, 10); add(PALM, (u, y, v), (R.uniform(2.3, 3.1), h, 0.16), 'palm', LEAVES, SOLID | LEAF, R.uniform(0, 6.28), R.uniform(-.09, .09))
def tree(u, v, y, s=1.0, col='leaf'): add(TREE, (u, y, v), (3.0 * s * R.uniform(.85, 1.15), 6.4 * s, 0.24 * s), col, LEAVES, SOLID | LEAF, R.uniform(0, 6.28))
def plant(t, u, v, y, s=1.0, col='leaf'): add(t, (u, y, v), (1.1 * s * R.uniform(.8, 1.2), (2.4 if t == BANANA else 6.0 if t == BAMBOO else 0.8) * s * R.uniform(.85, 1.2), 0), col, LEAVES, DETAIL | LEAF, R.uniform(0, 6.28))
def crate(u, v, y, s=1.1, col='wood', g=0, layer=CRATE, a=0.0):
    with frame(u, v, a): slab(-s / 2, -s / 2, s / 2, s / 2, y + s, y, col, layer, g=g); take(0, 0, s / 2, s / 2)
def sign(u, y, v, deg, w, h, text, col, ink=0xF3EBD8): x, z = W(u, v); signs.append((x, y, z, deg - math.degrees(TURN[2]), w, h, C.get(col, col), ink, text))
def stack(u, v, w, d, y, col, layer, h, a=0.0):
    """a low solid heap one takes cover behind"""
    with frame(u, v, a): slab(-w / 2, -d / 2, w / 2, d / 2, y + h, y, col, layer); take(0, 0, w / 2, d / 2)

# ---- the town: nine places behind their walls. The four corners of a place are on the crest of its wall, from the north-west
# with the clock. The middle column is moved against the outer ones: no water runs straight through the town
NAMES = ['TEA GARDEN', 'COACH YARD', 'BRICK FIELD', 'TIMBER YARD', 'MAIN MARKET', 'CHILLI YARD', 'CINEMA', 'PUMP HOUSE', 'BUS STAND']
TEA, COACH, KILN, TIMBER, MARKET, CHILLI, CINEMA, PUMP, BUS = range(9)
SOUTH, WEST, NORTH, EAST = range(4)
WAY = []                                                                # points a bot can stand on: (x, z, about how high)
def way(*pts):
    for u, v, y in pts: WAY.append((*W(u, v), y))
CREST = [[(-130, -137), (-47, -153), (-62, -58), (-146, -43)], [(-25, -155), (65, -147), (48, -72), (-40, -79)], [(82, -146), (144, -130), (153, -41), (64, -56)],
         [(-144, -27), (-58, -42), (-42, 47), (-134, 61)], [(-41, -63), (47, -56), (61, 36), (-22, 29)], [(65, -40), (153, -25), (144, 60), (77, 49)],
         [(-138, 77), (-43, 63), (-59, 154), (-137, 144)], [(-21, 48), (59, 55), (42, 149), (-36, 147)], [(77, 65), (150, 77), (143, 148), (59, 156)]]
GATE = [EAST, SOUTH, WEST, EAST, NORTH, WEST, EAST, NORTH, WEST]
# how each side of a place falls to its floor: steps to hop, a grass bank to run up, a wall, a broad way for carts over the crest
SIDES = [['steps', 'steps', 'bank', 'steps'], ['steps', 'steps', 'steps', 'steps'], ['steps', 'steps', 'wall', 'wall'], ['steps', 'cart', 'steps', 'steps'], ['steps', 'steps', 'steps', 'steps'],
         ['steps', 'steps', 'steps', 'bank'], ['steps', 'steps', 'steps', 'steps'], ['steps', 'wall', 'steps', 'wall'], ['cart', 'steps', 'steps', 'steps']]
RISER = [('clay', EARTH), ('slate', STONE), ('brick', BRICK), ('wood', PLANK), ('cream', STONE), ('clay', EARTH), ('brick', BRICK), ('moss', STONE), ('grey', CONCRETE)]
FLOOR = [(103, 118, 72), (122, 121, 114), (150, 110, 88), (130, 110, 84), (160, 150, 128), (160, 142, 116), (128, 126, 120), (110, 122, 90), (124, 123, 118)]
STEP = [(94, 128, 66), (110, 116, 80), (122, 104, 74), (104, 114, 70), (120, 128, 84), (130, 118, 78), (110, 118, 80), (96, 124, 76), (114, 120, 82)]
GRASSY, PATHWAY, STONES, ASPHALT, BED, MUD, SAND = (104, 124, 70), (152, 143, 122), (170, 160, 138), (100, 103, 104), (86, 90, 80), (120, 106, 82), (186, 170, 134)
def corners(n, k):
    """the two ends of side k of place n on its crest, left and right for one who looks out"""
    q = CREST[n]; return [(q[3], q[2]), (q[0], q[3]), (q[1], q[0]), (q[2], q[1])][k]
def angle(n, i): q = CREST[n]; a, b, d = q[i - 1], q[i], q[(i + 1) % 4]; return math.degrees(math.atan2(a[1] - b[1], a[0] - b[0]) - math.atan2(d[1] - b[1], d[0] - b[0])) % 360
class Side:
    """side k of place n: its frame lies on the middle of the crest, u along it, v outward"""
    def __init__(s, n, k):
        (ax, az), (bx, bz) = s.a, s.b = corners(n, k); s.L = math.hypot(bx - ax, bz - az); s.n, s.k = n, k
        s.x, s.z, s.yaw = (ax + bx) / 2, (az + bz) / 2, math.atan2(-(bz - az), bx - ax)
        s.fa, s.fb = (math.radians(angle(n, i)) for i in [(3, 2), (0, 3), (1, 0), (2, 1)][k]); s.ramps = []; s.gate = None
    def frame(s): return world(s.x, s.z, s.yaw)
    def u_of(s, x, z): dx, dz = x - s.x, z - s.z; return dx * math.cos(s.yaw) - dz * math.sin(s.yaw)
    def v_of(s, x, z): dx, dz = x - s.x, z - s.z; return dx * math.sin(s.yaw) + dz * math.cos(s.yaw)
    def ends(s, v0, v1):
        """how far a strip between v0 and v1 goes: inside until it is under the next side's crest, outside until the corner"""
        def e(f):
            lim = [(-1.0 + v * math.cos(f)) / math.sin(f) if v1 <= 0 else (v1 + v * math.cos(f)) / math.sin(f) for v in (v0, v1)]; return s.L / 2 + min(lim)
        return -e(s.fa), e(s.fb)
SIDE = [[Side(n, k) for k in range(4)] for n in range(9)]
def middle(n):
    """the middle of a place's floor and the turn of what stands there"""
    q = CREST[n]; dx = q[1][0] - q[0][0] + q[2][0] - q[3][0]; dz = q[1][1] - q[0][1] + q[2][1] - q[3][1]; ex = q[3][0] - q[0][0] + q[2][0] - q[1][0]; ez = q[3][1] - q[0][1] + q[2][1] - q[1][1]
    return sum(p[0] for p in q) / 4, sum(p[1] for p in q) / 4, (math.atan2(-dz, dx) + math.atan2(ex, ez)) / 2
MID = [middle(n) for n in range(9)]
def place(n): return world(*MID[n])
def inside(q, x, z): return all((b[0] - a[0]) * (z - a[1]) - (b[1] - a[1]) * (x - a[0]) >= 0 for a, b in zip(q, q[1:] + q[:1]))
G = SOLID | GROUND
PAIRS = [(0, EAST, 1, WEST), (1, EAST, 2, WEST), (3, EAST, 4, WEST), (4, EAST, 5, WEST), (6, EAST, 7, WEST), (7, EAST, 8, WEST),
         (0, SOUTH, 3, NORTH), (1, SOUTH, 4, NORTH), (2, SOUTH, 5, NORTH), (3, SOUTH, 6, NORTH), (4, SOUTH, 7, NORTH), (5, SOUTH, 8, NORTH)]
ARM = {(0, 1), (3, 4), (6, 7)}                                          # the river arm runs between these
with world(0, 0):
    slab(-200, -200, 200, 200, 0.0, -3.0, flags=G, paint=BED)
    for i in range(-4, 4):
        for j in range(-4, 4): slab(i * 40, j * 40, i * 40 + 40, j * 40 + 40, H['floor'], 1.4, flags=G, paint=BED)
for n in range(9): tops.append((2.001, CREST[n], FLOOR[n]))
bridges = []
for a, ka, b, kb in PAIRS:                                              # where the bridges stand: at 1/3 and 2/3 of what the two sides share
    A, B = SIDE[a][ka], SIDE[b][kb]; us = sorted(A.u_of(*p) for p in (B.a, B.b)); lo, hi = max(-A.L / 2, us[0]), min(A.L / 2, us[1])
    for f in (.31, .69):
        with A.frame(): p = W(lo + (hi - lo) * f, 8)
        ua, ub = A.u_of(*p), B.u_of(*p); A.ramps.append(ua); B.ramps.append(ub); bridges.append((A, ua, B, ub))
for n in range(9):
    for k in range(4):
        S = SIDE[n][k]; S.outer = not S.ramps; S.kind = SIDES[n][k]
        if S.outer and S.kind != 'cart': S.ramps = [-18.6, 18.6] if (n, k) == (CINEMA, WEST) else [-S.L / 6, S.L / 6]        # (the stage of the cinema fills the middle)
        S.ramps.sort()
        if k == GATE[n]: S.gate = sum(S.ramps) / 2
WALLS = [('jute', SACK), ('moss', STONE), ('jute', SACK), ('brick', BRICK), ('jute', SACK), ('cream', STONE)]
def way_up(u, y1, g, foot=-2.2, y0=2.0, w=4.0, slope=.479):
    """a stone way from the floor and a wooden one over the wall, which goes with the wall"""
    vm = -.6 - (y1 - H['berm']) / slope; vf = -.6 - (y1 - y0) / slope
    ramp(u, vf, y0, u, vm, H['berm'], w, 'cream', STONE, paint=STONES, flags=G); ramp(u, vm, H['berm'], u, -.6, y1, w, 'wood', PLANK, g=g)
    take(u, (vf - .6) / 2, w / 2 + .5, abs(vf) / 2 + 1.2); way((u, vf - 1.4, y0), (u, vf / 2, (y0 + y1) / 2), (u, 0, y1))
for n in range(9):
    col, lay = RISER[n]; X, Z, _ = MID[n]; gate_g = group('gate', n)
    for k in range(4):
        S = SIDE[n][k]
        with S.frame():
            def strip(v0, v1, top, bottom, g=0, cut=False, **kw):
                kw.setdefault('flags', G); u0, u1 = S.ends(v0, v1); kw.setdefault('col', col); kw.setdefault('layer', lay)
                if S.gate is not None and cut:
                    slab(u0, v0, S.gate - 3, v1, top, bottom, g=g, **kw); slab(S.gate + 3, v0, u1, v1, top, bottom, g=g, **kw)
                    kw.update(col='slate', layer=PLANK); slab(S.gate - 3, v0, S.gate + 3, v1, top - .01, max(bottom, H['bed']), g=gate_g, **kw)
                elif isinstance(cut, tuple): slab(u0, v0, cut[0], v1, top, bottom, g=g, **kw); slab(cut[1], v0, u1, v1, top, bottom, g=g, **kw)
                else: slab(u0, v0, u1, v1, top, bottom, g=g, **kw)
            st, e = STEP[n], .003 * (k % 2); g = group('bank%d' % (1 + k % 2), n)
            if S.kind == 'steps':
                strip(-12.2, -10, H['t1'] + e, 1.7, paint=st); strip(-10, -7.8, H['t2'] + e, 2.8, paint=st); strip(-7.8, -5.6, H['t3'] + e, 4.0, cut=True, paint=st); strip(-5.6, -2.2, H['berm'] + e, 5.2, cut=True, paint=st)
            elif S.kind == 'wall':                                      # a wall of brick or stone with piers, broad on top
                strip(-7.2, -2.2, H['berm'] + e, 1.7, paint=st); u0, u1 = S.ends(-12.2, -8.6); m = int((u1 - u0) / 5.2); q0, q1 = S.ends(-8.6, -7.2)
                for p, q in zip([q0] + [r + 2 for r in S.ramps], [r - 2 for r in S.ramps] + [q1]): slab(p, -8.6, q, -7.1, H['berm'] + e, 1.7, col, lay, G, paint=st)
                for i in range(m + 1):
                    u = u0 + 3 + (u1 - u0 - 6) * i / m
                    if min(abs(u - r) for r in S.ramps) > 3: slab(u - .55, -9.3, u + .55, -8.5, H['berm'] - .5, 1.9, col, lay)
                slab(u0, -8.72, u1, -8.3, H['berm'] + .12, H['berm'] - .18, 'cream', STONE, DETAIL)
            else:                                                       # a slope of grass or earth
                u0, u1 = S.ends(-16.4, -2.0)
                with frame((u0 + u1) / 2, 0): ramp(0, -16.4, 1.85, 0, -2.0, H['path'] - .02, u1 - u0, 'grass' if S.kind == 'bank' else 'clay', GRASS if S.kind == 'bank' else EARTH, thick=1.2, flags=G, paint=GRASSY if S.kind == 'bank' else STEP[n])
            strip(-2.2, 3.8, H['path'] + e, 4.0, cut=True, paint=PATHWAY)
            if S.gate is not None: slab(S.gate - 3, -7.8, S.gate + 3, 4.8, H['bed'], 1.7, 'slate', STONE, flags=G, paint=BED)
            wide = (-7.5, 7.5) if S.kind == 'cart' else None; cuts = [S.ends(-1.4, 1.4)[0]] + ([-7.5, 7.5] if wide else S.ramps) + [S.ends(-1.4, 1.4)[1]]
            for i, (p, q) in enumerate(zip(cuts, cuts[1:])):            # the wall on the crest: sacks, old stone, bricks, in turns
                if wide and i == 1: continue
                wc, wl = WALLS[(n * 5 + k * 3 + i * 2) % len(WALLS)] if S.gate is None or i != 1 else ('jute', SACK)
                for v, y0, y1, d in ((1.4, H['path'], H['bank1'], 0), (.6, H['bank1'], H['bank'], .6)):
                    p1, q1 = p + (d if i == 0 else 0), q - (d if i == len(cuts) - 2 else 0)
                    if S.gate is not None and i == 1:
                        slab(p1, -v, S.gate - 3, v, y1, y0, wc, wl, g=g); slab(S.gate + 3, -v, q1, v, y1, y0, wc, wl, g=g); slab(S.gate - 3, -v, S.gate + 3, v, y1 - .02, y0, 'slate', PLANK, g=gate_g)
                    else: slab(p1, -v, q1, v, y1 + .002 * i, y0, wc, wl, g=g)
            if wide:                                                    # the broad way over the crest, for carts
                ramp(0, -18.4, 1.95, 0, -5.6, 7.8, 15, 'clay', EARTH, thick=.8, flags=G, paint=(140, 122, 92)); ramp(0, -5.6, 7.8, 0, -.6, H['bank'], 15, 'wood', PLANK, g=g); slab(-7.5, -.62, 7.5, .62, H['bank'], 8.0, 'wood', PLANK, g=g); ramp(0, 6.6, H['path'], 0, .6, H['bank'], 15, 'wood', PLANK, g=g)
                take(0, -9, 8, 10.5); way(*((u, v, y) for u in (-5, 0, 5) for v, y in ((-20.4, 2), (-12, 5), (0, 10), (7.6, 8)))); lane(0, -18, 0, -5, 9, (128, 112, 86), 150, 6.0)
            for u in S.ramps:
                way_up(u, H['bank'] if S.outer else H['bridge'], g)
                if S.outer: ramp(u, 4.8, H['path'], u, .6, H['bank'], 4.0, 'wood', PLANK, g=g); way((u, 6.2, H['path']))
            for u in cuts[:1] + cuts[-1:]: slab(u - .9, -1.5, u + .9, 1.5, H['bank'] + .35, H['path'], 'moss', STONE, g=g)
for A, ua, B, ub in bridges:
    with A.frame(): p = W(ua, -.6)
    with B.frame(): q = W(ub, -.6)
    L = math.hypot(q[0] - p[0], q[1] - p[1]); g = group('bridge', A.n, B.n)
    with world((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, math.atan2(-(q[1] - p[1]), q[0] - p[0])):
        slab(-L / 2, -1.5, L / 2, 1.5, H['bridge'], H['bridge'] - .25, 'wood', PLANK, g=g)
        for e in (-1.55, 1.55):
            for i in range(int(L / 3) + 1): u = -L / 2 + 1 + i * (L - 2) / int(L / 3); slab(u - .06, e - .06, u + .06, e + .06, H['bridge'] + 1.0, H['bridge'], 'dark', PLANK, DETAIL, g=g)
            slab(-L / 2, e - .04, L / 2, e + .04, H['bridge'] + 1.0, H['bridge'] + .9, 'jute', SACK, DETAIL, g=g)
        for u in ((-L / 6, L / 6) if L > 20 else (0,)):
            for e in (-1.1, 1.1): post(u, e, H['bed'] - .4, H['bridge'] - .2, .22, 'dark', BARK, SOLID if L > 20 else DETAIL)
# the canals and the river arm: water at 5.0 over a bed at 4.4, from crest to crest and through under the ring road
def sheet(kind, pts): waters.append((kind, [(*W(u, v), y) for u, v, y in pts]))
for a, ka, b, kb in PAIRS:
    A, B = SIDE[a][ka], SIDE[b][kb]; gap = max(A.v_of(*B.a), A.v_of(*B.b)) + .5
    with A.frame():
        far = [min(A.u_of(*B.a), A.u_of(*B.b), -A.L / 2), max(A.u_of(*B.a), A.u_of(*B.b), A.L / 2)]; north_south = ka == EAST
        e0, e1 = (13.5 if a >= 6 else 9, 13.5 if a < 3 else 9) if north_south else (8, 8)
        slab(far[0] - e0, -.5, far[1] + e1, gap, H['bed'], 1.7, flags=SOLID | HIDDEN); tops.append((4.4, top_of(shapes[-1]), 'water'))
        sheet(0, [(far[0] - e0, -.5, 5.0), (far[1] + e1, -.5, 5.0), (far[1] + e1, gap, 5.0), (far[0] - e0, gap, 5.0)])
# ---- the ring road on the outer crest, against the clock, and the river land outside it
RING = [(TEA, 0), (TEA, 3), (TIMBER, 0), (TIMBER, 3), (CINEMA, 0), (CINEMA, 3), (CINEMA, 2), (PUMP, 3), (PUMP, 2), (BUS, 3), (BUS, 2), (BUS, 1), (CHILLI, 2), (CHILLI, 1), (KILN, 2), (KILN, 1), (KILN, 0), (COACH, 1), (COACH, 0), (TEA, 1)]
RP = [CREST[n][i] for n, i in RING]; RN = len(RP); ROAD, FOOT = 11.0, 17.0
RYAW = [math.atan2(-(RP[(i + 1) % RN][1] - RP[i][1]), RP[(i + 1) % RN][0] - RP[i][0]) for i in range(RN)]
def turn(a, b): return (b - a + math.pi) % (2 * math.pi) - math.pi
RTURN = [turn(RYAW[i - 1], RYAW[i]) for i in range(RN)]
def ring_line(v):
    """the ring at v metres outside the crest: (x, z, outward x, outward z); round at the four corners of the town"""
    out = []
    for i in range(RN):
        m = 5 if RTURN[i] > .7 else 1
        for j in range(m + 1 if m > 1 else 1):
            y = RYAW[i - 1] + RTURN[i] * (j / m if m > 1 else .5); d = 1.0 if m > 1 else 1 / math.cos(RTURN[i] / 2)
            out.append((RP[i][0] + math.sin(y) * v * d, RP[i][1] + math.cos(y) * v * d, math.sin(y), math.cos(y)))
    return out
def resample(line, step, closed=True):
    pts = line + [line[0]] if closed else line; acc = [0.0]
    for p, q in zip(pts, pts[1:]): acc.append(acc[-1] + math.hypot(q[0] - p[0], q[1] - p[1]))
    m = max(2, round(acc[-1] / step)); out = []; j = 0
    for i in range(m if closed else m + 1):
        s = acc[-1] * i / m
        while j < len(acc) - 2 and acc[j + 1] < s: j += 1
        f = (s - acc[j]) / max(acc[j + 1] - acc[j], 1e-9); out.append(tuple(a + (b - a) * f for a, b in zip(pts[j], pts[j + 1])))
    return out
with world(0, 0):
    def band(v0, v1, rgb, alpha=255):
        a, b = ring_line(v0), ring_line(v1)
        for i in range(len(a)): j = (i + 1) % len(a); stroke([a[i][:2], a[j][:2], b[j][:2], b[i][:2]], rgb, alpha, 8.03)
    band(2.4, 9.9, ASPHALT); band(2.4, 2.7, (178, 170, 148)); band(9.6, 9.9, (178, 170, 148))
    for x, z, ox, oz in resample(ring_line(6.2), 8.0): stroke([(x - oz * 1.7 + ox * e, z + ox * 1.7 + oz * e) for e in (-.13, .13)] + [(x + oz * 1.7 + ox * e, z - ox * 1.7 + oz * e) for e in (.13, -.13)], (206, 198, 172), 255, 8.04)
MOUTHS = {}
for i in range(RN):
    j = (i + 1) % RN; L = math.hypot(RP[j][0] - RP[i][0], RP[j][1] - RP[i][1]); mouth = RING[i][0] != RING[j][0]; arm = {RING[i][0], RING[j][0]} in ({TEA, COACH}, {CINEMA, PUMP})
    ex = [0 if t > .7 else max(math.tan(t / 2), 0) for t in (RTURN[i], RTURN[j])]; e = .003 * (i % 3)
    with world((RP[i][0] + RP[j][0]) / 2, (RP[i][1] + RP[j][1]) / 2, RYAW[i]):
        if arm:                                                         # a road bridge over the river arm, a weir and two moles
            MOUTHS[i] = (TURN, L); slab(-L / 2 - 1, -.2, L / 2 + 1, ROAD, H['path'] + .008, 7.3, 'grey', CONCRETE, flags=G, paint=PATHWAY)
            for v in (.1, ROAD - .3): slab(-L / 2, v - .2, L / 2, v + .2, 8.95, 8.0, 'cream', STONE)
            for u in (-L / 6, L / 6):
                for v in (2.5, 8.5): post(u, v, 4.0, 7.4, .5, 'moss', STONE)
            slab(-L / 2, 12.4, L / 2, 13.6, 5.04, 1.0, 'moss', STONE, flags=G, paint=(150, 176, 172)); ramp(0, 20.5, .1, 0, 13.6, 4.9, L, 'moss', STONE, thick=1.0, flags=G, paint=(150, 176, 172))
            sheet(2, [(-L / 2, 12.2, 5.12), (L / 2, 12.2, 5.12), (L / 2, 13.7, 5.1), (-L / 2, 13.7, 5.1)]); sheet(2, [(-L / 2, 13.7, 5.1), (L / 2, 13.7, 5.1), (L / 2, 20.6, .7), (-L / 2, 20.6, .7)])
            for u in (-L / 2 - 1.2, L / 2 + 1.2):
                slab(u - 1.3, 10.6, u + 1.3, 38, 5.3, -.5, 'cream', STONE, flags=G, paint=STONES); ramp(u, 17.4, 5.3, u, 10.4, 8.0, 2.4, 'cream', STONE, paint=STONES, flags=G)
                post(u, 36.6, 5.3, 9.2, .12, 'dark', IRON); slab(u - .3, 36.3, u + .3, 36.9, 9.7, 9.2, 'marigold', PANEL, 0); slab(u - .9, 34.6, u + .9, 35.6, 6.2, 5.3, 'moss', STONE); take(u, 25, 1.6, 14)
            take(0, 24, L / 2, 14); stroke([(-L / 2, 12.4), (L / 2, 12.4), (L / 2, 21), (-L / 2, 21)], (150, 176, 172), 255, 5.6); [lane(-L / 2 + 1 + i * 2.1, 13.4 + i % 2, -L / 2 + 1 + i * 2.1, 20.6 - i % 3, .5, (206, 216, 208), 200, 5.61) for i in range(int(L / 2.1))]
        else:
            slab(-L / 2 - ex[0] * ROAD, 1.0, L / 2 + ex[1] * ROAD, ROAD, H['path'] + .004 + e, 6.2, 'moss', STONE, flags=G, paint=PATHWAY)
            ramp(0, FOOT + .3, H['land'] - .16, 0, ROAD, H['path'], L + (ex[0] + ex[1]) * FOOT, 'grass', GRASS, thick=1.0, flags=G, paint=GRASSY)
            if mouth:                                                   # a dam with a sluice: the canal ends here
                slab(-L / 2 - 1, -3.2, L / 2 + 1, 3, H['path'] + .01, 4.0, 'moss', STONE, flags=G, paint=PATHWAY); slab(-L / 2, -3.2, L / 2, -2.8, 8.9, 8.0, 'cream', STONE)
                for u in (-1.6, 1.6): slab(u - .2, -3.9, u + .2, -3.3, 10.4, 4.2, 'dark', PANEL)
                slab(-1.8, -3.9, 1.8, -3.5, 10.6, 10.2, 'dark', PANEL, DETAIL); slab(-1.4, -3.75, 1.4, -3.6, 7.6, 4.3, 'teal', PANEL, DETAIL)
for i in range(RN):
    if RTURN[i] > .7:                                                   # the four corners of the town are round
        m = 5; w = RTURN[i] / m
        for j in range(m):
            with world(*RP[i], RYAW[i - 1] + w * (j + .5)):
                h = math.tan(w / 2); slab(-ROAD * h, .5, ROAD * h, ROAD * math.cos(w / 2) + .12, H['path'] + .001 * j, 6.2, 'moss', STONE, flags=G, paint=PATHWAY)
                ramp(0, FOOT + .3, H['land'] - .16, 0, ROAD - .2, H['path'], 2 * h * FOOT + .3, 'grass', GRASS, thick=1.0, flags=G, paint=GRASSY)
# look-outs: beside the wall one stands 0.8 m higher and sees down into the place
for n in range(9):
    for k in range(4):
        S = SIDE[n][k]
        if S.outer and S.kind != 'cart':
            with S.frame():
                a, b = S.ramps[0] + 3.2, S.ramps[1] - 3.2
                slab(a + 3, 1.3, b - 3, 4.3, 8.8, 8.0, 'cream', STONE, flags=G, paint=STONES); ramp(a, 2.8, 8.0, a + 3, 2.8, 8.8, 3, 'cream', STONE, flags=G, paint=STONES); ramp(b, 2.8, 8.0, b - 3, 2.8, 8.8, 3, 'cream', STONE, flags=G, paint=STONES)
# the shore: a bank of one slope whose edge moves in and out, two lines of it, from mouth to mouth
OUTER = [('FERRY ROPE', 22, -178), ('RICE STEPS', 128, -160), ('BOAT STEPS', 178, 6), ('BETEL ROWS', 172, 112), ('SALT PANS', 22, 178), ('WASHING STONES', -104, 172), ('LOTUS POND', -178, 6), ('NET RACKS', -164, -104)]
BANK = 12.0; dense = resample(ring_line(FOOT), 3.0)
def cut_at(mouth, s): t, L = MOUTHS[mouth]; return (t[0] + math.cos(t[2]) * s * (L / 2 + 2.4) + math.sin(t[2]) * FOOT, t[1] - math.sin(t[2]) * s * (L / 2 + 2.4) + math.cos(t[2]) * FOOT, math.sin(t[2]), math.cos(t[2]))
MS, MN = [i for i in MOUTHS if MOUTHS[i][0][1] > 0][0], [i for i in MOUTHS if MOUTHS[i][0][1] < 0][0]
def between(p, q):
    a, b = (min(range(len(dense)), key=lambda i: math.hypot(dense[i][0] - r[0], dense[i][1] - r[1])) for r in (p, q)); ids = []; i = (a + 2) % len(dense)
    while i != (b - 1) % len(dense): ids.append(i); i = (i + 1) % len(dense)
    return resample([p] + [dense[i] for i in ids] + [q], 15.0, False)
CORNER = [RP[i] for i in range(RN) if RTURN[i] > .7]; PH = [R.uniform(0, 6.28) for _ in range(4)]; edge = []        # edge: (x, z, outward x, z, foot's distance, line)
for ln, (p, q) in enumerate(((cut_at(MN, 1), cut_at(MS, -1)), (cut_at(MS, 1), cut_at(MN, -1)))):
    pts = between(p, q); v2 = []
    for i, (x, z, ox, oz) in enumerate(pts):
        s = i * 15 / 60.0; f = 8 + 4.2 * math.sin(s * 2.1 + PH[ln]) + 3.4 * math.sin(s * 4.7 + PH[2 + ln]) + 15 * math.exp(-min((x - c[0]) ** 2 + (z - c[1]) ** 2 for c in CORNER) / 1500)
        if any(abs(x - o[1]) + abs(z - o[2]) < 34 for o in OUTER): f = max(f, 11.5)
        room = min((197.5 - BANK - (x if ox > 0 else -x)) / max(abs(ox), .05), (197.5 - BANK - (z if oz > 0 else -z)) / max(abs(oz), .05)); v2.append(max(3.0, min(f, room, 24)))
    for _ in range(2): v2 = [v2[0]] + [(v2[i - 1] + 2 * v2[i] + v2[i + 1]) / 4 for i in range(1, len(v2) - 1)] + [v2[-1]]
    edge.append([(x + ox * v, z + oz * v, ox, oz, v) for (x, z, ox, oz), v in zip(pts, v2)])
LANDC = (114, 126, 76)
for line in edge:
    yaw = [math.atan2(-(b[1] - a[1]), b[0] - a[0]) for a, b in zip(line, line[1:])]
    for i, (a, b) in enumerate(zip(line, line[1:])):
        L = math.hypot(b[0] - a[0], b[1] - a[1]); t0 = turn(yaw[i - 1], yaw[i]) if i else 0; t1 = turn(yaw[i], yaw[i + 1]) if i + 1 < len(yaw) else 0; deep = max(a[4], b[4]) + 3.5
        with world((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, yaw[i]):
            c = [min(deep, 10) * math.tan(max(-t, 0) / 2) for t in (t0, t1)]; e = [(BANK + 1) * math.tan(max(t, 0) / 2) for t in (t0, t1)]
            slab(-L / 2 - c[0], -deep, L / 2 + c[1], .1, H['land'] + .003 * (i % 3), 3.4, 'clay', EARTH, flags=G, paint=LANDC)
            with frame((e[1] - e[0]) / 2, 0): ramp(0, BANK + 1.6, -.3, 0, -.05, H['land'] - .01, L + e[0] + e[1] + .1, 'clay', EARTH, thick=1.4, flags=G, paint=MUD); tops.append((3.2, [W(p, q) for p, q in ((-L / 2 - e[0], 0), (L / 2 + e[1], 0), (L / 2 + e[1], 5.5), (-L / 2 - e[0], 5.5))], (112, 124, 74)))
with world(0, 0):
    for (x0, z0), (x1, z1) in zip(RP, RP[1:] + RP[:1]):
        k0, k1 = 600 / math.hypot(x0, z0), 600 / math.hypot(x1, z1); sheet(1, [(x0, z0, 0), (x1, z1, 0), (x1 * k1, z1 * k1, 0), (x0 * k0, z0 * k0, 0)])
    for x0, z0, x1, z1 in ((-203, -203, 203, -200), (-203, 200, 203, 203), (-203, -200, -200, 200), (200, -200, 203, 200)): slab(x0, z0, x1, z1, 40, -3, flags=SOLID | HIDDEN)
# ---- the nine places: each has its own mound (the top at 7.8, about 255 m2), its own ways up and its own order of houses
K = H['keep']; Q = math.pi / 2; D = math.radians
def mound(n, parts, tiers=((6.0, 3.2), (4.5, 4.4), (3.0, 5.6), (1.5, 6.8)), wide=0.0):
    """a stepped hill under the flat tops `parts`; every step can be hopped; wide: the lowest step reaches farther along u"""
    col, lay = RISER[n]; low = 2.0
    for j, (e, y) in enumerate(tiers):
        for i, (u0, v0, u1, v1) in enumerate(parts): w = wide if j == 0 else 0; slab(u0 - e - w, v0 - e, u1 + e + w, v1 + e, y + .003 * i, low - .3, col, lay, G, paint=STEP[n])
        low = y
    for i, (u0, v0, u1, v1) in enumerate(parts): slab(u0, v0, u1, v1, K + .003 * i, low - .3, col, lay, G, paint=STONES)
    e = tiers[0][0]
    for u0, v0, u1, v1 in parts: take((u0 + u1) / 2, (v0 + v1) / 2, (u1 - u0) / 2 + e, (v1 - v0) / 2 + e)
def up(u, v, a, w=4.0, run=12.1, col='cream', layer=STONE, y0=2.0, y1=K):
    """a way up to an edge of the top; a = the way it looks (0 south, a quarter = east)"""
    with frame(u, v, a): ramp(0, run, y0, 0, 0, y1, w, col, layer, flags=G, paint=STONES); take(0, run / 2 + .6, w / 2 + .3, run / 2 + .6); way((0, -1.0, y1), (0, run / 2, (y0 + y1) / 2), (0, run + 1.2, y0))
def rows(n, spots):
    for u, v, y in spots: x, z = W(u, v); loot.append((x, y, z, 3)); way((u, v, y))
def side_house(n, k, u, back, w, d, *a, **kw):
    S = SIDE[n][k]; inset = {'steps': 12.2, 'wall': 9.3, 'bank': 16.4, 'cart': 12.2}[S.kind]
    with S.frame(): house(u, -(inset + back + d / 2), w, d, 2.0, math.pi, *a, **kw)
def tank(u, v, y, legs, r, h, col):
    for a in (-1, 1):
        for b in (-1, 1): post(u + a * r * .8, v + b * r * .8, y, y + legs, .2, 'grey')
    slab(u - r, v - r, u + r, v + r, y + legs + .3, y + legs, 'grey', CONCRETE); post(u, v, y + legs + .3, y + legs + .3 + h, r, col); post(u, v, y + legs + .3 + h, y + legs + h + 1.3, r * 1.08, 'slate', IRON, SOLID, .1)
def shelter(u, v, w, d, y, a, col, h=3.0, layer=IRON, posts='wood'):
    """a long roof on posts, open all round"""
    with frame(u, v, a):
        m = max(1, round(w / 5))
        for i in range(m + 1):
            for s in (-1, 1): post(-w / 2 + .3 + (w - .6) * i / m, s * (d / 2 - .3), y, y + h + (.55 if s < 0 else 0), .12, posts, PLANK)
        ramp(0, d / 2 + .4, y + h, 0, -d / 2 - .4, y + h + .6, w + .8, col, layer, thick=.12)

with place(TEA):                                                        # a long hill with tea on its steps, the white drying house, a workers' row
    with frame(-4, 2, D(-10)):
        mound(TEA, [(-6, -10.5, 6, 10.5)]); up(0, 10.5, 0); up(6, -4, Q); up(-1.5, -10.5, 2 * Q, 2.6, 8.4); up(-6, 8.8, -Q, 2.6, 8.4)
        house(0, 4.4, 9, 7.5, K, Q, 'white', 'gable', 'bottle')
        for a in (-3.3, 3.3):
            for b in (-2.2, 2.2): slab(b - .6, 4.4 + a - .6, b + .6, 4.4 + a + .6, K + 12.5, K + 2.8, 'white'); post(b, 4.4 + a, K + 12.5, K + 14.2, 1.15, 'bottle', IRON, 0, .1)
        rows(TEA, ((4.4, -8, K), (-4.4, -8.6, K), (4.8, 9.6, K), (-4.9, -2, K)))
        for y, e in ((6.8, .75), (5.6, 2.25), (4.4, 3.75)):
            for v0, v1 in ((-10.4, 6.8),): slab(-6 - e - .32, v0, -6 - e + .32, v1, y + .7, y - .1, 'tea', LEAVES, LEAF)
for u, a in ((-25, (8, 6, 'cream', 'gable', 'river')), (-8.8, (8, 6, 'white', 'gable', 'bottle')), (8.8, (8, 6, 'cream', 'gable', 'river'))): side_house(TEA, WEST, u, 3.4, *a)
side_house(TEA, EAST, -14.5, 2.0, 9, 7.5, 'cream', 'gable', 'bottle', 2); side_house(TEA, SOUTH, 0, 1.6, 9, 6.4, 'river', 'shed', 'slate'); side_house(TEA, SOUTH, 24.6, 1.2, 6.6, 5.6, 'cream', 'shed', 'river')
with SIDE[TEA][NORTH].frame():
    for i in range(11):
        v = -4.4 - i * 2.05; y = 8.0 - (abs(v) - 2) * 6.15 / 14.4 if v > -16.4 else 2.0; cut = [SIDE[TEA][NORTH].ends(-16.4, -2)[0] + 4, -16.8, -11.4, 11.4, 16.8, SIDE[TEA][NORTH].ends(-16.4, -2)[1] - 4]
        for u0, u1 in ((cut[0] + i * .5, cut[1]), (cut[2], cut[3]), (cut[4], cut[5] - i * .9)): slab(u0, v - .36, u1, v + .36, max(y, 2.0) + .75, y - .5, 'tea', LEAVES, LEAF)

with place(COACH):                                                      # a long platform between two tracks: the longest view of the town
    with frame(0, 1, D(4)):
        mound(COACH, [(-14, -4.5, 14, 4.5)], ((4.2, 3.2), (2.7, 4.4), (1.8, 5.6), (.9, 6.8)), 4.0); up(14, .2, Q); up(-14, .2, -Q); up(-6.5, 4.5, 0, 2.6, 8.4)
        rows(COACH, ((-12, -3, K), (-3, 3, K), (3, -3, K), (12.6, 3.4, K)))
        for v in (-10.8, 10.8):
            for s in (-.75, .75):
                for u in (-23, 0, 23): slab(u - 11.5, v + s - .05, u + 11.5, v + s + .05, 2.14, 1.95, 'slate', PANEL, DETAIL)
            lane(-34, v, 34, v, 3.0, (112, 104, 94)); [lane(-34 + i * .9, v - 1.2, -34 + i * .9, v + 1.2, .34, (86, 74, 62)) for i in range(76)]
        for u, v, w, col in ((-9, -10.8, 13, 'teal'), (6.5, -10.8, 13, 'cream'), (8, 10.8, 13, 'brick')): house(u, v, w, 3.3, 2.0, 0, col, 'flat', 'slate', wall=PANEL)
        with frame(7.5, .4):                                             # the signal tower
            for a in (-1.7, 1.7):
                for b in (-1.7, 1.7): post(a, b, K, K + 8, .18, 'slate', PANEL)
            house(0, 0, 5, 5, K + 8.2, 0, 'cream', 'gable', 'slate', wall=PLANK, spots=False); slab(-3.4, -3.4, 3.4, 3.4, K + 8.2, K + 7.9, 'wood', PLANK); post(3, 3, K, K + 16, .16, 'white', PANEL); slab(3, 2.9, 5.6, 3.1, K + 15.2, K + 14.6, 'red', PANEL, 0)
            ramp(-9.6, -2.6, K, -3.3, -2.6, K + 4.1, 1.5, 'wood', PLANK); slab(-3.4, -4.6, -1.7, -1.9, K + 4.1, K + 3.9, 'wood', PLANK); ramp(-1.8, -4.1, K + 4.1, 3.0, -4.1, K + 8.2, 1.3, 'wood', PLANK); slab(2.9, -4.8, 4.4, -2, K + 8.2, K + 8.0, 'wood', PLANK)
            take(-10.6, -2.6, 1.5, 1.2); take(-6.4, -2.6, 3.4, 1.0); take(0, -4, 4.6, 1.2)
            way((-10.2, -2.6, K), (-6.4, -2.6, K + 2.1), (-2.5, -2.7, K + 4.1), (-2.5, -4.1, K + 4.1), (.6, -4.1, K + 6.15), (3.7, -4.1, K + 8.2), (3.7, -2.9, K + 8.2), (1.25, -2.95, K + 8.2), (1.25, -1.4, K + 8.2), (0, .6, K + 8.2))
    house(-24.5, -19, 9, 6.6, 2.0, D(3), 'brick', 'shed', 'slate', wall=BRICK); house(3.4, -20.6, 9.5, 5.6, 2.0, D(3), 'cream', 'gable', 'slate'); house(22.5, 19.2, 8.4, 7, 2.0, D(4), 'cream', 'gable', 'rust', 2)
    house(-11, 21.4, 8, 6, 2.0, D(4), 'brick', 'gable', 'slate', wall=BRICK); house(-29, 11.4, 6, 5, 2.0, D(-3) + Q, 'slate', 'shed', 'grey', wall=IRON)
    tank(-22.5, 12.5, 2.0, 5.5, 1.7, 2.2, 'slate'); take(-22.5, 12.5, 2, 2)

with place(KILN):                                                       # a round kiln with the great chimney, rows of drying bricks
    with frame(5, 1, D(-3)):
        drum(0, 0, 9.35, K, 1.7, 6, 'brick', BRICK, flags=G, paint=STONES); take(0, 0, 9.4, 9.4); up(-9.0, 0, -Q); up(4.5, 7.8, D(30)); up(4.5, -7.8, D(150))
        for i in range(12):
            with frame(0, 0, i * math.pi / 6): slab(-.75, 8.9, .75, 9.12, 3.9, 2.0, 'dark', PLASTER, DETAIL)
        for i, (r0, r1) in enumerate(((2.3, 1.9), (1.9, 1.6), (1.6, 1.35), (1.35, 1.15))): post(0, 0, K + i * 5.2, K + (i + 1) * 5.2, r0, 'brick', BRICK, SOLID, r1)
        post(0, 0, K + 20.8, K + 21.6, 1.5, 'cream', BRICK)
        for i in range(6):
            with frame(0, 0, i * math.pi / 3): slab(-1.9, 7.2, 1.9, 8.0, K + 1.35, K, 'brick', BRICK)
        rows(KILN, ((0, 5.4, K), (0, -5.4, K), (5.4, 0, K), (-5.4, 0, K)))
    for a in ((14, -26.6, 8, 7, 2.0, D(-7), 'brick', 'gable', 'rust', 2, BRICK), (-6, -28, 8.6, 6.6, 2.0, D(-7), 'clay', 'gable', 'red', 1, BRICK), (25.8, 7, 8, 6.6, 2.0, D(13) + Q, 'clay', 'shed', 'rust', 1, BRICK), (-21.5, 23.6, 8.4, 6.6, 2.0, D(-4), 'brick', 'shed', 'slate', 1, BRICK), (-22, -13.4, 6.4, 5.4, 2.0, D(-4) + Q, 'cream', 'gable', 'red')): house(*a)
    shelter(6, 28.6, 17, 6, 2.0, D(-2), 'rust'); [stack(-1.5 + i * 5, 28.6, 3.4, 1.4, 2.0, 'brick', BRICK, h) for i, h in enumerate((1.2, 1.7, 1.2, 2.2))]
    for i, (u, v, w, h) in enumerate(((-18, 13.6, 11, 1.3), (-17, 17, 11, 1.7), (-15.5, -34, 6, 1.3), (27, -6.4, 5, 1.6), (28.5, 15.6, 5, 1.3), (12, -17.5, 6, 1.4), (-24, 1.2, 5, 1.2))): stack(u, v, w, 1.3, 2.0, 'brick', BRICK, h, D(-4))

def logs(u, v, y, a, length=5.0, n=3):
    with frame(u, v, a):
        for i in range(n):
            for j in range(n - i): add(POST, (0, y + .42 + i * .74, (j - (n - i - 1) / 2) * .86), (.42, length / 2, .42), R.choice(['bark', 'wood']), BARK, SOLID, 0, math.pi / 2)
        take(0, 0, length / 2, n * .43)
with place(TIMBER):                                                     # a hill like an L under the crane, stacks of logs, a broad way for carts from the ring road
    with frame(1, 2):
        mound(TIMBER, [(-11, -2, 5, 8), (-11, -10, 1, -2)]); up(5, 4.6, Q); up(-5, 8, 0); up(-4, -10, 2 * Q, 2.6, 8.4)
        for a in (-10.2, 4.2):
            for b in (.8, 5.2): slab(a - .25, b - .25, a + .25, b + .25, K + 12, K, 'marigold', PANEL)
            slab(a - .3, .5, a + .3, 5.5, K + 12.5, K + 12, 'marigold', PANEL)
        slab(-15, 2.5, 9, 3.5, K + 13.5, K + 12.5, 'marigold', PANEL); slab(-1, 2.1, 1, 3.9, K + 12.5, K + 11.6, 'dark', PANEL); slab(-.05, 2.95, .05, 3.05, K + 11.6, K + 5, 'dark', PANEL, 0)
        logs(-3, 5.2, K, 0, 6.5); logs(-6, -6.4, K, 0, 4.5, 2); rows(TIMBER, ((3.6, 6.8, K), (-9.6, 6.9, K), (-9.8, -8.8, K), (-.6, -3.4, K)))
    for a in ((2, -26, 14, 7.4, 2.0, 0, 'slate', 'shed', 'rust', 1, IRON), (26, -28.2, 8, 6, 2.0, D(1), 'wood', 'gable', 'rust', 1, PLANK), (-26, -25.4, 8.4, 7, 2.0, 0, 'wood', 'gable', 'slate', 2, PLANK), (-28.4, 25, 7.5, 6.6, 2.0, 0, 'cream', 'gable', 'rust'),
              (25.6, 25.4, 9, 7.6, 2.0, 0, 'wood', 'shed', 'slate', 1, PLANK), (-2.4, 28, 9, 6.2, 2.0, 0, 'wood', 'gable', 'bottle', 1, PLANK)): house(*a)
    for u, v, a, l, m in ((-27, 11.4, 0, 7.5, 3), (-27, 15.2, 0, 7.5, 2), (-27, -12, 0, 7.5, 3), (-27, -16, 0, 7.5, 2), (19, 13.6, 0, 7, 3), (19, 17.4, 0, 7, 2), (18, -9, Q, 7, 3), (14, -13.4, 0, 6, 2)): logs(u, v, 2.0, a, l, m)

def stall(u, v, a, col):
    with frame(u, v, a):
        for p in (-1.6, 1.6):
            for q in (-1.1, 1.1): post(p, q, 2.0, 2.0 + (2.5 if q > 0 else 2.1), .05, 'wood', PLANK, DETAIL)
        ramp(0, -1.6, 4.05, 0, 1.6, 4.6, 4, col, SACK, thick=.06, flags=0); slab(-1.4, -.5, 1.4, .4, 2.95, 2.0, 'wood', CRATE); take(0, 0, 1.9, 1.5)
        for i in range(4): p, q = -1 + i * .66, R.uniform(-.2, .2); slab(p - .24, q - .24, p + .24, q + .24, 3.2, 2.95, R.choice(['marigold', 'red', 'grass', 'cream']), SACK, DETAIL)
with place(MARKET):                                                     # a square of stone steps with the lamp tower; beside it the street of the bazaar, 5 m wide
    with frame(-9, -2):
        mound(MARKET, [(-8, -8, 8, 8)]); up(0, 8, 0, 8.0); up(1, -8, 2 * Q); up(8, -1.5, Q, 2.6, 8.4)
        slab(-1.9, -1.9, 1.9, 1.9, K + 12.2, K, 'cream', STONE); slab(-2.2, -2.2, 2.2, 2.2, K + 8.2, K + 7.7, 'teal', PLASTER); slab(-2.3, -2.3, 2.3, 2.3, K + 12.7, K + 12.2, 'teal', PLASTER)
        for a in (-1.6, 1.6):
            for b in (-1.6, 1.6): post(a, b, K + 12.7, K + 15, .14, 'white', PLASTER, 0)
        slab(-.7, -.7, .7, .7, K + 14.4, K + 13, 'marigold', PLASTER, 0); post(0, 0, K + 15, K + 17.6, 2.7, 'brick', TILE, 0, .1)
        for a, b in ((-6.6, 6.6), (-2.4, 6.6), (2.4, 6.6), (6.6, 6.6), (6.6, 2.4), (6.6, -2.4), (6.6, -6.6), (2.8, -6.6), (-2.4, -6.6), (-6.6, -6.6), (-6.6, -2.4), (-6.6, 2.4)): post(a, b, K, K + 3.7, .2, 'cream', STONE)
        for s in (1, -1): ramp(0, s * 7.8, K + 3.6, 0, s * 1.9, K + 5.8, 15.6, 'brick', TILE, thick=.16)
        rows(MARKET, ((5.2, 5.2, K), (-5.2, 5.2, K), (5.2, -5.2, K), (-5.2, -5.2, K)))
    with frame(20, 0, D(6)):                                            # two rows of houses along the street
        for u, v, a in ((5.7, -21.6, (8.2, 6.8, 'white', 'gable', 'brick', 2)), (5.6, -9.8, (7.6, 6.4, 'cream', 'flat', 'cream', 2)), (5.4, 11.6, (8, 6.6, 'river', 'gable', 'red', 2)), (5.6, 22.2, (7.6, 6.6, 'cream', 'gable', 'brick'))): house(u, v, a[0], a[1], 2.0, -Q, *a[2:])
        for u, v, a in ((-5.4, -18.6, (7.6, 6, 'cream', 'gable', 'red')), (-5.8, -8, (7.4, 6, 'river', 'flat', 'cream')), (-5.6, 10.4, (7.6, 6, 'white', 'gable', 'brick')), (-5.4, 20.4, (7.6, 6, 'marigold', 'gable', 'red', 2))): house(u, v, a[0], a[1], 2.0, Q, *a[2:])
        lane(0, -30, 0, 32, 4.8, (142, 132, 112))
    for i, (u, v, a) in enumerate(((-19, 22, 0), (-14.4, 22.4, 0), (-18, 27.4, math.pi), (-26.4, 4, -Q), (-25.6, 8.6, -Q), (-29, -22, Q), (-15.6, -31, 0), (-11, -30.6, 0), (3.6, 20.6, 0), (4, 25.4, math.pi))): stall(u, v, a, ['teal', 'marigold', 'cream', 'red'][i % 4])

with place(CHILLI):                                                     # two hills with a plank bridge between them, red mats, silos
    with frame(-1, 0, D(3)):
        mound(CHILLI, [(-5.5, -14, 5.5, -2.5), (-5.5, 2.5, 5.5, 14)]); up(5.5, -5.6, Q); up(-5.5, 8.4, -Q); up(-1, -14, 2 * Q, 2.6, 8.4); slab(-1.5, -2.7, 1.5, 2.7, K + .02, K - .2, 'wood', PLANK)
        rows(CHILLI, ((4.2, -12.6, K), (-4.2, -4, K), (4.2, 4, K), (-4.2, 12.6, K)))
    for u, col in ((16.2, 'cream'), (22, 'white')):
        post(u, -21, 1.6, K + 11.5, 2.6, col); post(u, -21, K + 7.5, K + 8.7, 2.64, 'red', PLASTER, 0); post(u, -21, K + 11.5, K + 13.4, 2.8, 'red', IRON, 0, .2); take(u, -21, 2.6, 2.6)
    slab(18.4, -21.7, 19.8, -20.3, K + 14.8, 2.0, 'grey', PANEL); slab(15, -21.3, 23, -20.7, K + 13.9, K + 13.4, 'grey', PANEL, 0)
    for a in ((-10.6, -25.4, 9.6, 7, 2.0, D(-5), 'cream', 'gable', 'red'), (-16.2, 21.7, 7.6, 6.0, 2.0, D(-5), 'clay', 'gable', 'rust'), (7.2, 26, 9, 6.8, 2.0, D(-5), 'white', 'gable', 'red', 2), (17, 4.4, 8, 6.6, 2.0, D(-2) + Q, 'cream', 'shed', 'rust'), (-24.2, -7.6, 6, 5.2, 2.0, D(12) + Q, 'white', 'shed', 'red')): house(*a)
    for u, v, w, d in ((-15.5, -11, 7.6, 6), (12, -12.6, 6, 4.6), (12, 15.4, 7, 6), (-10.4, 14.4, 6.6, 4.6), (-20.6, 12.6, 5, 5)):
        slab(u - w / 2, v - d / 2, u + w / 2, v + d / 2, 2.06, 2.0, 'red', SACK, 0); stroke([(u - w / 2, v - d / 2), (u + w / 2, v - d / 2), (u + w / 2, v + d / 2), (u - w / 2, v + d / 2)], (150, 62, 50))

with place(CINEMA):                                                     # the stage at the back wall, the open yard before it
    with SIDE[CINEMA][WEST].frame():                                    # (its back stands in the wall: from the crest one steps down to it)
        slab(-11, -17.2, 11, -5.6, K, 1.7, 'brick', BRICK, G, paint=STONES); take(0, -11.4, 11, 6); up(1, -17.2, math.pi, 7.0, 12.0); up(-11, -15.8, -Q, 2.6, 8.4); up(11, -15.8, Q, 2.6, 8.4)
        for s in (-1, 1): slab(s * 6.4, -6.3, s * 11, -5.7, K + 2.6, K - 1, 'cream', PLASTER); slab(s * 10.5, -10.6, s * 11, -6.3, K + 2.6, K - 1, 'cream', PLASTER)
        rows(CINEMA, ((-9.6, -16, K), (9.6, -16, K), (-9.6, -8, K), (9.6, -8, K)))
        with frame(0, -10.2, math.pi):                                  # the picture house looks into the yard
            house(0, -.4, 13, 9, K, 0, 'cream', 'flat', 'cream', 2)
            for w, h in ((13.4, 8.4), (9.4, 10.2), (5.4, 12)): slab(-w / 2, 4.1, w / 2, 4.6, K + h, K + 5.8, 'white')
            slab(-.5, 4.6, .5, 5.5, K + 15.5, K + 5.8, 'red'); sign(0, K + 8.4, 4.68, 0, 11, 1.7, 'CINEMA', 'teal'); sign(0, K + 4.3, 4.2, 0, 6, .8, 'TODAY: RAIN', 'dark'); slab(-5, 4.1, 5, 6.2, K + 3.3, K + 3.05, 'teal', PLASTER)
    for a in ((8, -24, 9, 6.4, 2.0, D(9), 'cream', 'gable', 'brick'), (-20.6, -16.6, 7.6, 5.6, 2.0, D(9), 'teal', 'gable', 'brick'), (26.4, -14.4, 8, 6.8, 2.0, D(-8) + Q, 'white', 'gable', 'red', 2), (20.6, 21.4, 8, 7.2, 2.0, D(-5), 'marigold', 'flat', 'cream', 2),
              (-1, 23, 9, 6.2, 2.0, D(-5), 'slate', 'shed', 'grey'), (-12.4, 15.2, 7, 5.6, 2.0, D(-5), 'cream', 'gable', 'teal')): house(*a)
    for i in range(5):
        for s in (-1, 1): u, v = -1 + i * 3.4, s * 5.8; slab(u - .3, v - 4, u + .3, v + 4, 2.3, 2.0, 'wood', PLANK)

with place(PUMP):                                                       # the tank on its legs in a ring of stone, a raised channel from the gate
    with frame(2, 4, D(-1)):
        mound(PUMP, [(-8, -8, 8, 8)]); up(8, 0, Q); up(-8, 0, -Q); up(1, 8, 0, 2.6, 8.4); tank(0, 0, K, 8.5, 2.7, 3.8, 'white'); post(0, 0, K, K + 8.5, .4, 'teal', PANEL)
        for a in range(4):
            with frame(0, 0, a * Q):
                for s in (-1, 1): slab(s * 2.6, 7.3, s * 7.9, 7.9, K + 1.1, K, 'moss', STONE)
        rows(PUMP, ((5.4, 5.4, K), (-5.4, 5.4, K), (5.4, -5.4, K), (-5.4, -5.4, K)))
        for s in (-1, 1): slab(s * 1.9, -37.6, s * 2.3, -14.2, 2.6, 1.8, 'moss', STONE)
        slab(-2.3, -14.6, 2.3, -14.2, 2.6, 1.8, 'moss', STONE); sheet(2, [(-1.9, -37.6, 2.42), (1.9, -37.6, 2.42), (1.9, -14.4, 2.42), (-1.9, -14.4, 2.42)]); slab(-2.6, -26, 2.6, -24.4, 2.7, 2.55, 'wood', PLANK); take(0, -26, 2.6, 12)
    for a in ((-21.6, -28.4, 8.4, 7, 2.0, D(-1), 'brick', 'gable', 'slate', 1, BRICK), (25.8, -29.2, 8, 6.8, 2.0, D(-1), 'cream', 'gable', 'teal', 2), (26, -6.6, 7, 6, 2.0, D(-4) + Q, 'cream', 'shed', 'river'), (-25, 13, 8.4, 6.6, 2.0, D(-2) + Q, 'brick', 'gable', 'slate', 1, BRICK),
              (-3.6, 30.4, 13, 7.4, 2.0, D(5), 'brick', 'shed', 'slate', 1, BRICK), (19.6, 28.6, 8, 6.8, 2.0, D(4), 'cream', 'gable', 'slate')): house(*a)
    for u, v in ((-16, 21), (-20.4, -15.6), (17.4, 21)): post(u, v, 2, 4.4, 2.2, 'grey', CONCRETE); post(u, v, 4.4, 4.7, 2.4, 'teal', IRON, 0); take(u, v, 2.3, 2.3)
with SIDE[PUMP][NORTH].frame():
    for u in (-5.6, 5.6): ramp(u, -1, 11.3, u, -21, 3.3, 1.3, 'teal', PANEL, thick=1.3); ramp(u, 9.5, 5.6, u, -1, 11.3, 1.3, 'teal', PANEL, thick=1.3); take(u, -14, .8, 8)

with place(BUS):                                                        # a long hill with the clock that has stopped, a long roof beside it, buses
    with frame(1, -6, D(-1)):
        mound(BUS, [(-13, -5, 13, 5)]); up(8.4, 5, 0); up(-13, 0, -Q); up(1, -5, 2 * Q, 2.6, 8.4)
        with frame(-6.5, 0):
            slab(-1.7, -1.7, 1.7, 1.7, K + 13, K, 'cream', STONE); slab(-2.1, -2.1, 2.1, 2.1, K + 9.4, K + 9, 'brick'); slab(-2.1, -2.1, 2.1, 2.1, K + 13.4, K + 13, 'brick'); post(0, 0, K + 13.4, K + 16, 2.5, 'slate', TILE, 0, .1)
            for k in range(4):
                with frame(0, 0, quarter(k)): sign(0, K + 11.2, 1.74, 0, 2.6, 2.6, '4:15', 'white', 0x2A3438)
        rows(BUS, ((11.6, 3.8, K), (11.6, -3.8, K), (-11.6, 3.8, K), (.4, 3.4, K)))
    shelter(-11.6, 13, 24, 6.4, 2.0, D(-3), 'teal', 3.2, posts='white')
    for u, v, a, col in ((-15, 13, D(-3), 'red'), (-4.2, 13, D(-3), 'marigold'), (23.4, -7.6, D(-1) + Q, 'blue'), (9.6, 19, D(62), 'red')): house(u, v, 9.4, 3.1, 2.0, a, col, 'flat', 'white', wall=PANEL)
    for a in ((21.4, 17.4, 8, 6.4, 2.0, D(-1) + Q, 'cream', 'flat', 'cream', 2), (17.6, -23.4, 8, 6, 2.0, D(-4), 'white', 'gable', 'red'), (-3.2, -25.2, 8, 5.8, 2.0, D(-4), 'cream', 'gable', 'brick'), (-22, 28, 8.4, 6.6, 2.0, D(8), 'slate', 'shed', 'grey', 1, IRON)): house(*a)
# ---- what stands about: cover on the floors, green, lamps with their wires
def floor_of(n, more=0.0):
    """the floor's four corners: each side's foot, `more` metres farther in"""
    L = []
    for k in (NORTH, EAST, SOUTH, WEST):
        S = SIDE[n][k]; i = {'steps': 12.2, 'wall': 9.3, 'bank': 16.4, 'cart': 12.2}[S.kind] + more; a, b = math.sin(S.yaw), math.cos(S.yaw); L.append((a, b, a * S.x + b * S.z - i))
    out = []
    for (a, b, c), (d, e, f) in zip(L[-1:] + L[:-1], L): m = a * e - b * d; out.append(((c * e - f * b) / m, (a * f - d * c) / m))
    return out
def some(n, count, r, more=1.5, tries=60):
    """free points of a floor, each at least r from everything that stands"""
    q = floor_of(n, more); xs, zs = [p[0] for p in q], [p[1] for p in q]; out = []
    for _ in range(count * tries):
        if len(out) >= count: break
        x, z = R.uniform(min(xs), max(xs)), R.uniform(min(zs), max(zs))
        if inside(q, x, z) and clear(x, z, r) and all(math.hypot(x - p[0], z - p[1]) > 5.5 for p in out): out.append((x, z))
    return out
FEET = {CINEMA: (118, 112, 100), COACH: (134, 128, 116), BUS: (112, 112, 108), MARKET: (142, 132, 110)}
for n in range(9):
    a = MID[n][2]; q = floor_of(n, -1.5); feet = [(x, z) for x, z, y in WAY if y == 2.0 and inside(q, x, z)]; near = [p for p in feet if math.hypot(p[0] - MID[n][0], p[1] - MID[n][1]) < 25]
    with world(0, 0):
        for p in feet:
            if p not in near and near: t = min(near, key=lambda t: math.dist(t, p)); lane(*p, *t, 3.0, FEET.get(n, (146, 128, 98)), 120); lane(*p, *t, 1.6, FEET.get(n, (156, 138, 108)), 110)
    for i, (x, z) in enumerate(some(n, 9, 2.3)):
        with world(x, z, a + R.choice([0, 0, D(8), D(-11)])):
            if i % 3 == 0: crate(0, 0, 2.0, 1.2, R.choice(['wood', 'wood', 'grey'])); crate(1.15, .1, 2.0, .9, 'jute', layer=SACK)
            elif i % 3 == 1: stack(0, 0, 2.2, .9, 2.0, 'jute', SACK, 1.15)
            else: crate(0, 0, 2.0, 1.25, R.choice(['wood', 'jute', 'wood']))
    for x, z in some(n, 7, 1.5, .8):
        with world(x, z): plant(R.choice([BANANA, BANANA, BAMBOO if n == TIMBER else BANANA, TUFT]), 0, 0, 2.0, .95)
    for x, z in some(n, 3 if n in (TEA, PUMP, TIMBER) else 1, 3.4, 3): 
        with world(x, z): tree(0, 0, 2.0, R.uniform(.9, 1.2)); take(0, 0, .5, .5)
    for k in range(4):
        S = SIDE[n][k]; free_u = lambda u: min([abs(u - r) for r in S.ramps] + [abs(u - S.gate) if S.gate is not None else 99, 99 if S.kind != 'cart' else abs(u) - 6]) > 3.6
        with S.frame():
            half = S.L / 2 - 6; y = {-3.9: 6.8, -6.7: 5.6, -8.9: 4.4, -11.1: 3.2} if S.kind == 'steps' else {-3.9: 6.8, -6: 6.8} if S.kind == 'wall' else {}
            if S.kind == 'bank' and n == TEA: y = {}
            elif S.kind in ('bank', 'cart'): y = {v: 8.0 - (abs(v) - 2) * 6.15 / 14.4 - .1 for v in (-3.9, -7, -11)}
            u = -half + R.uniform(0, 5)
            while y and u < half:
                v = R.choice(list(y)[:2])
                if free_u(u): (palm if R.random() < .55 else tree)(u, v, y[v])
                u += R.choice([7, 9, 13, 17])
            for _ in range(20 if y else 0):
                u, v = R.uniform(-half - 2, half + 2), R.choice(list(y))
                if free_u(u): plant(TUFT, u, v + R.uniform(-.7, .7), y[v] if S.kind in ('steps', 'wall') else 8.0 - (abs(v) - 2) * 6.15 / 14.4 - .2, R.uniform(.8, 1.3), R.choice(['rice', 'grass', 'leaf']))
            if not S.outer:
                for u in (-half * .55, half * .6):
                    if free_u(u): crate(u, 2.7, H['path'], 1.1, R.choice(['wood', 'wood', 'jute']), group('loose', -1))
            if k in (SOUTH, EAST) and not S.outer:                      # lamps with two wires along the inner dykes
                last = None
                for f in (-.96, -.4, .22, .96):
                    u = f * (S.L / 2 - 3); u += 3.4 if min(abs(u - r) for r in S.ramps) < 2.6 else 0
                    post(u, 3.2, 8, 14.4, .11, 'dark', PLANK); slab(u - .06, 2.3, u + .06, 4.1, 14.05, 13.9, 'dark', PLANK, DETAIL)
                    if last is not None:
                        for e in (2.4, 4.0): add(WIRE, (last, 14.0, e), (u, 14.0, e), 'dark', PLASTER, DETAIL)
                    last = u
for n, spots in ((COACH, ((3, 2.7), (-8, -1), (-6.4, 2.5))), (BUS, ((9, -2.6), (3, -3.4), (-1.6, 3), (11.4, .4))), (CHILLI, ((3, -9), (-3.4, -8), (3, 9), (-3, 6))), (MARKET, ((4, 4), (-4.4, -3)))):
    a = {COACH: D(4), BUS: D(-1), CHILLI: D(3), MARKET: 0}[n]
    with place(n):
        with frame(*{COACH: (0, 1), BUS: (1, -6), CHILLI: (-1, 0), MARKET: (-9, -2)}[n], a):
            for u, v in spots: crate(u, v, K, 1.15, R.choice(['wood', 'jute', 'wood']))
with world(0, 0):                                                       # the ring road: lamps outside, trees on its slope, carts' loads as cover
    for i, (x, z, ox, oz) in enumerate(resample(ring_line(0), 21.0)):
        if all(math.hypot(x - m[0][0], z - m[0][1]) > 16 for m in MOUTHS.values()):
            with world(x, z, math.atan2(ox, oz)):
                post(0, 10.5, 8, 14.2, .11, 'dark', PLANK); slab(-.05, 8.7, .05, 10.6, 14.1, 13.98, 'dark', PLANK, DETAIL); slab(-.2, 8.5, .2, 9.1, 13.98, 13.8, 'marigold', PANEL, DETAIL)
                if i % 3 != 1: (palm if i % 2 else tree)(8.5, 14.2, 6.2)
                if i % 4 == 2: crate(5.5, R.choice([4.6, 9.4]), 8.0, 1.2, R.choice(['wood', 'grey', 'wood']))
                way((0, 7.2, 8.0), (10.5, 7.2, 8.0))
def blob(u, v, hw, hd, y, a, col, paint):
    with frame(u, v, a): slab(-hw, -hd, hw, hd, y, -.2, col, EARTH, G, paint=paint)
# ---- twenty landings along the shore, each with a pier, stone stairs up the bank and one way to the ring road
def boat(u, v, y, a, col='wood'):
    with frame(u, v, a):
        for b, w, h, yy, c in ((0, .72, .12, .15, 'dark'), (.78, .1, .34, .4, col), (-.78, .1, .34, .4, col)): add(BOX, (0, y + yy, b), (2.7, h, w), c, PLANK, 0)
        for s in (1, -1): add(BOX, (s * 3.2, y + .62, 0), (.8, .12, .5), col, PLANK, 0, 0, s * .45)
        add(BOX, (-.6, y + 1.5, 0), (1.2, .06, .95), 'jute', THATCH, 0)
runs = []
for line in edge:
    L = sum(math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(line, line[1:])); runs.append((L, line))
total = sum(L for L, _ in runs); m0 = round(20 * runs[0][0] / total); spots = []
for (L, line), m in zip(runs, (m0, 20 - m0)): r = resample(line, L / (2 * m), False); spots += [r[2 * i + 1] for i in range(m)]
def bank_y(v): return 4.79 - .3729 * (v + .05)
def room(x, z, ox, oz, lim=199.0): return min(((lim - abs(p)) / abs(q) if p * q > 0 and abs(q) > .05 else 99) for p, q in ((x, ox), (z, oz)))
def village(name, end):
    """what the people of a river place live from; u along the shore, v out to the river, the land's edge at 0"""
    if name == 'FERRY ROPE':                                            # a raft on a rope over the river
        for u in (-3.4, 3.4): post(u, 9.6, .2, 5.4, .22, 'dark', BARK); add(WIRE, (u * .5, 5.1, 9.6), (1.9, .3, .035), 'jute', SACK, DETAIL)
        with frame(-6.2, end - 1.6, D(4)):
            slab(-3.4, -2.2, 3.4, 2.2, 1.2, .5, 'wood', PLANK)
            for s in (-1, 1): slab(-3.3, s * 2.1 - .06, 3.3, s * 2.1 + .06, 2.2, 2.1, 'dark', PLANK, DETAIL); [slab(u - .06, s * 2.1 - .06, u + .06, s * 2.1 + .06, 2.2, 1.2, 'dark', PLANK, DETAIL) for u in (-3.2, 0, 3.2)]
            crate(1.6, .4, 1.2, 1.1, 'jute')
    elif name == 'RICE STEPS':                                          # flooded fields in low earth rims
        for j, (u0, v0) in enumerate(((15, -11.4), (15, -5.6), (24.6, -11.4), (24.6, -5.6))):
            u1, v1 = u0 + 9, v0 + 5.2; stroke([(u0, v0), (u1, v0), (u1, v1), (u0, v1)], (96, 132, 104), 255, 5.0); take((u0 + u1) / 2, (v0 + v1) / 2, 4.6, 2.7)
            for q in ((u0, v0, u1, v0 + .4), (u0, v1 - .4, u1, v1), (u0, v0, u0 + .4, v1), (u1 - .4, v0, u1, v1)): slab(*q, 5.06, 4.7, 'clay', EARTH, G, paint=(128, 116, 82))
            for i in range(9):
                for k in range(3): plant(TUFT, u0 + 1 + i * .9 + R.uniform(-.2, .2), v0 + 1.1 + k * 1.5, 4.8, 1.0, 'rice')
    elif name == 'BOAT STEPS':                                          # broad stone steps down to the water
        for i in range(7): slab(5.4, i * 1.72 - .3, 21, i * 1.72 + 1.6, 4.87 - i * .64, 3.4 - i * .64, 'cream' if i % 2 else 'moss', STONE, G, paint=STONES if i % 2 else (150, 142, 120))
        for u in (5.4, 21): slab(u - .5, -.6, u + .5, 5, 5.7, 3, 'moss', STONE); slab(u - .5, 5, u + .5, 11.6, 3.3, -.5, 'moss', STONE)
        take(13.2, 5.4, 8.6, 6.4); boat(10, end - 1.2, .62, D(8), 'red'); boat(16.4, end - 1.6, .62, D(-6), 'marigold')
        way((13.2, -1.4, 4.87), (13.2, .6, 4.87))
    elif name == 'BETEL ROWS':                                          # leaves climbing in tall straight rows
        for i in range(5):
            v = -12.4 + i * 2.5; slab(15.4, v - .28, 26.4, v + .28, 6.75, 4.75, 'leaf' if i % 2 else 'grass', LEAVES); take(21, v, 5.6, .5)
            for u in (15.4, 20.9, 26.4): post(u, v, 4.8, 7.3, .07, 'wood', BARK, DETAIL)
    elif name == 'SALT PANS':                                           # white pans and heaps of salt
        for i in range(3):
            for j in range(2):
                u0, v0 = 15 + i * 6.6, -11.6 + j * 5.6; stroke([(u0, v0), (u0 + 6.1, v0), (u0 + 6.1, v0 + 5.1), (u0, v0 + 5.1)], (206, 210, 204) if (i + j) % 2 else (168, 190, 188), 255, 5.0); slab(u0 - .3, v0 - .3, u0 + 6.3, v0, 5.05, 4.7, 'clay', EARTH, G, paint=(146, 132, 98)); slab(u0 - .3, v0, u0, v0 + 5.3, 5.05, 4.7, 'clay', EARTH, G, paint=(146, 132, 98))
        for u, v, r in ((17, -8.6, 1.35), (24, -10, 1.6), (30.6, -3.4, 1.5), (22, -2.6, 1.2)): post(u, v, 4.78, 4.8 + r * .95, r, 'white', PLASTER, SOLID, r * .16); take(u, v, r, r)
    elif name == 'WASHING STONES':                                      # flat stones at the water, cloth on the lines
        for i in range(6): slab(5 + i * 2.7, 8.2 + (i % 2) * .5, 6.7 + i * 2.7, 10 + (i % 2) * .5, bank_y(8.4) + .32, .4, 'grey', STONE)
        for j in range(3):
            v = -11.6 + j * 2.9
            for u in (15, 25): post(u, v, 4.8, 7.1, .08, 'wood', BARK, DETAIL)
            add(WIRE, (20, 7.0, v), (5, .28, .025), 'jute', SACK, DETAIL)
            for i in range(5): u = 16.2 + i * 1.9; slab(u - .75, v - .03, u + .75, v + .03, 6.86, 5.3 + R.uniform(0, .4), R.choice(['teal', 'marigold', 'white', 'red', 'river']), PLASTER, DETAIL)
    elif name == 'LOTUS POND':                                          # a pond in a rim of stone, lotus on it
        u0, v0, u1, v1 = 15.4, -13, 28.4, -3.4; stroke([(u0, v0), (u1, v0), (u1, v1), (u0, v1)], (62, 104, 92), 255, 5.0); take((u0 + u1) / 2, (v0 + v1) / 2, 7, 5.4)
        for q in ((u0 - .5, v0 - .5, u1 + .5, v0), (u0 - .5, v1, u1 + .5, v1 + .5), (u0 - .5, v0, u0, v1), (u1, v0, u1 + .5, v1)): slab(*q, 5.35, 4.6, 'moss', STONE)
        sheet(2, [(u0, v0, 5.02), (u1, v0, 5.02), (u1, v1, 5.02), (u0, v1, 5.02)])
        for i in range(26):
            u, v, r = R.uniform(u0 + .8, u1 - .8), R.uniform(v0 + .8, v1 - .8), R.uniform(.35, .7); post(u, v, 5.02, 5.07, r, 'leaf' if i % 3 else 'rice', LEAVES, DETAIL)
            if i % 3 == 0: post(u + .2, v, 5.07, 5.42, .05, 'white', PLASTER, DETAIL, .2)
    elif name == 'NET RACKS':                                           # a great net on four poles over the water, nets hung up to dry
        for s in (-1, 1): post(-7 + s * 2.2, 8.8, .3, 7.6, .16, 'wood', BARK); add(WIRE, (-7 + s * 1.9, 6.3, 12.6), (3.6, .5, .03), 'jute', SACK, DETAIL, Q)
        slab(-9.4, 8.7, -4.6, 8.95, 7.7, 7.45, 'wood', PLANK, DETAIL)
        for i in range(5): add(WIRE, (-7, 3.4, 10.6 + i * 1.5), (2.7, 1.0, .03), 'jute', SACK, DETAIL); add(WIRE, (-9 + i, 3.4, 13.6), (3, 1.0, .03), 'jute', SACK, DETAIL, Q)
        for j in range(3):
            v = -11.4 + j * 3
            for u in (15, 20, 25): post(u, v, 4.8, 6.9, .08, 'wood', BARK, DETAIL)
            for k in range(4): slab(15, v - .03, 25, v + .03, 6.85 - k * .42, 6.8 - k * .42, 'river', SACK, DETAIL)
villages = {}
for name, x, z in OUTER: villages[min((i for i in range(20) if i not in villages), key=lambda i: math.hypot(spots[i][0] - x, spots[i][1] - z))] = name
HUTS = {'FERRY ROPE': ('teal', 'rust'), 'RICE STEPS': ('cream', 'rust'), 'BOAT STEPS': ('white', 'red'), 'BETEL ROWS': ('clay', 'bottle'), 'SALT PANS': ('white', 'slate'), 'WASHING STONES': ('cream', 'brick'), 'LOTUS POND': ('river', 'brick'), 'NET RACKS': ('wood', 'river')}
for i, (x, z, ox, oz, deep) in enumerate(spots):
    with world(x, z, math.atan2(ox, oz)):
        end = min(16.4, room(x, z, ox, oz)); at = min(12.6, end - 1.6); wide = 1.3
        slab(-wide, 8.7, wide, end, 1.35, 1.1, 'wood', PLANK); ramp(0, 9.6, 1.2, 0, -.2, 4.87, 3.2, 'cream', STONE, flags=G, paint=STONES); slab(-1.6, -deep - .4, 1.6, 0, 4.87, 4.4, 'cream', STONE, G, paint=STONES); ramp(0, -deep + .5, 4.6, 0, -deep - 6.0, 8.06, 3.2, 'cream', STONE, flags=G, paint=STONES)
        for v in (11.5, end - .3):
            for s in (-1, 1): post(s * (wide + .1), v, -.5, 2.3, .1, 'dark', PLANK, DETAIL)
        for s in (-1, 1): post(s * 2.0, -deep - 5.4, 7.6, 10.4, .12, 'dark', PLANK); slab(s * 2.0 - .22, -deep - 5.62, s * 2.0 + .22, -deep - 5.18, 10.8, 10.4, 'marigold', PANEL, DETAIL)
        X, Z = W(0, at); landings.append((X, 1.35, Z, math.atan2(-ox, -oz))); take(0, 4, 2.4, 14 + deep / 2)
        way((0, at, 1.35), (0, 4, bank_y(4)), (0, -1.5, 4.87), (0, -deep + .8, 4.87), (0, -deep - 7.2, 8.0)); boat(R.choice([-4.2, 4.2]), end - 2.5, .62, Q + R.uniform(-.3, .3), R.choice(['teal', 'brick', 'wood']))
        if i in villages:
            name = villages[i]; col, rcol = HUTS[name]; wl = PLANK if col == 'wood' else PLASTER; X, Z = W(0, -5); places.append((name, X, Z, '', -1, (0,) * 8, 0, (0, 0, 0)))
            house(-9.5, -4.6, 7, 5.8, 4.8, D(3), col, 'gable', rcol, wall=wl); house(9.8, -4.9, 7, 5.8, 4.8, D(-4), 'cream' if col != 'cream' else 'clay', 'gable', rcol); house(-19.5, -4.4, 6, 5.2, 4.8, D(8), 'wood', 'shed', 'river', wall=PLANK)
            for u, v in ((-5.2, -9), (5, -1.4), (15.4, -6), (-14.6, -7.4)): crate(u, v, 4.8, 1.15, R.choice(['wood', 'jute']))
            village(name, end); boat(6.6, end - 1.4, .62, Q, 'teal'); way((-14, -8.4, 4.8), (-5, -1.6, 4.8), (5, -8.6, 4.8), (15, -2, 4.8), (3.4, -4, 4.8), (-4.4, -5, 4.8), (-23.6, -5, 4.8))
PL = places; places = []
for n in range(9):
    S = SIDE[n][GATE[n]]
    with S.frame(): gx, gz = W(S.gate, 0)
    places.append((NAMES[n], MID[n][0], MID[n][1], 'SWNE'[GATE[n]], n, tuple(c for p in CREST[n] for c in p), MID[n][2], (gx, gz, S.yaw)))
places += PL
# the river land's green: palms, trees and reeds, mud flats before the bank, sand bars in the river arm
for line in edge:
    for x, z, ox, oz, deep in resample(line, 7.0, False)[1:-1]:
        a = math.atan2(ox, oz)
        with world(x, z, a):
            u, v = R.uniform(-3, 3), -R.uniform(.5, max(deep - 1, 1)); p = W(u, v)
            if R.random() < .5 and clear(*p, 2.0): (palm if R.random() < .7 else tree)(u, v, 4.8); take(u, v, .4, .4)
            u, v = R.uniform(-3, 3), R.uniform(2, 10); p = W(u, v)
            if R.random() < .34 and clear(*p, 2.2): palm(u, v, bank_y(v) - .15)
            for _ in range(3):
                u, v = R.uniform(-3.5, 3.5), R.uniform(9.5, 13.5); p = W(u, v)
                if clear(*p, .4): plant(TUFT, u, v, bank_y(v) - .1, R.uniform(1.1, 1.8), R.choice(['rice', 'grass', 'leaf']))
            u, v = R.uniform(-3.5, 3.5), -R.uniform(0, max(deep, 1)); p = W(u, v)
            if clear(*p, .6): plant(R.choice([TUFT, TUFT, BANANA]), u, v, 4.8, R.uniform(.9, 1.4), R.choice(['rice', 'grass', 'leaf']))
            if R.random() < .3 and room(x, z, ox, oz) > 19 and clear(*W(0, 16), 4): b = R.uniform(-.2, .2); south = oz > .6; [blob(R.uniform(-4, 4), 15 + R.uniform(-.8, 1.4), R.uniform(3.4, 6), R.uniform(1.6, 2.6), R.uniform(.86, 1.02), D(R.uniform(-24, 24)), 'sand' if south else 'mud', SAND if south else MUD) for _ in range(3)]
for a, b, zz in ((TEA, COACH, -108), (TIMBER, MARKET, -6), (CINEMA, PUMP, 112)):
    p, q = SIDE[a][EAST], SIDE[b][WEST]; f = lambda S: S.a[0] + (S.b[0] - S.a[0]) * (zz - S.a[1]) / (S.b[1] - S.a[1]); x = (f(p) + f(q)) / 2
    with world(x, zz, p.yaw - Q):
        for i, (w, d, y) in enumerate(((5.6, 13, 5.12), (4.2, 9.6, 5.32), (2.6, 6, 5.5))): slab(-w / 2 + i * .2, -d / 2, w / 2 + i * .2, d / 2, y, 4.2, 'sand', EARTH, G, paint=SAND)
        for u, v in ((-1.2, -4), (1.4, 3.6), (.4, -5.4), (-1.6, 4.6), (1, -3)): plant(TUFT, u, v, 5.2, 1.5, 'rice')
        boat(.6, 1, 5.5, D(78), 'brick')
# ---- the ways of the bots: points a body can stand on, joined where the straight way between two of them is free
def axes(yaw, p):
    cy, sy, cp, sp = math.cos(yaw), math.sin(yaw), math.cos(p), math.sin(p)
    return (cy * cp, sp, -sy * cp), (-cy * sp, cp, sy * sp), (sy, 0.0, cy)
def solids():
    out = []
    for s in shapes:
        t, fl, la, g, col, c, h, yaw, p = s
        if not fl & SOLID or t in (PRISM, WIRE): continue
        if t in (PALM, TREE): c, h, yaw, p = (c[0], c[1] + 1.6, c[2]), (h[2], 1.6, h[2]), 0.0, 0.0
        if t == POST: h = (h[0], h[1], h[0])
        out.append((c, h, axes(yaw, p), g))
    return out
SOL = solids(); cells = {}
for i, (c, h, a, g) in enumerate(SOL):
    e = [sum(abs(a[j][q]) * h[j] for j in range(3)) for q in range(3)]
    for X in range(int((c[0] - e[0] + 210) // 5), int((c[0] + e[0] + 210) // 5) + 1):
        for Z in range(int((c[2] - e[2] + 210) // 5), int((c[2] + e[2] + 210) // 5) + 1): cells.setdefault((X, Z), []).append(i)
def column(x, z):
    """the solid pieces over one point of the ground: (bottom, top)"""
    out = []
    for i in cells.get((int((x + 210) // 5), int((z + 210) // 5)), ()):
        c, h, a, g = SOL[i]; dx, dz = x - c[0], z - c[2]; lo, hi = -1e9, 1e9; ok = True
        for j in range(3):                                              # the upright line in the box's own axes
            o = a[j][0] * dx + a[j][2] * dz; d = a[j][1]
            if abs(d) < 1e-6:
                if abs(o) > h[j]: ok = False; break
            else: t0, t1 = sorted(((-h[j] - o) / d, (h[j] - o) / d)); lo, hi = max(lo, t0), min(hi, t1)
        if ok and lo < hi: out.append((c[1] + lo, c[1] + hi))
    return out
def walk(x0, y0, z0, x1, z1, side_r=.42):
    """the height at the end of the straight way, or None when a body of 0.42 m can not go it"""
    L = math.hypot(x1 - x0, z1 - z0); m = max(2, int(L / .3)); y = y0; nx, nz = (-(z1 - z0) / max(L, 1e-6), (x1 - x0) / max(L, 1e-6))
    for i in range(m + 1):
        f = i / m; tops_ = []
        for o in (0, side_r, -side_r):
            col = column(x0 + (x1 - x0) * f + nx * o, z0 + (z1 - z0) * f + nz * o); st = [t for b, t in col if t <= y + .33]
            if not st: return None
            t = max(st)
            if any(b < max(t, y) + 1.75 and tp > max(t, y) + .33 for b, tp in col): return None
            tops_.append(t)
        if tops_[0] < y - .5: return None
        y = tops_[0]
    return y
nodes, edges, near_by = [], [], {}
def node(x, z, y):
    col = column(x, z); st = [t for b, t in col if t <= y + .4]
    if not st: return
    t = max(st)
    if t < y - .6 or any(b < t + 1.75 and tp > t + .33 for b, tp in col): return
    X, Z = int(x // 4), int(z // 4)
    if all((x - q[0]) ** 2 + (z - q[2]) ** 2 + (t - q[1]) ** 2 > 1.1 for i in range(-1, 2) for j in range(-1, 2) for q in near_by.get((X + i, Z + j), ())): nodes.append((x, t, z)); near_by.setdefault((X, Z), []).append(nodes[-1])
for x, z, y in WAY: node(x, z, y)
for cx, y, cz, w, d, k, fl, yaw in houses:
    with world(cx, cz, yaw):
        pts = [(-w / 4 * s, v * s, y) for s in (1, -1) for v in (d / 2 + 1.0, d / 4)] + [(0, 0, y)]
        if fl == 2: pts += [(w / 2 + .8, d / 2 + 1.0, y), (w / 2 + .8, -d / 2 + 1.3, y + 3.05), (w / 2 - 1.2, -d / 2 + 1.3, y + 3.05), (0, 0, y + 3.05)]
        for u, v, yy in pts: node(*W(u, v), yy)
for n in range(9):                                                      # the floors: a net of 6 m in the place's own turn
    q = floor_of(n, .8)
    with place(n):
        for i in range(-8, 9):
            for j in range(-8, 9):
                x, z = W(i * 5.6 + (j % 2) * 2.8, j * 5.0)
                if inside(q, x, z): node(x, z, 2.0)
for line in edge:
    for x, z, ox, oz, deep in resample(line, 12.0, False): node(x - ox * 2.2, z - oz * 2.2, 4.8); node(x + ox * 5, z + oz * 5, bank_y(5))
for i, a in enumerate(nodes):
    near = sorted((math.hypot(a[0] - b[0], a[2] - b[2]), j) for j, b in enumerate(nodes) if j != i and abs(a[0] - b[0]) < 21 and abs(a[2] - b[2]) < 21)[:16]; got = 0
    for d, j in near:
        if got >= 6: break
        b = nodes[j]; e = walk(a[0], a[1], a[2], b[0], b[2])
        if e is not None and abs(e - b[1]) < .35: got += 1; edges.append((i, j))
both = set(edges); edges = sorted({(min(e), max(e)) for e in both if (e[1], e[0]) in both or walk(*nodes[e[1]], nodes[e[0]][0], nodes[e[0]][2]) is not None})
adj = {}
for i, j in edges: adj.setdefault(i, []).append(j); adj.setdefault(j, []).append(i)
best = set(); left = set(range(len(nodes)))
while left:                                                             # the largest net counts, the rest is cut off
    s = {left.pop()}; todo = list(s)
    while todo:
        for j in adj.get(todo.pop(), ()):
            if j not in s: s.add(j); todo.append(j)
    left -= s; best = max(best, s, key=len)
lost = [nodes[i] for i in range(len(nodes)) if i not in best]
keep = sorted(best); new = {o: i for i, o in enumerate(keep)}; nodes = [nodes[o] for o in keep]; edges = [(new[i], new[j]) for i, j in edges if i in best and j in best]
good = [l for l in loot if any(abs(l[0] - q[0]) < 6 and abs(l[2] - q[2]) < 6 and abs(l[1] - q[1]) < .6 for q in nodes)]
# ---- the files
OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
def s8(t): b = t.encode(); return bytes([len(b)]) + b
out = bytearray(b'BAY2' + struct.pack('<10i', len(groups), len(shapes), len(places), len(landings), len(good), len(houses), len(signs), len(nodes), len(edges), len(waters)))
for g in groups: out += s8(g[0]) + struct.pack('<2b', g[1], g[2])
for t, fl, la, g, col, c, h, yaw, p in shapes: out += struct.pack('<4B3Bx8f', t, fl, la, g, col >> 16 & 255, col >> 8 & 255, col & 255, *c, *h, yaw, p)
for p in places: out += s8(p[0]) + s8(p[3]) + struct.pack('<2fi12f', p[1], p[2], p[4], *p[5], p[6], *p[7])
for l in landings: out += struct.pack('<4f', *l)
for l in good: out += struct.pack('<3fi', *l)
for q in houses: out += struct.pack('<5f2if', *q)
for q in signs: out += struct.pack('<6f3B3B', *q[:6], q[6] >> 16 & 255, q[6] >> 8 & 255, q[6] & 255, q[7] >> 16 & 255, q[7] >> 8 & 255, q[7] & 255) + s8(q[8])
for q in nodes: out += struct.pack('<3f', *q)
for e in edges: out += struct.pack('<2H', *e)
for kind, pts in waters: out += struct.pack('<i12f', kind, *(c for x, z, y in pts for c in (x, y, z)))
open(os.path.join(OUT, 'bay.bytes'), 'wb').write(out)
# ---- the ground from above: its tops from the lowest to the highest, on them the roads, lanes and mats, then shade and wet
S = 1024; PX = S / 400.0; rng = np.random.default_rng(5)
def noise(size, cells, seed):
    g = np.random.default_rng(seed).random((cells, cells)); return np.asarray(Image.fromarray((np.tile(g, (3, 3)) * 255).astype('uint8')).resize((size * 3, size * 3), Image.BICUBIC))[size:2 * size, size:2 * size] / 255.0
def px(pts, k=1): return [((x + 200) * PX * k, (z + 200) * PX * k) for x, z in pts]
def paint_ground(water, bed):
    """twice as large and made small again: soft edges"""
    img = Image.new('RGB', (2 * S, 2 * S), water); dr = ImageDraw.Draw(img, 'RGBA')
    for y, pts, rgb, al in sorted([(t, p, c, 255) for t, p, c in tops] + strokes, key=lambda q: q[0]):
        if y > .3: dr.polygon(px(pts, 2), fill=tuple(bed if rgb == 'water' else rgb) + (al,))
    return img.resize((S, S), Image.LANCZOS)
def heights(items):
    img = Image.new('F', (S, S), 0.0); dr = ImageDraw.Draw(img)
    for top, pts in sorted(items, key=lambda q: q[0]): dr.polygon(px(pts), fill=float(top))
    return np.asarray(img).astype(float)
def blur(a, r): return np.fft.irfft2(np.fft.rfft2(a) * np.exp(-2 * (math.pi * r) ** 2 * (np.fft.rfftfreq(a.shape[1])[None, :] ** 2 + np.fft.fftfreq(a.shape[0])[:, None] ** 2)), s=a.shape)
A = np.asarray(paint_ground(BED, BED)).astype(float)
gm = heights([(t, p) for t, p, c in tops]); hm = np.maximum(gm, heights([(s[5][1] + s[6][1], top_of(s)) for s in shapes if s[0] == BOX and s[1] & SOLID and not s[1] & HIDDEN and s[5][1] + s[6][1] < 26]))
shade = np.clip(1 - .11 * np.clip(blur(hm, 3.2) - gm, 0, 5) - .05 * np.clip(blur(hm, 9) - gm, 0, 5), .42, 1)
n1, n2, n3 = noise(S, 160, 1), noise(S, 44, 2), noise(S, 330, 3)
mix = np.clip((n2 * .6 + n1 * .4 - .5) * 3.0, 0, 1)[..., None]; A = A * (1 - mix * .35) + np.array([106, 98, 72]) * mix * .35
wet = np.clip((noise(S, 60, 7) * .55 + noise(S, 25, 8) * .45 - .60) * 14, 0, 1) * ((np.abs(gm - 2) < .1) | (np.abs(gm - 8) < .1) | (gm < 3.7)); A = A * (1 - wet[..., None] * .5) + np.array([100, 108, 104]) * wet[..., None] * .5
A = A * (.86 + .28 * n3[..., None]) * shade[..., None]
Image.fromarray(np.clip(A, 0, 255).astype('uint8')).save(os.path.join(OUT, 'bay_ground.png'), optimize=True)
# the map picture: the ground in flat colours and on it all that stands, seen from above, the light from the north-west
WATER, CANAL = (70, 112, 118), (78, 126, 130); M = paint_ground(WATER, CANAL); dm = ImageDraw.Draw(M, 'RGBA'); INK = (14, 35, 41)
def tint(col, k): return tuple(int(min(255, max(0, (col >> b & 255) * k))) for b in (16, 8, 0))
for t, fl, la, g, col, c, h, yaw, p in sorted(shapes, key=lambda q: q[5][1] + (q[6][1] if q[0] == BOX else 4.0)):
    X, Z = c[0] * PX + S / 2, c[2] * PX + S / 2
    if t in (TREE, PALM, BANANA, BAMBOO):
        r = h[0] * PX * (.8 if t == TREE else .75); dm.ellipse([X - r + 2, Z - r + 2, X + r + 2, Z + r + 2], fill=INK + (60,)); dm.ellipse([X - r, Z - r, X + r, Z + r], fill=tint(col, .74 if t == TREE else .9) + (255,))
        if t == TREE: dm.ellipse([X - r * .75, Z - r * .8, X + r * .35, Z + r * .3], fill=tint(col, .9) + (255,))
    elif t == POST and h[0] > .6 and p == 0: r = h[0] * PX; dm.ellipse([X - r, Z - r, X + r, Z + r], fill=tint(col, 1.05) + (255,), outline=INK + (150,))
    elif t == BOX and not fl & (GROUND | DETAIL | HIDDEN) and min(h[0], h[2]) > .1:
        q = px(top_of((t, fl, la, g, col, c, h, yaw, p))); big = h[0] * h[2] * 4 > 14 and h[0] < 60
        if big: dm.polygon([(a + 3, b + 3) for a, b in q], fill=INK + (70,))
        dm.polygon(q, fill=tint(col, 1.04 + .42 * math.sin(p) * (math.cos(yaw) - math.sin(yaw))) + (255,), outline=INK + (150,) if big else None)
M.quantize(200, dither=Image.Dither.NONE).save(os.path.join(OUT, 'bay_map.png'), optimize=True)
T = 256; yy, xx = np.mgrid[0:T, 0:T]; layers = []
def n_(c, s): return noise(T, c, 100 + s)
def lay(a): layers.append(np.clip(a * 255, 0, 255).astype('uint8'))
row = yy // 32; bx = (xx + (row % 2) * 32) % 64; joint = ((yy % 32 < 4) | (bx < 4)).astype(float); tone = np.random.default_rng(3).random((8, 9))[row, ((xx + (row % 2) * 32) // 64) % 4]
lay(.74 + .12 * n_(8, 1) + .06 * n_(64, 2) - .1 * np.clip(n_(5, 3) - .55, 0, 1)); lay((.62 + .22 * tone + .1 * n_(64, 4)) * (1 - joint) + .82 * joint)
b = xx // 42; lay(.62 + .16 * np.random.default_rng(4).random(8)[b] + .12 * np.asarray(Image.fromarray((n_(64, 5) * 255).astype('uint8')).resize((T, 8)).resize((T, T))) / 255 - .34 * (xx % 42 < 2))
lay(.68 + .2 * np.sin(xx / T * 2 * math.pi * 10) - .18 * np.clip(n_(6, 6) - .5, 0, 1) - .1 * (yy % 128 < 3)); r = yy // 32; q = ((xx + (r % 2) * 16) % 32 - 16) / 16; lay(.86 - .36 * (yy % 32) / 32 - .16 * q * q + .1 * n_(32, 7))
lay(.72 + .14 * n_(10, 8) + .08 * n_(80, 9)); lay(.64 + .2 * n_(20, 10) + .14 * n_(90, 11)); lay(.56 + .22 * n_(48, 12) + .2 * n_(110, 13)); lay(.68 + .1 * n_(12, 14) + .16 * n_(120, 15))
lay(.6 + .3 * np.asarray(Image.fromarray((n_(110, 16) * 255).astype('uint8')).resize((T, 10)).resize((T, T))) / 255 - .2 * (yy % 64 < 5)); r = yy // 43; w = (xx + r * 37) % 85; lay(.7 + .16 * np.random.default_rng(6).random((7, 4))[np.minimum(r, 6), ((xx + r * 37) // 85) % 3] + .1 * n_(50, 17) - .26 * ((yy % 43 < 3) | (w < 3)))
edge = np.minimum(np.minimum(xx, T - 1 - xx), np.minimum(yy, T - 1 - yy)); lay(np.where(edge < 26, .86, .66 + .1 * ((xx // 34) % 2)) + .1 * n_(60, 18) - .4 * ((edge >= 26) & (edge < 30)) - .25 * ((edge >= 30) & (xx % 34 < 2))); lay(.42 + .5 * n_(26, 19) * n_(60, 20) + .16 * n_(120, 21))
lay(.58 + .34 * np.asarray(Image.fromarray((n_(80, 22) * 255).astype('uint8')).resize((T, 12)).resize((T, T))) / 255); r = yy // 64; lay(.66 + .2 * np.sin((yy % 64) / 64 * math.pi) * np.sqrt(np.abs(np.sin(((xx + (r % 2) * 64) % 128) / 128 * math.pi))) + .08 * n_(120, 23)); lay(.78 + .05 * n_(10, 24) - .22 * ((xx % 64 < 2) | (yy % 128 < 2)) + .08 * n_(90, 25))
open(os.path.join(OUT, 'bay_detail.bytes'), 'wb').write(b''.join(a.tobytes() for a in layers))
print('shapes', len(shapes), 'solid', len(SOL), 'groups', len(groups), 'houses', len(houses), 'loot', len(good), 'of', len(loot), 'ways', len(nodes), len(edges), 'cut off', len(lost), 'bytes', len(out),
      'landings in the ways', sum(any(math.hypot(l[0] - q[0], l[2] - q[2]) < 1.5 for q in nodes) for l in landings))
