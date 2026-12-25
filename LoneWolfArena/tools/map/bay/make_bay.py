#!/usr/bin/env python3
"""MONSOON BAY, the big map: writes its three files (python3 make_bay.py <folder Resources/Art/map/bay>).
bay.bytes = every shape, group, place, landing, loot spot, house and way of the bots; bay_ground.png = the ground seen from
above (north up), which the map page shows too; bay_detail.bytes = sixteen small grey pictures (brick, planks, tiles ...).
x = west to east, z = north to south, y = up, in metres, the middle at 0, 0. Everything here is our own drawing."""
import math, os, random, struct, sys
import numpy as np
from PIL import Image, ImageDraw

R = random.Random(27)
H = dict(floor=2.0, t1=3.2, t2=4.4, t3=5.6, berm=6.8, path=8.0, bank1=9.0, bank=10.0, bridge=10.6, bed=4.4, keep=7.8)
SOLID, DETAIL, GROUND, LEAF = 1, 2, 4, 8
BOX, PRISM, POST, PALM, TREE, BANANA, BAMBOO, TUFT, WIRE, SIGN = range(10)
PLASTER, BRICK, PLANK, IRON, TILE, CONCRETE, EARTH, GRASS, ROAD, THATCH, STONE, CRATE, LEAVES, BARK, SACK, PANEL = range(16)
C = dict(clay=0x8F8069, river=0x6B7F70, cream=0xCFC4AB, slate=0x6E787C, brick=0x96685A, bottle=0x55695C, wood=0x8A6E50, dark=0x4B4038,
         teal=0x3E8C86, marigold=0xD29A3C, red=0xA5493A, white=0xDDD8C8, grey=0x8C8F8B, rust=0x8A5A44, grass=0x74864F, jute=0xA8946C, blue=0x5B7F92, bark=0x6A5745, palm=0x7A9A55, leaf=0x74955A, rice=0x8AA455, tea=0x5B8049)
shapes, groups, places, landings, loot, houses, signs = [], [('none', -1, -1)], [], [], [], [], []

def group(kind, a, b=-1):
    if (kind, a, b) not in groups: groups.append((kind, a, b))
    return groups.index((kind, a, b))
def add(t, c, h, col, layer=PLASTER, flags=SOLID, yaw=0.0, pitch=0.0, g=0):
    shapes.append((t, flags, layer, g, C.get(col, col) if isinstance(col, str) else col, c, h, yaw, pitch))
def slab(x0, z0, x1, z1, top, bottom=0.0, col='clay', layer=EARTH, flags=SOLID, g=0):
    x0, x1, z0, z1 = min(x0, x1), max(x0, x1), min(z0, z1), max(z0, z1)
    if x1 - x0 > 1e-6 and z1 - z0 > 1e-6 and top - bottom > 1e-6:
        add(BOX, ((x0 + x1) / 2, (top + bottom) / 2, (z0 + z1) / 2), ((x1 - x0) / 2, (top - bottom) / 2, (z1 - z0) / 2), col, layer, flags, g=g)
def ramp(x0, z0, y0, x1, z1, y1, w, col='clay', layer=EARTH, g=0, thick=0.4, flags=SOLID):
    run = math.hypot(x1 - x0, z1 - z0); L = math.hypot(run, y1 - y0); p = math.atan2(y1 - y0, run); yaw = math.atan2(-(z1 - z0), x1 - x0)
    up = (-math.cos(yaw) * math.sin(p), math.cos(p), math.sin(yaw) * math.sin(p))
    add(BOX, tuple(m - u * thick / 2 for m, u in zip(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), up)), (L / 2, thick / 2, w / 2), col, layer, flags, yaw, p, g)
def rot(k, u, v): return [(u, v), (-v, u), (-u, -v), (v, -u)][k % 4]
def sslab(cx, cz, k, u0, v0, u1, v1, top, bottom=0.0, **kw):
    a, b = rot(k, u0, v0), rot(k, u1, v1); slab(cx + a[0], cz + a[1], cx + b[0], cz + b[1], top, bottom, **kw)
def sramp(cx, cz, k, u, v0, y0, v1, y1, w, **kw):
    a, b = rot(k, u, v0), rot(k, u, v1); ramp(cx + a[0], cz + a[1], y0, cx + b[0], cz + b[1], y1, w, **kw)

def house(cx, cz, w, d, y, k, col, roof, rcol, floors=1, wall=PLASTER, trim='dark'):
    """w along the front, d deep, k quarter turns; two doors, windows; floors 2: stairs outside; roof flat, gable or shed"""
    t, hh = 0.25, 2.8
    def b(x0, z0, x1, z1, y0, y1, **kw):
        p, q = rot(k, x0, z0), rot(k, x1, z1); slab(cx + p[0], cz + p[1], cx + q[0], cz + q[1], y + y1, y + y0, **kw)
    def run(along, p, q, at, y0, ops, c):                              # one wall with its openings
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
    if floors == 2:                                                     # the stairs along the short wall, a landing at the door
        p, q = rot(k, w / 2 + 0.8, d / 2 + 0.4), rot(k, w / 2 + 0.8, -d / 2 + 2.3)
        ramp(cx + p[0], cz + p[1], y, cx + q[0], cz + q[1], y + hh + 0.25, 1.5, 'cream', CONCRETE)
        b(w / 2, -d / 2 + 0.3, w / 2 + 1.6, -d / 2 + 2.35, hh + 0.05, hh + 0.25, col='cream', layer=CONCRETE)
    top = floors * (hh + 0.25) - 0.25
    o, dw = 0.02, 0.9                                                   # the skirting: a band outside, open at the doors
    for s, at in ((1, -w / 4), (-1, w / 4)):
        for a0, a1 in ((-w / 2 - o, at - dw), (at + dw, w / 2 + o)): b(a0, s * d / 2 - o, a1, s * d / 2 + o, 0, 0.45, col=trim, layer=wall, flags=DETAIL)
    for s in (1, -1): b(s * w / 2 - o, -d / 2, s * w / 2 + o, d / 2, 0, 0.45, col=trim, layer=wall, flags=DETAIL)
    b(-w / 2 + t, -d / 2 + t, w / 2 - t, d / 2 - t, 0, 0.02, col='wood' if roof == 'gable' else 'cream', layer=PLANK if roof == 'gable' else CONCRETE, flags=DETAIL)
    if roof == 'gable':
        r = d / 2 + 0.6; rise = 0.52 * r
        for s in (1, -1):
            p, q = rot(k, 0, s * r), rot(k, 0, 0)
            ramp(cx + p[0], cz + p[1], y + top - 0.25, cx + q[0], cz + q[1], y + top - 0.25 + rise + 0.05, w + 1.0, rcol, TILE if rcol in ('brick', 'red', 'rust') else IRON, thick=0.14)
        p = (cx, y + top + (rise - 0.32) / 2, cz); add(PRISM, p, (w / 2, (rise - 0.32) / 2, d / 2), col, wall, 0, yaw=k * math.pi / 2)
        b(-w / 2, -d / 2, w / 2, d / 2, top - 0.02, top + 0.06, col='wood', layer=PLANK)
    elif roof == 'shed':
        p, q = rot(k, 0, d / 2 + 0.7), rot(k, 0, -d / 2 - 0.5)
        ramp(cx + p[0], cz + p[1], y + top + 0.1, cx + q[0], cz + q[1], y + top + 1.3, w + 0.8, rcol, IRON, thick=0.12)
        b(-w / 2, -d / 2, w / 2, -d / 2 + t, top, top + 1.1, col=col, layer=wall)
        b(-w / 2, -d / 2, w / 2, d / 2, top - 0.02, top + 0.06, col='wood', layer=PLANK)
    else:
        b(-w / 2 - 0.15, -d / 2 - 0.15, w / 2 + 0.15, d / 2 + 0.15, top, top + 0.25, col=rcol, layer=CONCRETE)
        for a in ((-w / 2 - .15, -d / 2 - .15, w / 2 + .15, -d / 2 + .05), (-w / 2 - .15, d / 2 - .05, w / 2 + .15, d / 2 + .15)): b(*a, top + 0.25, top + 0.75, col=rcol, layer=CONCRETE)
    houses.append((cx, y, cz, w, d, k, floors))
    for f in range(floors):
        for u, v in ((-w / 4 + 0.2, -d / 4), (w / 4, d / 4)) if w > 5.5 else ((0, 0),):
            p = rot(k, u, v); loot.append((cx + p[0], y + f * (hh + 0.25), cz + p[1], 1 if f == 0 else 2))
def post(x, z, y0, y1, r, col, layer=CONCRETE, flags=SOLID, r1=None): add(POST, (x, (y0 + y1) / 2, z), (r, (y1 - y0) / 2, r if r1 is None else r1), col, layer, flags)
def palm(x, z, y, h=None): h = h or R.uniform(6.5, 10); add(PALM, (x, y, z), (R.uniform(2.3, 3.1), h, 0.16), 'palm', LEAVES, SOLID | LEAF, R.uniform(0, 6.28), R.uniform(-.09, .09))
def tree(x, z, y, s=1.0, col='leaf'): add(TREE, (x, y, z), (3.0 * s * R.uniform(.85, 1.15), 6.4 * s, 0.24 * s), col, LEAVES, SOLID | LEAF, R.uniform(0, 6.28))
def plant(t, x, z, y, s=1.0, col='leaf'): add(t, (x, y, z), (1.1 * s * R.uniform(.8, 1.2), (2.4 if t == BANANA else 6.0 if t == BAMBOO else 0.8) * s * R.uniform(.85, 1.2), 0), col, LEAVES, DETAIL | LEAF, R.uniform(0, 6.28))
def crate(x, z, y, s=1.1, col='wood', g=0, layer=CRATE): slab(x - s / 2, z - s / 2, x + s / 2, z + s / 2, y + s, y, col, layer, g=g)
def sign(x, y, z, yaw, w, h, text, col, ink=0xF3EBD8): signs.append((x, y, z, yaw, w, h, C.get(col, col), ink, text))

FIELDS = [('TEA GARDEN', -1, -1), ('COACH YARD', 0, -1), ('BRICK FIELD', 1, -1), ('TIMBER YARD', -1, 0), ('MAIN MARKET', 0, 0), ('CHILLI YARD', 1, 0), ('CINEMA', -1, 1), ('PUMP HOUSE', 0, 1), ('BUS STAND', 1, 1)]
GATE_SIDE = [3, 0, 1, 3, 2, 1, 3, 2, 1]
G = SOLID | GROUND
slab(-200, -200, 200, 200, 0.0, -3.0, flags=G)
for n, (name, ix, iz) in enumerate(FIELDS):
    cx, cz = ix * 100.0, iz * 100.0; places.append((name, cx, cz, 'SWNE'[GATE_SIDE[n]], n)); gate_g = group('gate', n)
    slab(cx - 40, cz - 40, cx + 40, cz + 40, H['floor'], flags=G)
    for k in range(4):
        gate = k == GATE_SIDE[n]; nb = (ix + [0, -1, 0, 1][k], iz + [1, 0, -1, 0][k]); inner = abs(nb[0]) <= 1 and abs(nb[1]) <= 1
        def strip(v0, v1, top, bottom, half, g=0, cut=True, **kw):
            kw.setdefault('flags', G)
            if gate and cut:
                sslab(cx, cz, k, -half, v0, -3, v1, top, bottom, g=g, **kw); sslab(cx, cz, k, 3, v0, half, v1, top, bottom, g=g, **kw)
                kw.update(col='slate', layer=PLANK); sslab(cx, cz, k, -3, v0, 3, v1, top, max(bottom, H['bed']), g=gate_g, **kw)
            else: sslab(cx, cz, k, -half, v0, half, v1, top, bottom, g=g, **kw)
        riser = dict(col=['clay', 'brick', 'clay', 'brick', 'cream', 'clay', 'brick', 'cream', 'cream'][n], layer=[EARTH, STONE, BRICK, EARTH, STONE, EARTH, BRICK, STONE, STONE][n])
        strip(30, 32.2, H['t1'], 0, 32.2, cut=False, **riser); strip(32.2, 34.4, H['t2'], 0, 34.4, cut=False, **riser); strip(34.4, 36.6, H['t3'], 0, 36.6, **riser); strip(36.6, 40, H['berm'], 0, 40, **riser)
        if gate: sslab(cx, cz, k, -3, 34.4, 3, 48, H['bed'], 0, flags=G)
        strip(40, 46.0, H['path'], 0, 46.0, **riser)
        g = group('bank%d' % (1 + k % 2), n); sack = dict(col='jute', layer=SACK, flags=SOLID)
        strip(40.8, 43.6, H['bank1'], H['path'], 43.6, g, **sack); strip(41.6, 42.8, H['bank'], H['bank1'], 42.8, g, **sack)
        for u in (-16, 16):
            if inner:
                s = 8.6 / 17.95; vm = 41.6 - 3.8 / s
                sramp(cx, cz, k, u, 41.6 - 17.95, H['floor'], vm, H['berm'], 4.0, col='cream', layer=STONE); sramp(cx, cz, k, u, vm, H['berm'], 41.6, H['bridge'], 4.0, g=g, col='wood', layer=PLANK)
                if k in (0, 3):
                    m = next(i for i, f in enumerate(FIELDS) if (f[1], f[2]) == nb); bg = group('bridge', n, m)
                    sslab(cx, cz, k, u - 1.5, 41.6, u + 1.5, 58.4, H['bridge'], H['bridge'] - 0.25, col='wood', layer=PLANK, g=bg)
                    for e in (-1.55, 1.55):
                        for v in np.arange(42.5, 58.4, 3.0): sslab(cx, cz, k, u + e - .06, v - .06, u + e + .06, v + .06, H['bridge'] + 1.0, H['bridge'], col='dark', layer=PLANK, flags=DETAIL, g=bg)
                        sslab(cx, cz, k, u + e - .04, 41.6, u + e + .04, 58.4, H['bridge'] + 1.0, H['bridge'] + 0.9, col='jute', layer=SACK, flags=DETAIL, g=bg)
            else:
                s = 8.0 / 16.7; vm = 41.6 - 3.2 / s
                sramp(cx, cz, k, u, 41.6 - 16.7, H['floor'], vm, H['berm'], 4.0, col='cream', layer=STONE); sramp(cx, cz, k, u, vm, H['berm'], 41.6, H['bank'], 4.0, g=g, col='wood', layer=PLANK); sramp(cx, cz, k, u, 47.0, H['path'], 42.8, H['bank'], 4.0, g=g, col='wood', layer=PLANK)
        if inner:
            for v0, v1, y in ((46, 47, H['berm']), (47, 48, H['t3'])): sslab(cx, cz, k, -v1, v0, v1, v1, y, flags=G, layer=STONE)
            if k in (0, 3): sslab(cx, cz, k, -40, 48, 40, 52, H['bed'], flags=G)
        sramp(cx, cz, k, 0, 20.1, H['floor'], 8.0, H['keep'], 4.0, col='cream', layer=STONE)
        for u in (-27, 27): sslab(cx, cz, k, u - 1.5, 38.4, u + 1.5, 39.4, H['berm'] + 1.1, H['berm'], col='jute', layer=SACK)
        for u in (-30, 0, 30):
            if not (gate and u == 0): x, z = rot(k, u, 44.9); crate(cx + x, cz + z, H['path'], 1.15, R.choice(['wood', 'teal', 'jute']), group('loose', -1))
        # green: palms and bushes on the steps, reeds at the canal, lamps and wires along the dyke
        for u in (-34, -22, -8, 8, 22, 33):
            if R.random() < .62: x, z = rot(k, u + R.uniform(-2, 2), R.choice([38.6, 35.6])); (palm if R.random() < .6 else tree)(cx + x, cz + z, H['berm'] if max(abs(x), abs(z)) > 36.6 else H['t3'])
        for _ in range(26):
            u, v = R.uniform(-32, 32), R.choice([31.2, 33.3, 35.5, 38]); x, z = rot(k, u, v)
            if abs(abs(u) - 16) > 2.7 and not (gate and abs(u) < 4): plant(TUFT, cx + x, cz + z, {31.2: 3.2, 33.3: 4.4, 35.5: 5.6, 38: 6.8}[v], R.uniform(.8, 1.3), R.choice(['rice', 'grass', 'leaf']))
        for u in (-38, -13, 13, 38):
            x, z = rot(k, u, 40.4); post(cx + x, cz + z, 8, 14.6, .11, 'dark', PLANK, SOLID); a = rot(k, u - .9, 40.4); b2 = rot(k, u + .9, 40.4); slab(cx + a[0] - .06, cz + a[1] - .06, cx + b2[0] + .06, cz + b2[1] + .06, 14.2, 14.05, 'dark', PLANK, DETAIL)
        for u0, u1 in ((-38, -13), (-13, 13), (13, 38)):
            for e in (-.8, .8): a, b2 = rot(k, u0 + e, 40.4), rot(k, u1 + e, 40.4); add(WIRE, (cx + a[0], 14.25, cz + a[1]), (cx + b2[0], 14.25, cz + b2[1]), 'dark', PLASTER, DETAIL)
    for half, y in ((14.0, H['t1']), (12.5, H['t2']), (11.0, H['t3']), (9.5, H['berm']), (8.0, H['keep'])): slab(cx - half, cz - half, cx + half, cz + half, y, col=riser['col'], layer=riser['layer'], flags=G)
for sx in (-50, 50):
    for sz in (-50, 50): slab(sx - 10, sz - 10, sx + 10, sz + 10, H['bed'], flags=G)
for s in (-1, 1):
    for q in (-50, 50): slab(q - 10, s * 140, q + 10, s * 143.6, H['path'], flags=G, layer=STONE); slab(s * 140, q - 10, s * 143.6, q + 10, H['path'], flags=G, layer=STONE)
def frame(a, b, y, layer=EARTH): slab(-b, -b, b, -a, y, flags=G, layer=layer); slab(-b, a, b, b, y, flags=G, layer=layer); slab(-b, -a, -a, a, y, flags=G, layer=layer); slab(a, -a, b, a, y, flags=G, layer=layer)
frame(143.6, 154, H['path'], STONE); frame(154, 157, H['berm']); frame(157, 160, H['t3'])
for a, b, y in [(160, 170, 4.8), (170, 180, 3.6), (180, 190, 2.4), (190, 200, 1.2)]: frame(a, b, y)
# ---- the nine places: what stands in each of them (slots: four corners and two beside the way on each side)
def at(n, k, u, v): p = rot(k, u, v); return FIELDS[n][1] * 100 + p[0], FIELDS[n][2] * 100 + p[1]
def hs(n, k, slot, *a, **kw):
    u, v = {'c': (24.6, 24.8), 'l': (-8.4, 25.6), 'r': (8.4, 25.6)}[slot]; x, z = at(n, k, u, v); house(x, z, a[0], a[1], H['floor'], k, *a[2:], **kw)
def heap(n, k, u, v, col, layer, rows=2, s=1.1):
    for i in range(rows):
        for j in range(rows - i): x, z = at(n, k, u + (j - (rows - i - 1) / 2) * s * 1.03, v); slab(x - s / 2, z - s / 2, x + s / 2, z + s / 2, H['floor'] + (i + 1) * s * .8, H['floor'] + i * s * .8, col, layer)
def top_loot(n, spots=((5.6, 5.6), (-5.6, 5.6), (5.6, -5.6), (-5.6, -5.6))):
    for u, v in spots: x, z = at(n, 0, u, v); loot.append((x, H['keep'], z, 3))
def cover_top(n):
    for k in range(4): x, z = at(n, k, 6.6, 3.4); crate(x, z, H['keep'], 1.15, R.choice(['wood', 'jute', 'teal']))
def tank(x, z, y, legs, r, h, col):
    for a in (-1, 1):
        for b in (-1, 1): post(x + a * r * .8, z + b * r * .8, y, y + legs, .2, 'grey')
    slab(x - r, z - r, x + r, z + r, y + legs + .3, y + legs, 'grey', CONCRETE); post(x, z, y + legs + .3, y + legs + .3 + h, r, col); post(x, z, y + legs + .3 + h, y + legs + h + 1.3, r * 1.08, 'slate', IRON, SOLID, .1)
def gable_roof(n, w, d, y, col, layer=TILE):
    x, z = at(n, 0, 0, 0); r = d / 2
    for s in (1, -1): ramp(x, z + s * r, y, x, z, y + .5 * r, w, col, layer, thick=.18)
for n in range(9): top_loot(n)
K = H['keep']
# TEA GARDEN: the white drying house with four tall vents, tea rows on the floor
x, z = at(0, 0, 0, 0); house(x, z, 9, 7.5, K, 0, 'white', 'gable', 'bottle', floors=1)
for a in (-3.3, 3.3):
    for b in (-2.2, 2.2): slab(x + a - .6, z + b - .6, x + a + .6, z + b + .6, K + 12.5, K + 2.8, 'white'); post(x + a, z + b, K + 12.5, K + 14.2, 1.15, 'bottle', IRON, 0, .1)
for k, s, a in ((0, 'c', (8, 7, 'cream', 'gable', 'bottle')), (1, 'c', (8, 7, 'white', 'gable', 'river', 2)), (2, 'c', (7.5, 6.5, 'cream', 'shed', 'river')), (0, 'l', (8.4, 6, 'cream', 'gable', 'river')), (2, 'r', (9, 6.4, 'white', 'gable', 'bottle')), (3, 'l', (7, 6, 'river', 'shed', 'slate'))): hs(0, k, s, *a)
for i in range(8):
    for k, u0, u1 in ((1, 3.5, 13), (3, 3.5, 13), (3, 19, 29)):
        v = 21.6 + i * 1.12; a = at(0, k, u0, v - .34); b = at(0, k, u1, v + .34); slab(*a, *b, 2.75, 2.0, 'tea', LEAVES, 0)
# COACH YARD: the signal tower, coaches one can walk through, the workshop
x, z = at(1, 0, 0, 0)
for a in (-1.7, 1.7):
    for b in (-1.7, 1.7): post(x + a, z + b, K, K + 8, .18, 'slate', PANEL)
house(x, z, 5, 5, K + 8.2, 0, 'cream', 'gable', 'slate', wall=PLANK); slab(x - 3.4, z - 3.4, x + 3.4, z + 3.4, K + 8.2, K + 7.9, 'wood', PLANK); post(x + 3, z + 3, K, K + 16, .16, 'white', PANEL); slab(x + 3, z + 2.9, x + 5.6, z + 3.1, K + 15.2, K + 14.6, 'red', PANEL, 0)
for y0, y1, s in ((0, 4.1, -1), (4.1, 8.2, 1)): ramp(x - 3.4 * s, z - 4.6 - (s > 0) * 1.6, K + y0, x + 2.6 * s, z - 4.6 - (s > 0) * 1.6, K + y1, 1.5, 'wood', PLANK)
slab(x + 2.4, z - 6.95, x + 4.2, z - 3.8, K + 4.1, K + 3.9, 'wood', PLANK); slab(x - 4.2, z - 6.95, x - 2.4, z - 2.4, K + 8.2, K + 8.0, 'wood', PLANK)
for k, s, col in ((0, 'l', 'teal'), (0, 'r', 'cream'), (2, 'l', 'brick'), (2, 'r', 'teal'), (1, 'r', 'slate')): hs(1, k, s, 9.4, 3.3, col, 'flat', 'slate', wall=PANEL, trim='dark')
for k, a in ((0, (9, 8, 'brick', 'shed', 'slate', 1, BRICK)), (1, (9, 8, 'brick', 'shed', 'slate', 1, BRICK)), (3, (8, 7, 'cream', 'gable', 'rust', 2)), (2, (8.6, 7.6, 'slate', 'shed', 'grey', 1, IRON))): hs(1, k, 'c', *a)
hs(1, 3, 'l', 9, 7, 'brick', 'gable', 'slate', wall=BRICK)
# BRICK FIELD: the great chimney in its kiln, stacks of bricks
x, z = at(2, 0, 0, 0)
for i, (r0, r1) in enumerate(((2.3, 1.9), (1.9, 1.6), (1.6, 1.35), (1.35, 1.15))): post(x, z, K + i * 5.2, K + (i + 1) * 5.2, r0, 'brick', BRICK, SOLID, r1)
post(x, z, K + 20.8, K + 21.6, 1.5, 'cream', BRICK)
for k in range(4):
    for u0, u1 in ((-5.4, -1.2), (1.2, 5.4)): a = at(2, k, u0, 4.4); b = at(2, k, u1, 5.4); slab(*a, *b, K + 1.5, K, 'brick', BRICK)
for k, s, a in ((0, 'c', (8, 7, 'brick', 'gable', 'rust', 1, BRICK)), (2, 'c', (8, 7, 'brick', 'gable', 'rust', 2, BRICK)), (3, 'c', (8, 7.5, 'clay', 'shed', 'rust', 1, BRICK)), (1, 'l', (8, 6, 'clay', 'gable', 'red', 1, BRICK)), (3, 'r', (9, 6.6, 'brick', 'shed', 'slate', 1, BRICK)), (0, 'l', (7, 6, 'cream', 'gable', 'red'))): hs(2, k, s, *a)
for k in range(4):
    for u, v in ((9, 24), (9, 27.5), (22.5, 21.5), (26, 26))[(k in (0, 2, 3)) * 0:2 if k in (0, 2, 3) else 4]:
        if not (k == 3 and u == 9): a = at(2, k, u - 1.7, v - .7); b = at(2, k, u + 1.7, v + .7); slab(*a, *b, 2 + R.choice([1.2, 1.7, 2.3]), 2, 'brick', BRICK)
# TIMBER YARD: the gantry crane over the stacks
x, z = at(3, 0, 0, 0)
for a in (-7.2, 7.2):
    for b in (-2.2, 2.2): slab(x + a - .25, z + b - .25, x + a + .25, z + b + .25, K + 12, K, 'marigold', PANEL)
    slab(x + a - .3, z - 2.5, x + a + .3, z + 2.5, K + 12.5, K + 12, 'marigold', PANEL)
slab(x - 10, z - .5, x + 10, z + .5, K + 13.5, K + 12.5, 'marigold', PANEL); slab(x + 1, z - .9, x + 3, z + .9, K + 12.5, K + 11.6, 'dark', PANEL); slab(x + 1.95, z - .05, x + 2.05, z + .05, K + 11.6, K + 5, 'dark', PANEL, 0)
def logs(x, z, y, k, length=5.0, rows=3):
    for i in range(rows):
        for j in range(rows - i):
            p = rot(k, 0, (j - (rows - i - 1) / 2) * .86); add(POST, (x + p[0], y + .42 + i * .74, z + p[1]), (.42, length / 2, .42), R.choice(['bark', 'wood']), BARK, SOLID, k * math.pi / 2, math.pi / 2)
logs(x, z + 1.2, K, 0, 7); logs(*at(3, 0, -5, -5), K, 0, 4, 2)
for k, s, a in ((0, 'c', (8.4, 7, 'wood', 'gable', 'slate', 1, PLANK)), (1, 'c', (8, 7, 'wood', 'gable', 'rust', 2, PLANK)), (2, 'c', (9, 8, 'slate', 'shed', 'rust', 1, IRON)), (3, 'c', (7.5, 6.5, 'cream', 'gable', 'rust')), (0, 'l', (9, 6.6, 'wood', 'shed', 'slate', 1, PLANK)), (2, 'l', (8, 6, 'wood', 'gable', 'bottle', 1, PLANK))): hs(3, k, s, *a)
for k, u, v in ((0, 8.4, 25), (1, 8.4, 24), (1, -8.4, 25), (1, 8.4, 28), (3, -8.4, 24), (2, 8.4, 25), (3, -8.4, 28)): logs(*at(3, k, u, v), 2.0, k, 7.5, R.choice([2, 3]))
for _ in range(9): u, v = R.choice([(5, 37.5), (-5, 37.5), (24, 37.8), (-24, 37.8), (28, 35.6)]); plant(BAMBOO, *at(3, R.randrange(4), u + R.uniform(-2, 2), v), H['berm'] - .2, 1.1)
# MAIN MARKET: the hall with the lamp tower, stalls under cloth, houses of two floors
x, z = at(4, 0, 0, 0)
slab(x - 1.9, z - 1.9, x + 1.9, z + 1.9, K + 12.2, K, 'cream', STONE); slab(x - 2.2, z - 2.2, x + 2.2, z + 2.2, K + 8.2, K + 7.7, 'teal', PLASTER); slab(x - 2.3, z - 2.3, x + 2.3, z + 2.3, K + 12.7, K + 12.2, 'teal', PLASTER)
for a in (-1.6, 1.6):
    for b in (-1.6, 1.6): post(x + a, z + b, K + 12.7, K + 15, .14, 'white', PLASTER, 0)
slab(x - .7, z - .7, x + .7, z + .7, K + 14.4, K + 13, 'marigold', PLASTER, 0); post(x, z, K + 15, K + 17.6, 2.7, 'brick', TILE, 0, .1)
for k in range(4):
    for u in (-6.6, -2.4, 2.4): px, pz = at(4, k, u, 6.6); post(px, pz, K, K + 3.7, .2, 'cream', STONE)
for s in (1, -1): ramp(x, z + s * 7.8, K + 3.6, x, z + s * 1.9, K + 5.8, 15.6, 'brick', TILE, thick=.16)
for k in range(4): hs(4, k, 'c', 8.2, 7, ['cream', 'white', 'cream', 'river'][k], ['flat', 'gable', 'gable', 'flat'][k], ['cream', 'brick', 'red', 'cream'][k], floors=2)
for k, s, a in ((0, 'r', (9, 6.4, 'white', 'gable', 'brick')), (1, 'l', (8, 6.2, 'cream', 'gable', 'red')), (3, 'r', (8.6, 6.4, 'river', 'gable', 'brick'))): hs(4, k, s, *a)
def stall(n, k, u, v, col):
    px, pz = at(n, k, u, v); y = 2.0
    for a in (-1.6, 1.6):
        for b in (-1.1, 1.1): q = rot(k, a, b); post(px + q[0], pz + q[1], y, y + (2.5 if b > 0 else 2.1), .05, 'wood', PLANK, DETAIL)
    a, b = rot(k, 0, -1.6), rot(k, 0, 1.6); ramp(px + a[0], pz + a[1], y + 2.05, px + b[0], pz + b[1], y + 2.6, 4, col, SACK, thick=.06, flags=0)
    a, b = at(n, k, u - 1.4, v - .5), at(n, k, u + 1.4, v + .4); slab(*a, *b, y + .95, y, 'wood', CRATE)
    for i in range(4): q = rot(k, -1 + i * .66, R.uniform(-.3, .3)); slab(px + q[0] - .24, pz + q[1] - .24, px + q[0] + .24, pz + q[1] + .24, y + 1.2, y + .95, R.choice(['marigold', 'red', 'grass', 'cream']), SACK, DETAIL)
for i, (k, u, v) in enumerate(((0, -6.4, 24), (0, -11, 24), (0, -8.6, 28), (1, 6.4, 24), (1, 11, 24), (1, 8.6, 28), (2, -6.4, 24.4), (2, -11, 24.4), (2, 6.4, 24.4), (2, 11, 24.4), (3, -6.4, 24), (3, -11, 24), (3, -8.6, 28))): stall(4, k, u, v, ['teal', 'marigold', 'cream', 'red'][i % 4])
# CHILLI YARD: two silos, red drying mats, sacks and store houses
x, z = at(5, 0, 0, 0)
for a, col in ((-3.2, 'cream'), (3.2, 'white')): post(x + a, z, K, K + 11.5, 2.5, col); post(x + a, z, K + 7.5, K + 8.7, 2.54, 'red', PLASTER, 0); post(x + a, z, K + 11.5, K + 13.4, 2.7, 'red', IRON, 0, .2)
slab(x - .8, z - .8, x + .8, z + .8, K + 14.8, K, 'grey', PANEL)
for k, s, a in ((0, 'c', (9, 8, 'cream', 'gable', 'red')), (1, 'c', (8.4, 7, 'white', 'gable', 'red', 2)), (3, 'c', (9, 8, 'cream', 'shed', 'rust')), (2, 'c', (8, 7, 'clay', 'gable', 'rust')), (0, 'r', (9.2, 6.8, 'cream', 'gable', 'rust')), (3, 'l', (8.6, 6.4, 'white', 'shed', 'red'))): hs(5, k, s, *a)
for k, u, v, w in ((0, -8.4, 25.5, 4.4), (1, 8.4, 25.5, 4.4), (2, 8.4, 25.5, 4.4), (2, -8.4, 25.5, 4.4), (3, 8.4, 25.5, 4.4)): a, b = at(5, k, u - w, v - 3.4), at(5, k, u + w, v + 3.4); slab(*a, *b, 2.06, 2.0, 'red', SACK, 0); heap(5, k, u, v - 1.5, 'jute', SACK, 3, .9)
# CINEMA: the tall front, the fin with its name, the hall behind it
x, z = at(6, 0, 0, 0); house(x, z - 1.2, 13, 9.5, K, 0, 'cream', 'flat', 'cream', floors=2)
for w, h in ((13.4, 8.4), (9.4, 10.2), (5.4, 12)): slab(x - w / 2, z + 3.55, x + w / 2, z + 4.05, K + h, K + 5.8, 'white')
slab(x - .5, z + 4.05, x + .5, z + 5.0, K + 15.5, K + 5.8, 'red'); sign(x, K + 8.4, z + 4.12, 0, 11, 1.7, 'CINEMA', 'teal'); sign(x, K + 4.3, z + 3.62, 0, 6, .8, 'TODAY: RAIN', 'dark'); slab(x - 5, z + 3.5, x + 5, z + 5.6, K + 3.3, K + 3.05, 'teal', PLASTER)
for k, s, a in ((0, 'c', (8, 7, 'cream', 'flat', 'cream', 2)), (1, 'c', (8, 7, 'teal', 'gable', 'brick')), (2, 'c', (8, 7.4, 'white', 'gable', 'red', 2)), (3, 'c', (8, 7, 'marigold', 'flat', 'cream')), (0, 'l', (9, 6.4, 'cream', 'gable', 'brick')), (2, 'r', (9, 6.4, 'slate', 'shed', 'grey')), (1, 'r', (8, 6, 'cream', 'gable', 'teal'))): hs(6, k, s, *a)
# PUMP HOUSE: the tank on its legs, fat pipes from the gate
x, z = at(7, 0, 0, 0); tank(x, z, K, 8.5, 2.7, 3.8, 'white'); post(x, z, K, K + 8.5, .4, 'teal', PANEL)
for u in (-6, 6):
    a = at(7, 2, u, 41); b = at(7, 2, u, 21); ramp(*a, 11.4, *b, 3.4, 1.3, 'teal', PANEL, thick=1.3); c = at(7, 2, u, 52); ramp(*c, 6.2, *a, 11.4, 1.3, 'teal', PANEL, thick=1.3)
for k, s, a in ((0, 'c', (8.4, 7.4, 'brick', 'gable', 'slate', 1, BRICK)), (1, 'c', (8, 7, 'cream', 'gable', 'teal', 2)), (3, 'c', (9, 8, 'brick', 'shed', 'slate', 1, BRICK)), (2, 'c', (7.6, 6.6, 'cream', 'gable', 'slate')), (0, 'l', (9.2, 7, 'brick', 'gable', 'slate', 1, BRICK)), (1, 'l', (8, 6, 'cream', 'shed', 'river')), (3, 'r', (8, 6, 'cream', 'gable', 'teal'))): hs(7, k, s, *a)
for k, u in ((0, 8.4), (1, 8.4), (3, -8.4)): px, pz = at(7, k, u, 25.5); post(px, pz, 2, 4.4, 2.3, 'grey', CONCRETE); post(px, pz, 4.4, 4.7, 2.5, 'teal', IRON, 0)
# BUS STAND: the clock tower that has stopped, buses, the long roof
x, z = at(8, 0, 0, 0); slab(x - 1.7, z - 1.7, x + 1.7, z + 1.7, K + 13, K, 'cream', STONE); slab(x - 2.1, z - 2.1, x + 2.1, z + 2.1, K + 9.4, K + 9, 'brick'); slab(x - 2.1, z - 2.1, x + 2.1, z + 2.1, K + 13.4, K + 13, 'brick'); post(x, z, K + 13.4, K + 16, 2.5, 'slate', TILE, 0, .1)
for k in range(4): px, pz = at(8, k, 0, 1.74); sign(px, K + 11.2, pz, k * 90, 2.6, 2.6, '4:15', 'white', 0x2A3438)
for k, s, col in ((0, 'l', 'red'), (0, 'r', 'marigold'), (3, 'l', 'blue'), (2, 'r', 'red')): hs(8, k, s, 9.4, 3.1, col, 'flat', 'white', wall=PANEL)
for k, a in ((0, (8, 7, 'cream', 'flat', 'cream', 2)), (1, (9, 8, 'slate', 'shed', 'grey', 1, IRON)), (2, (8, 7, 'cream', 'gable', 'brick', 2)), (3, (8, 7, 'white', 'gable', 'red'))): hs(8, k, 'c', *a)
hs(8, 1, 'l', 9, 6.4, 'cream', 'gable', 'brick')
for k in (1, 3):
    for u in (4.6, 8.4, 12.2): px, pz = at(8, k, u, 25); post(px, pz, 2, 5, .13, 'white', PANEL)
    a, b = at(8, k, 3.4, 22), at(8, k, 13.4, 28); slab(*a, *b, 5.2, 5.0, 'teal', IRON)
for n in range(9):
    if n not in (0, 1, 6): cover_top(n)
    for k in range(4):
        for u, v in ((18.6, 6.5), (18.6, -6)):
            if R.random() < .8: px, pz = at(n, k, u + R.uniform(-.5, .5), v + R.uniform(-1.5, 1.5)); crate(px, pz, 2.0, R.choice([1.0, 1.2]), R.choice(['wood', 'jute', 'teal', 'grey']))
        for u, v in ((29, 19.6), (29, 14), (19.7, 29.2), (3.9, 29.4)):
            px, pz = at(n, k, u, v)
            if R.random() < .75 and not any(abs(px - q[0]) < q[3] * .72 + 1 and abs(pz - q[2]) < q[3] * .72 + 1 for q in houses): plant(R.choice([BANANA, BANANA, BAMBOO, TUFT]), px, pz, 2.0, .9)
    for i, (sx, sz) in enumerate(((1, 1), (1, -1), (-1, 1), (-1, -1))): tree(FIELDS[n][1] * 100 + sx * 38, FIELDS[n][2] * 100 + sz * 38, H['berm'], R.uniform(1.0, 1.35))
# ---- the river land: eight small places, twenty landings with a way up, palms, reeds, the ring road
OUTER = [('FERRY ROPE', 0, -178), ('RICE STEPS', 120, -178), ('BOAT STEPS', 178, 0), ('BETEL ROWS', 178, 120), ('SALT PANS', 0, 178), ('WASHING STONES', -120, 178), ('LOTUS POND', -178, 0), ('NET RACKS', -178, -120)]
def side(k, u, v): return rot(k, u, v)
def boat(x, z, y, yaw, col='wood'):
    q = lambda a, b: (x + math.cos(yaw) * a + math.sin(yaw) * b, z - math.sin(yaw) * a + math.cos(yaw) * b)
    for b, w, h, yy, c in ((0, .72, .12, .15, 'dark'), (.78, .1, .34, .4, col), (-.78, .1, .34, .4, col)): c0 = q(0, b); add(BOX, (c0[0], y + yy, c0[1]), (2.7, h, w), c, PLANK, 0, yaw)
    for s in (1, -1): c0 = q(s * 3.2, 0); add(BOX, (c0[0], y + .62, c0[1]), (.8, .12, .5), col, PLANK, 0, yaw, s * .45)
    c0 = q(-.6, 0); add(BOX, (c0[0], y + 1.5, c0[1]), (1.2, .06, .95), 'jute', THATCH, 0, yaw)
for k in range(4):
    for u in (-150, -75, 0, 75, 150):
        def rp(v0, y0, v1, y1, **kw): a, b = side(k, u, v0), side(k, u, v1); ramp(*a, y0, *b, y1, 4.0, **kw)
        rp(162, 4.8, 154, 8.0, col='cream', layer=STONE)
        for v, y in ((170, 3.6), (180, 2.4), (190, 1.2)): rp(v + 2.5, y, v, y + 1.2, col='cream', layer=STONE)
        a, b = side(k, u - 1.1, 192.5), side(k, u + 1.1, 199.6); slab(*a, *b, 1.35, 1.15, 'wood', PLANK); p = side(k, u, 193.5); landings.append((p[0], 1.35, p[1], k * math.pi / 2 + math.pi if k % 2 == 0 else k * math.pi / 2))
        for v in (196, 199.3):
            for e in (-1.2, 1.2): p = side(k, u + e, v); post(p[0], p[1], -.5, 2.2, .1, 'dark', PLANK, DETAIL)
for name, x, z in OUTER:
    k = 0 if z > 170 else 2 if z < -170 else 3 if x > 170 else 1; places.append((name, x, z, '', -1)); u0 = {0: x, 2: -x, 3: -z, 1: z}[k]
    for u, v, w, col, rcol in ((-14, 165.2, 7, 'clay', 'rust'), (9, 165.2, 7, 'cream', 'brick'), (17, 175.2, 6, 'wood', 'river')):
        p = side(k, u0 + u, v); house(p[0], p[1], w, 6.0, 4.8 if v < 170 else 3.6, k, col, 'gable', rcol, wall=PLANK if col == 'wood' else PLASTER)
    for u, v, y in ((-6, 172.5, 3.6), (-9, 177, 3.6), (-18, 178, 3.6), (9, 183, 2.4), (-10, 186, 2.4), (20, 187, 2.4)): p = side(k, u0 + u, v); crate(p[0], p[1], y, 1.2, R.choice(['wood', 'jute']))
    for i in range(3): p = side(k, u0 - 12 + i * 9 + (4 if abs(u0 - 12 + i * 9 - round((u0 - 12 + i * 9) / 75) * 75) < 3 else 0), 197.5); boat(p[0], p[1], .7, R.uniform(0, 6.28), R.choice(['teal', 'brick', 'wood']))
def free(px, pz, r=1.6):
    u, v = (px, pz) if abs(pz) >= abs(px) else (pz, px)
    return abs(u - round(u / 75) * 75) > 3.2 and not any(abs(px - q[0]) < 5.4 + r and abs(pz - q[2]) < 5.4 + r for q in houses)
for k in range(4):
    for i in range(46):
        u, v = R.uniform(-196, 196), R.choice([163.5, 166, 173.5, 177, 183.5, 187, 192, 196]); p = side(k, u, v); y = 4.8 if v < 170 else 3.6 if v < 180 else 2.4 if v < 190 else 1.2
        if free(*p) and abs(u) < v: (palm if R.random() < .68 else tree)(p[0], p[1], y)
    for i in range(70):
        u, v = R.uniform(-198, 198), R.choice([194, 196.5, 199, 186, 176, 168]); p = side(k, u, v); y = 4.8 if v < 170 else 3.6 if v < 180 else 2.4 if v < 190 else 1.2
        if free(*p, .2) and abs(u) < v: plant(R.choice([TUFT, TUFT, TUFT, BANANA]), p[0], p[1], y, R.uniform(.9, 1.6), R.choice(['rice', 'grass', 'leaf']))
    for u in range(-140, 141, 20):
        if abs(u - round(u / 75) * 75) > 3.4: p = side(k, u, 155.5); (palm if (u // 20) % 3 else tree)(p[0], p[1], H['berm'])
        p = side(k, u + 10, 144.6)
        if min(abs(u + 10 - c - s) for c in (-100, 0, 100) for s in (-16, 16)) > 3: post(p[0], p[1], 8, 14.4, .11, 'dark', PLANK)
    for u in (-120, -62, -30, 40, 88, 128): p = side(k, u, R.choice([146.5, 151])); crate(p[0], p[1], 8.0, 1.2, R.choice(['wood', 'grey', 'teal']))
for x0, z0, x1, z1 in ((-203, -203, 203, -200), (-203, 200, 203, 203), (-203, -200, -200, 200), (200, -200, 203, 200)): slab(x0, z0, x1, z1, 40, -3, flags=SOLID | 16)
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
    if h[0] > 90: BASE = i
    for X in range(int((c[0] - e[0] + 210) // 10), int((c[0] + e[0] + 210) // 10) + 1):
        for Z in range(int((c[2] - e[2] + 210) // 10), int((c[2] + e[2] + 210) // 10) + 1): cells.setdefault((X, Z), []).append(i)
def column(x, z):
    """the solid pieces over one point of the ground: (bottom, top)"""
    out = []
    for i in cells.get((int((x + 210) // 10), int((z + 210) // 10)), ()):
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
        f = i / m; tops = []
        for o in (0, side_r, -side_r):
            col = column(x0 + (x1 - x0) * f + nx * o, z0 + (z1 - z0) * f + nz * o); st = [t for b, t in col if t <= y + .33]
            if not st: return None
            t = max(st)
            if any(b < max(t, y) + 1.75 and tp > max(t, y) + .33 for b, tp in col): return None
            tops.append(t)
        if tops[0] < y - .5: return None
        y = tops[0]
    return y
nodes, edges = [], []
def node(x, z, y):
    col = column(x, z); st = [t for b, t in col if t <= y + .4]
    if not st: return
    t = max(st)
    if t < y - .6 or any(b < t + 1.75 and tp > t + .33 for b, tp in col): return
    if all((x - q[0]) ** 2 + (z - q[2]) ** 2 + (t - q[1]) ** 2 > .8 for q in nodes): nodes.append((x, t, z))
for n in range(9):
    for k in range(4):
        for u, v, y in ((0, 22.4, 2), (9, 17.6, 2), (-9, 17.6, 2), (17.6, 17.6, 2), (16, 22.6, 2), (-16, 22.6, 2), (16, 41.9, 10.4), (-16, 41.9, 10.4), (0, 7.2, K), (6.9, 6.9, K), (3.2, 7.2, K), (-3.2, 7.2, K), (29.3, 15, 2), (29.3, 29.3, 2), (0, 29, 2), (14.4, 29.2, 2), (-14.4, 29.2, 2), (22, 19.2, 2), (19.2, 22, 2)): node(*at(n, k, u, v), y)
for cx, y, cz, w, d, k, fl in houses:
    for s in (1, -1):
        for u, v in ((-w / 4 * s, (d / 2 + 1.0) * s), (-w / 4 * s, (d / 4) * s)): p = rot(k, u, v); node(cx + p[0], cz + p[1], y)
    p = rot(k, 0, 0); node(cx + p[0], cz + p[1], y)
    if fl == 2:
        for u, v, yy in ((w / 2 + .8, d / 2 + 1.0, 0), (w / 2 + .8, -d / 2 + 1.3, 3.05), (w / 2 - 1.2, -d / 2 + 1.3, 3.05), (0, 0, 3.05)): p = rot(k, u, v); node(cx + p[0], cz + p[1], y + yy)
for k in range(4):
    for u in range(-150, 151, 15): node(*side(k, u, 149), 8.0)
    for c in (-100, 0, 100):
        for s in (-16, 16): node(*side(k, c + s, 148.2), 8.0); node(*side(k, c + s, 142), 10.0)
    for u in (-150, -75, 0, 75, 150):
        for v, y in ((152, 8), (164.5, 4.8), (168.8, 4.8), (174.5, 3.6), (178.8, 3.6), (184.5, 2.4), (188.8, 2.4), (193.6, 1.35)): node(*side(k, u, v), y)
    for name, x, z in OUTER:
        u0 = {0: x, 2: -x, 3: -z, 1: z}[k] if k == (0 if z > 170 else 2 if z < -170 else 3 if x > 170 else 1) else None
        if u0 is not None:
            for u in (-24, -20, -9, -3, 2, 15, 24): node(*side(k, u0 + u, 168.9), 4.8); node(*side(k, u0 + u, 161.4), 4.8); node(*side(k, u0 + u, 179), 3.6)
for i, a in enumerate(nodes):
    near = sorted((math.hypot(a[0] - b[0], a[2] - b[2]), j) for j, b in enumerate(nodes) if j != i and abs(a[0] - b[0]) < 24 and abs(a[2] - b[2]) < 24)[:16]; got = 0
    for d, j in near:
        if got >= 6: break
        b = nodes[j]; e = walk(a[0], a[1], a[2], b[0], b[2])
        if e is not None and abs(e - b[1]) < .35: got += 1; edges.append((i, j))
both = set(edges); edges = sorted({(min(e), max(e)) for e in both if (e[1], e[0]) in both or walk(*nodes[e[1]], nodes[e[0]][0], nodes[e[0]][2]) is not None})
adj = {}
for i, j in edges: adj.setdefault(i, []).append(j); adj.setdefault(j, []).append(i)
seen, todo = {0}, [0]
while todo:
    for j in adj.get(todo.pop(), ()):
        if j not in seen: seen.add(j); todo.append(j)
keep = sorted(seen); new = {o: i for i, o in enumerate(keep)}; nodes = [nodes[o] for o in keep]; edges = [(new[i], new[j]) for i, j in edges if i in seen and j in seen]
good = [l for l in loot if any(abs(l[0] - q[0]) < 6 and abs(l[2] - q[2]) < 6 and abs(l[1] - q[1]) < .6 for q in nodes)]
# ---- the three files
OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
def s8(t): b = t.encode(); return bytes([len(b)]) + b
out = bytearray(b'BAY1' + struct.pack('<9i', len(groups), len(shapes), len(places), len(landings), len(good), len(houses), len(signs), len(nodes), len(edges)))
for g in groups: out += s8(g[0]) + struct.pack('<2b', g[1], g[2])
for t, fl, la, g, col, c, h, yaw, p in shapes: out += struct.pack('<4B3Bx8f', t, fl, la, g, col >> 16 & 255, col >> 8 & 255, col & 255, *c, *h, yaw, p)
for p in places: out += s8(p[0]) + s8(p[3]) + struct.pack('<2fi', p[1], p[2], p[4])
for l in landings: out += struct.pack('<4f', *l)
for l in good: out += struct.pack('<3fi', *l)
for q in houses: out += struct.pack('<5f2i', *q)
for q in signs: out += struct.pack('<6f3B3B', *q[:6], q[6] >> 16 & 255, q[6] >> 8 & 255, q[6] & 255, q[7] >> 16 & 255, q[7] >> 8 & 255, q[7] & 255) + s8(q[8])
for q in nodes: out += struct.pack('<3f', *q)
for e in edges: out += struct.pack('<2H', *e)
open(os.path.join(OUT, 'bay.bytes'), 'wb').write(out)
S = 1024; PX = S / 400.0; rng = np.random.default_rng(5)
def noise(size, cells, seed):
    g = np.random.default_rng(seed).random((cells, cells)); return np.asarray(Image.fromarray((np.tile(g, (3, 3)) * 255).astype('uint8')).resize((size * 3, size * 3), Image.BICUBIC))[size:2 * size, size:2 * size] / 255.0
hm = np.zeros((S, S)); img = Image.new('RGB', (S, S), (92, 100, 74)); dr = ImageDraw.Draw(img)
def rect(x0, z0, x1, z1):
    a, b, c, d = min(x0, x1) * PX + S / 2, min(z0, z1) * PX + S / 2, max(x0, x1) * PX + S / 2 - 1, max(z0, z1) * PX + S / 2 - 1
    return [a, b, max(a, c), max(b, d)]
FLOOR = [(103, 118, 72), (126, 124, 116), (146, 110, 88), (128, 110, 84), (158, 148, 126), (158, 142, 118), (120, 122, 120), (112, 122, 88), (122, 122, 118)]
STEP = [(96, 128, 66), (112, 116, 78), (122, 104, 74), (104, 116, 70), (118, 128, 82), (128, 118, 78), (108, 118, 78), (98, 126, 76), (114, 120, 82)]
LAND = {4.8: (112, 122, 76), 3.6: (118, 134, 74), 2.4: (124, 126, 84), 1.2: (128, 116, 88)}
for t, fl, la, g, col, c, h, yaw, p in shapes:
    if t == BOX and fl & GROUND:
        top = round(c[1] + h[1], 2); r = max(abs(c[0]), abs(c[2])); n = min(range(9), key=lambda i: max(abs(c[0] - FIELDS[i][1] * 100), abs(c[2] - FIELDS[i][2] * 100))); m = max(abs(c[0] - FIELDS[n][1] * 100), abs(c[2] - FIELDS[n][2] * 100))
        q = LAND.get(top, (110, 120, 76)) if r > 156 else (150, 142, 124) if top == 8.0 else FLOOR[n] if top == 2.0 else (96, 92, 78) if top in (4.4, 0.0) and m > 34 else (166, 156, 134) if top == 7.8 else STEP[n]
        dr.rectangle(rect(c[0] - h[0], c[2] - h[2], c[0] + h[0], c[2] + h[2]), fill=q)
for a in (143.6, ): 
    for k in range(4): p, q = side(k, -152.6, 145.2), side(k, 152.6, 152.4); dr.rectangle(rect(*p, *q), fill=(104, 106, 106))
for n in range(9):
    for k in range(4):
        for u in range(-44, 44, 3): p, q = at(n, k, u, 45), at(n, k, u + 1.4, 45.2); dr.rectangle(rect(*p, *q), fill=(186, 176, 150))
        p, q = at(n, k, -21, 15), at(n, k, 21, 21); dr.rectangle(rect(*p, *q), fill=tuple(int(v * .93 + 10) for v in FLOOR[n])) if n not in (4,) else None
for k in range(4):
    for u in range(-150, 150, 8): p, q = side(k, u, 148.7), side(k, u + 3.4, 148.95); dr.rectangle(rect(*p, *q), fill=(206, 198, 172))
for k, us in ((0, 0), (2, 0)):
    for u in (-13, -4): 
        for v in (24.7, 26.4): p, q = at(1, k, -29, v), at(1, k, 14, v + .2); dr.rectangle(rect(*p, *q), fill=(88, 78, 70))
A = np.asarray(img).astype(float)
for (c, h, a, g) in SOL:
    if h[0] < 90 and c[1] + h[1] < 26:
        e = [sum(abs(a[j][q]) * h[j] for j in range(3)) for q in range(3)]; x0, z0, x1, z1 = [int(round(v)) for v in rect(c[0] - e[0], c[2] - e[2], c[0] + e[0], c[2] + e[2])]
        if x0 < S and z0 < S: hm[max(z0, 0):z1 + 1, max(x0, 0):x1 + 1] = np.maximum(hm[max(z0, 0):z1 + 1, max(x0, 0):x1 + 1], c[1] + h[1])
def blur(a, r): return np.fft.irfft2(np.fft.rfft2(a) * np.exp(-2 * (math.pi * r) ** 2 * (np.fft.rfftfreq(a.shape[1])[None, :] ** 2 + np.fft.fftfreq(a.shape[0])[:, None] ** 2)), s=a.shape)
gm = np.zeros((S, S))
for t, fl, la, g, col, c, h, yaw, p in shapes:
    if t == BOX and fl & GROUND: x0, z0, x1, z1 = [int(round(v)) for v in rect(c[0] - h[0], c[2] - h[2], c[0] + h[0], c[2] + h[2])]; gm[max(z0, 0):z1 + 1, max(x0, 0):x1 + 1] = np.maximum(gm[max(z0, 0):z1 + 1, max(x0, 0):x1 + 1], c[1] + h[1])
shade = np.clip(1 - .11 * np.clip(blur(hm, 3.2) - gm, 0, 5) - .05 * np.clip(blur(hm, 9) - gm, 0, 5), .42, 1)
n1, n2, n3 = noise(S, 160, 1), noise(S, 44, 2), noise(S, 330, 3)
mix = np.clip((n2 * .6 + n1 * .4 - .5) * 3.0, 0, 1)[..., None]; A = A * (1 - mix * .35) + np.array([106, 98, 72]) * mix * .35
wet = np.clip((noise(S, 60, 7) * .55 + noise(S, 25, 8) * .45 - .60) * 14, 0, 1) * ((np.abs(gm - 2) < .1) | (np.abs(gm - 8) < .1) | (gm < 3.7)); A = A * (1 - wet[..., None] * .5) + np.array([100, 108, 104]) * wet[..., None] * .5
A = A * (.86 + .28 * n3[..., None]) * shade[..., None]
Image.fromarray(np.clip(A, 0, 255).astype('uint8')).save(os.path.join(OUT, 'bay_ground.png'), optimize=True)
# the map picture: the ground in flat colours and on it all that stands, seen from above, the light from the north-west
M = np.asarray(img).copy(); M[(M == (96, 92, 78)).all(-1)] = (86, 126, 126); M = Image.fromarray(M); dm = ImageDraw.Draw(M, 'RGBA'); INK = (14, 35, 41)
def tint(col, k): return tuple(int(min(255, max(0, (col >> b & 255) * k))) for b in (16, 8, 0))
for t, fl, la, g, col, c, h, yaw, p in sorted(shapes, key=lambda q: q[5][1] + (q[6][1] if q[0] == BOX else 4.0)):
    X, Z = c[0] * PX + S / 2, c[2] * PX + S / 2
    if t in (TREE, PALM, BANANA, BAMBOO):
        r = h[0] * PX * (.8 if t == TREE else .75); dm.ellipse([X - r + 2, Z - r + 2, X + r + 2, Z + r + 2], fill=INK + (60,)); dm.ellipse([X - r, Z - r, X + r, Z + r], fill=tint(col, .74 if t == TREE else .9) + (255,))
        if t == TREE: dm.ellipse([X - r * .75, Z - r * .8, X + r * .35, Z + r * .3], fill=tint(col, .9) + (255,))
    elif t == BOX and not fl & (GROUND | DETAIL | 16) and min(h[0], h[2]) > .1:
        ca, sa, cp, sp = math.cos(yaw), math.sin(yaw), math.cos(p), math.sin(p); big = h[0] * h[2] * 4 > 14 and h[0] < 60
        q = [(X + (i * h[0] * ca * cp + j * h[2] * sa) * PX, Z + (-i * h[0] * sa * cp + j * h[2] * ca) * PX) for i, j in ((1, 1), (1, -1), (-1, -1), (-1, 1))]
        if big: dm.polygon([(a + 3, b + 3) for a, b in q], fill=INK + (70,))
        dm.polygon(q, fill=tint(col, 1.04 + .42 * sp * (ca - sa)) + (255,), outline=INK + (150,) if big else None)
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
print('shapes', len(shapes), 'solid', len(SOL), 'groups', len(groups), 'houses', len(houses), 'loot', len(good), 'of', len(loot), 'ways', len(nodes), len(edges), 'dropped', len(new) and len(seen), 'bytes', len(out), 'landings in the ways', sum(any(math.hypot(l[0] - q[0], l[2] - q[2]) < 1.5 for q in nodes) for l in landings))
