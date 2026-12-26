#!/usr/bin/env python3
"""MONSOON BAY, the big map: writes its files (python3 make_bay.py <folder Resources/Art/map/bay>).
bay.bytes = every shape, group, place, landing, loot spot, house, water and way of the bots; bay_ground.png = the ground seen
from above (north up); bay_map.png = the same with all that stands on it, for the small map and the map page; bay_detail.bytes
= sixteen small grey pictures (brick, planks, tiles ...) and the clouds.
x = west to east, z = north to south, y = up, in metres, the middle at 0, 0. A turn is a shape's yaw: from above against the
clock. Everything here is our own drawing."""
import json, math, os, random, struct, sys
from contextlib import contextmanager
import numpy as np
from PIL import Image, ImageDraw

R = random.Random(27)
H = dict(floor=2.0, t1=3.2, t2=4.4, t3=5.6, berm=6.8, path=8.0, bank1=9.0, bank=10.0, bridge=10.6, bed=4.4, keep=7.8, land=4.8)
SOLID, DETAIL, GROUND, LEAF, HIDDEN, LAMP, SLIME, EAVE = 1, 2, 4, 8, 16, 32, 64, 128
BOX, PRISM, POST, PALM, TREE, BANANA, BAMBOO, TUFT, WIRE, SIGN, SMOKE, BIRDS = range(12)
PLASTER, BRICK, PLANK, IRON, TILE, CONCRETE, EARTH, GRASS, ROAD, THATCH, STONE, CRATE, LEAVES, BARK, SACK, PANEL, STAIRS, BAGS = range(18)
C = dict(lamp=0xFFC46A, bulb=0xFFDF9E, neon=0xFF3018, fire=0xFF6414, green=0x2AE07A, black=0x33363A, clay=0x8F8069, river=0x6B7F70, cream=0xCFC4AB, slate=0x6E787C, brick=0x96685A, bottle=0x55695C, wood=0x8A6E50, dark=0x4B4038,
         teal=0x3E8C86, marigold=0xD29A3C, red=0xA5493A, white=0xDDD8C8, grey=0x8C8F8B, rust=0x8A5A44, grass=0x74864F, jute=0xA8946C, blue=0x5B7F92, bark=0x6A5745, palm=0x7A9A55, leaf=0x74955A, rice=0x8AA455, tea=0x5B8049, moss=0x6B7F70, sand=0xC2B08A, mud=0x7F6F58)
shapes, groups, places, landings, loot, houses, signs, waters = [], [('none', -1, -1)], [], [], [], [], [], []
pools = []                                      # the light of the lamps on the ground: x, z, height, how far, how strong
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
    if isinstance(col, str) and col not in C or not all(isinstance(i, int) for i in (flags, layer, g)): raise KeyError((col, layer, flags, g))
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
    if flags & GROUND:                                                  # (from above in strips of half a metre, each at its own height: the steps beside it stay below)
        n = max(2, int(run / .5)); a, b = -(z1 - z0) / run * w / 2, (x1 - x0) / run * w / 2
        for i in range(n):
            (p0, q0), (p1, q1) = [(x0 + (x1 - x0) * f, z0 + (z1 - z0) * f) for f in (i / n, (i + 1) / n)]; tops.append((y0 + (y1 - y0) * (i + .5) / n + .02, [W(p0 + a, q0 + b), W(p1 + a, q1 + b), W(p1 - a, q1 - b), W(p0 - a, q0 - b)], paint or (120, 118, 84)))
def drum(u, v, r, top, bottom, n, col, layer, g=0, flags=SOLID, paint=None):
    """a body with 2n sides: n boxes one walks on, each side as wide as its box"""
    b = math.pi / (2 * n)
    for i in range(n):
        with frame(u, v, i * math.pi / n): slab(-r * math.cos(b), -r * math.sin(b), r * math.cos(b), r * math.sin(b), top - .004 * i, bottom, col, layer, flags, g, paint)
def stroke(pts, rgb, alpha=255, y=2.05): strokes.append((y, [W(*p) for p in pts], rgb, alpha))
def lane(u0, v0, u1, v1, w, rgb, alpha=255, y=2.05):
    L = max(math.hypot(u1 - u0, v1 - v0), 1e-6); a, b = -(v1 - v0) / L * w / 2, (u1 - u0) / L * w / 2; stroke([(u0 + a, v0 + b), (u1 + a, v1 + b), (u1 - a, v1 - b), (u0 - a, v0 - b)], rgb, alpha, y)
KNOWN = []
def known(name, y=2.0):
    """a thing of boxes that props/place.py may draw with a finer form: props/places.json tells where each stands and which shapes it is made of"""
    def wrap(make):
        def made(u, v, *a, **more):
            n = len(shapes); make(u, v, *a, **more); X, Z = W(u, v); foot, turn = (y, a[0]) if y is not None else (a[0], a[1])
            KNOWN.append([name, round(X, 3), round(foot, 3), round(Z, 3), round(TURN[2] + turn, 4), n, len(shapes) - n])
        return made
    return wrap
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
                if a1 - a0 > 0.01 and h1 - h0 > 0.01: b(*((a0, at, a1, at + t) if along else (at, a0, at + t, a1)), y0 + h0, y0 + h1, col=c, layer=wall, flags=SOLID | EAVE)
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
        foot = .88 if col in ('cream', 'white') and wall == PLASTER and trim == 'dark' else .45
        if foot > .5: trim = ('brick', 'bottle', 'slate', 'rust', 'blue')[len(houses) % 5]
        o, dw = 0.02, 0.9                                               # the skirting: a band outside, open at the doors
        for s, at in ((1, -w / 4), (-1, w / 4)):
            for a0, a1 in ((-w / 2 - o, at - dw), (at + dw, w / 2 + o)): b(a0, s * d / 2 - o, a1, s * d / 2 + o, 0, foot, col=trim, layer=wall, flags=DETAIL)
        for s in (1, -1): b(s * w / 2 - o, -d / 2, s * w / 2 + o, d / 2, 0, foot, col=trim, layer=wall, flags=DETAIL)
        b(-w / 2 + t, -d / 2 + t, w / 2 - t, d / 2 - t, 0, 0.02, col='wood' if roof == 'gable' else 'cream', layer=PLANK if roof == 'gable' else CONCRETE, flags=DETAIL)
        if roof == 'gable':
            r = d / 2 + 0.6; rise = 0.52 * r
            for s in (1, -1): ramp(0, s * r, y + top - 0.25, 0, 0, y + top - 0.25 + rise + 0.05, w + 1.0, rcol, TILE if rcol in ('brick', 'red', 'rust') else IRON, thick=0.14)
            add(PRISM, (0, y + top + (rise - 0.32) / 2, 0), (w / 2, (rise - 0.32) / 2, d / 2), col, wall, 0)
            b(-w / 2 - .04, -d / 2 - .04, w / 2 + .04, d / 2 + .04, top - 0.06, top + 0.06, col='wood', layer=PLANK)
            if spots:                                                   # the ridge and the boards along the roof's ends
                b(-w / 2 - .54, -.17, w / 2 + .54, .17, top + rise - .3, top + rise - .12, col='dark' if rcol in ('slate', 'bottle', 'river') else 'brick', layer=CONCRETE, flags=DETAIL)
                for e in (-1, 1):
                    for s in (1, -1): ramp(e * (w / 2 + .5), s * (r + .03), y + top - .22, e * (w / 2 + .5), 0, y + top + rise - .17, .07, 'cream' if col != 'cream' else 'white', PLANK, thick=.24, flags=DETAIL)
        elif roof == 'shed':
            ramp(0, d / 2 + 0.7, y + top + 0.1, 0, -d / 2 - 0.5, y + top + 1.3, w + 0.8, rcol, IRON, thick=0.12)
            b(-w / 2, -d / 2, w / 2, -d / 2 + t, top, top + 1.1, col=col, layer=wall)
            b(-w / 2 - .04, -d / 2 - .04, w / 2 + .04, d / 2 + .04, top - 0.06, top + 0.06, col='wood', layer=PLANK)
        else:
            b(-w / 2 - 0.15, -d / 2 - 0.15, w / 2 + 0.15, d / 2 + 0.15, top, top + 0.25, col=rcol, layer=CONCRETE)
            for q in ((-w / 2 - .15, -d / 2 - .15, w / 2 + .15, -d / 2 + .05), (-w / 2 - .15, d / 2 - .05, w / 2 + .15, d / 2 + .15)): b(*q, top + 0.25, top + 0.75, col=rcol, layer=CONCRETE)
        if spots: dress(w, d, y, floors, col, roof, wall)
        X, Z = W(0, 0); houses.append((X, y, Z, w, d, int(round(-TURN[2] / (math.pi / 2))) % 4, floors, TURN[2]))
        take(0.8 if floors == 2 else 0, 0, w / 2 + (1.0 if floors == 2 else .3), d / 2 + .4)
        for f in range(floors if spots else 0):
            for p, q in ((-w / 4 + 0.2, -d / 4), (w / 4, d / 4)) if w > 5.5 else ((0, 0),):
                X, Z = W(p, q); loot.append((X, y + f * (hh + 0.25), Z, 1 if f == 0 else 2))
# ---- flat things: a panel is one sheet seen from its front (v of its frame), letters are painted strokes of it
GLYPHS = dict(A='0026 4026 1232', B='0006 0636 3633 0343 4340 0040', C='0006 0646 0040', D='0006 0636 3644 4442 4230 0030', E='0006 0646 0333 0040', F='0006 0646 0333', G='0006 0646 0040 4043 2343', H='0006 4046 0343', I='2026', J='4046 0040 0002', K='0006 0246 1340',
              L='0006 0040', M='0006 4046 0623 4623', N='0006 4046 0640', O='0006 4046 0646 0040', P='0006 0646 4643 0343', Q='0006 4046 0646 0040 2240', R='0006 0646 4643 0343 2340', S='0646 0603 0343 4340 0040', T='2026 0646', U='0006 4046 0040', V='0620 4620', W='0610 1024 2430 3046',
              X='0046 0640', Y='0623 4623 2320', Z='0646 0046 0040')
GLYPHS.update({'0': GLYPHS['O'], '1': '2026 0526', '2': '0646 4643 0343 0300 0040', '3': '0646 4046 0040 1343', '4': '0603 0343 4046', '5': '0646 0603 0343 4340 0040', '6': '0646 0006 0040 4043 0343', '7': '0646 4620', '8': '0006 4046 0646 0040 0343', '9': '0646 0603 0343 4046 0040', ':': '2122 2425', '-': '1333', ' ': ''})
def panel(u, y, v, w, h, col, layer=PLASTER, roll=0.0, flags=DETAIL, whole=0): add(SIGN, (u, y, v), (w / 2, h / 2, whole), col, layer, flags, 0.0, roll)      # whole: how large what it is a part of is (a stroke of a word)
def write_(text, u, y, v, high, col, wide=None, flags=DETAIL):
    """a word in strokes, its middle at u and y; never wider than `wide`"""
    k = high / 6; L = sum(2.4 if c in 'I1: ' else 5.7 for c in text) - 1.7
    if wide and L * k > wide: k = wide / L
    x = u - L * k / 2
    for c in text:
        narrow = c in 'I1: '; g = GLYPHS[c]
        for q in g.split():
            x0, y0, x1, y1 = (int(i) for i in q)
            if narrow: x0, x1 = x0 - 1.65, x1 - 1.65
            n = math.hypot(x1 - x0, y1 - y0) or 1; e = .5 if x0 == x1 or y0 == y1 else .2
            panel(x + (x0 + x1) / 2 * k, y + ((y0 + y1) / 2 - 3) * k, v, (n + 2 * e) * k, 1.0 * k, col, PLASTER, math.atan2(y1 - y0, x1 - x0), flags, 1.1 * high)
        x += (2.4 if narrow else 5.7) * k
def sign(u, y, v, deg, w, h, text, col, ink='cream', flags=DETAIL):
    """a board and what it says"""
    X, Z = W(u, v); signs.append((X, y, Z, deg - math.degrees(TURN[2]), w, h, C.get(col, col), C.get(ink, ink), text))
    with frame(u, v, math.radians(deg)):
        slab(-w / 2, -.05, w / 2, .05, y + h / 2, y - h / 2, col, PLANK, flags); panel(0, y + h / 2 - .05, .062, w, .1, ink, PLASTER, 0, flags); panel(0, y - h / 2 + .05, .062, w, .1, ink, PLASTER, 0, flags); write_(text, 0, y, .07, h * .56, ink, w * .88, flags)
WORDS = {0: ('TEA', 'LEAF', 'HOT TEA'), 1: ('COAL', 'TICKETS', 'STORES'), 2: ('BRICKS', 'LIME', 'KILN 9'), 3: ('TIMBER', 'NAILS', 'SAWS'), 4: ('RICE', 'SPICES', 'CLOTH', 'POTS', 'FRUIT', 'TAILOR', 'MILK', 'LAMPS'), 5: ('CHILLI', 'SALT', 'SPICES'), 6: ('TODAY', 'POSTERS', 'SNACKS'), 7: ('PUMPS', 'PIPES', 'WATER'), 8: ('TYRES', 'REPAIRS', 'SNACKS', 'TICKETS')}
TRIMS = ('teal', 'bottle', 'blue', 'brick', 'white', 'marigold'); dressed = [0]
def place_now(): X, Z = W(0, 0); return min(range(9), key=lambda n: math.hypot(X - MID[n][0], Z - MID[n][1])) if 'MID' in globals() else 0
def dress(w, d, y, floors, col, roof, wall, plain=False):
    """what makes a house one that is lived in: frames, shutters, shades, a painted foot, a word on the wall"""
    dressed[0] += 1; q = random.Random(dressed[0] * 77 + 5); trim = q.choice([t for t in TRIMS if t != col and not (col in ('cream', 'white') and t == 'white')]); X, Z = W(0, 0); near = max(abs(X), abs(Z)) < 160; n = place_now(); wx = min(1.4, w / 4); hh = 3.05
    sides = ((0, d / 2, 0, w), (0, -d / 2, math.pi, w), (-w / 2, 0, -math.pi / 2, d), (w / 2, 0, math.pi / 2, d))
    for k, (u, v, a, L) in enumerate(sides):
        with frame(u, v, a):
            for f in range(floors):
                y0 = y + f * hh; long = k < 2; ops = []
                if long: ops = [(-w / 4, 1.8, 0, 2.15) if f == 0 else (-w / 4, 1.6, .9, 2.1), (w / 4, wx, .95, 2.05)]
                elif not (f and k == 3): ops = [(0, 1.4, .95, 2.05)]
                for c, ow, a0, a1 in ops:
                    for s in (-1, 1): panel(c + s * (ow / 2 + .05), y0 + (a0 + a1) / 2, .03, .1, a1 - a0, trim, PLANK)
                    panel(c, y0 + a1 + .05, .03, ow + .2, .1, trim, PLANK)
                    if a0: slab(c - ow / 2 - .14, 0, c + ow / 2 + .14, .13, y0 + a0, y0 + a0 - .07, 'cream', CONCRETE, DETAIL)
                    if a0 and wall != IRON:                                  # shutters, open against the wall
                        lw = min(.62, ow / 2)
                        for s in (-1, 1):
                            if abs(c + s * (ow / 2 + .12 + lw)) < L / 2 and (k or f or s > 0): panel(c + s * (ow / 2 + .12 + lw / 2), y0 + (a0 + a1) / 2, .045, lw, a1 - a0 + .06, trim, PLANK if q.random() < .7 else PANEL)
                    if long and (a0 == 0 or q.random() < .5): ramp(c, .72, y0 + a1 + .16, c, -.02, y0 + a1 + .42, ow + .7, q.choice(('slate', 'rust')) if roof != 'flat' else 'cream', IRON if roof != 'flat' else CONCRETE, thick=.06, flags=DETAIL)
            if near and wall != IRON and k in (2, 3) and L > 5 and floors == 1 and q.random() < .55:       # a painted word on the blank part of a wall
                panel(0, y + 2.52, .02, L * .8, .5, trim, PLASTER); write_(q.choice(WORDS[n]), 0, y + 2.52, .035, .32, 'cream' if trim not in ('white', 'marigold') else 'dark', L * .7)
            elif long_wall(k) and q.random() < .5: panel(q.choice((-.02, .04)) * w, y + 1.5, .03, .5, .7, q.choice(('marigold', 'red', 'white', 'teal')), PLASTER, q.uniform(-.05, .05))
    for f in range(floors): lamp(0, y + f * hh + 2.45, 0, .2, .26, None, 0, 0, 'bulb')                # the light inside
    if q.random() < .8:                                                 # a lamp beside the front door
        at = -w / 4 + 1.32; slab(at - .03, d / 2, at + .03, d / 2 + .3, y + 2.32, y + 2.27, 'dark', IRON, DETAIL); lamp(at, y + 2.16, d / 2 + .26, .17, .22, None, 3.6, .62)
    if roof == 'flat':                                                  # a water tank, a line with washing, the ends of the iron
        top = y + floors * hh + .02; tu, tv = q.choice((-1, 1)) * (w / 2 - 1.1), -d / 2 + 1.1
        post(tu, tv, top, top + 1.25, .6, 'dark', IRON, DETAIL); post(tu, tv, top + 1.25, top + 1.4, .3, 'dark', IRON, DETAIL)
        for s in (-1, 1): post(s * (w / 2 - .2), d / 2 - .3, top, top + 1.9, .04, 'dark', IRON, DETAIL)
        for i in range(4): panel(-w / 2 + .9 + i * (w - 1.8) / 3.2, top + 1.35, d / 2 - .3, .7, .75, q.choice(('white', 'teal', 'marigold', 'red', 'blue')), SACK); panel_back(-w / 2 + .9 + i * (w - 1.8) / 3.2, top + 1.35, d / 2 - .31, .7, .75, 'cream', SACK)
    worn(w, d, y, floors, col, roof, wall, trim)
def long_wall(k): return k < 2
def shade(c, k): c = C.get(c, c); return sum(min(255, int((c >> b & 255) * k)) << b for b in (16, 8, 0))
def worn(w, d, y, floors, col, roof, wall, trim):
    """what rain and years leave on a house and what its people add: stains, bare bricks, a pipe, flowers at the windows, a cloth over the roof"""
    e = random.Random(dressed[0] * 131 + 9); top = floors * 3.05 - .25; r = d / 2 + .6; rise = .52 * r; n = place_now()
    for k, (u, v, a, L) in enumerate(((0, d / 2, 0, w), (0, -d / 2, math.pi, w), (-w / 2, 0, -math.pi / 2, d), (w / 2, 0, math.pi / 2, d))):
        with frame(u, v, a):
            if wall == PLASTER:
                for i in range(e.randint(3, 6)): h = e.uniform(.3, 1.3); panel(e.uniform(-.47, .47) * L, y + top - .06 - h / 2, .012, e.uniform(.1, .42), h, shade(col, e.uniform(.80, .9)))
                for i in range(e.randint(2, 4)): h = e.uniform(.12, .5); panel(e.uniform(-.42, .42) * L, y + .86 + h / 2, .013, e.uniform(.5, 1.6), h, shade(col, e.uniform(.76, .87)))
                if e.random() < .42:                                    # the plaster has come off
                    s = e.choice((-1, 1)); c = s * (L / 2 - e.uniform(.55, .95)); b = y + e.uniform(.95, 1.9)
                    for i in range(4): panel(c + e.uniform(-.3, .3), b + (i - 1.5) * .21, .017 + .001 * i, e.uniform(.45, 1.0), .26, ('brick', 'rust', 'brick', 'clay')[i], BRICK)
            if wall != IRON and (k == 0 or e.random() < .3):            # a pipe down the corner, a box with a wheel that counts
                post(L / 2 - .16, .07, y, y + top - .1, .045, e.choice(('dark', 'grey', trim)), IRON, DETAIL)
                if k == 0: slab(-L / 2 + .16, 0, -L / 2 + .5, .13, y + 1.85, y + 1.4, 'grey', IRON, DETAIL); post(-L / 2 + .33, .07, y + 1.85, y + top - .1, .018, 'dark', IRON, DETAIL)
            if k == 0 and w / 4 > 1.75: x = -w / 4 - .98 - .42; panel(x, y + 1.08, .05, .84, 2.1, trim, PLANK); panel(x, y + 1.08, .056, .62, .07, shade(trim, .7), PLANK); panel(x - .28, y + 1.1, .06, .05, .16, 'dark', IRON)       # the door leaf
            for f in range(1, floors):                                  # a box of flowers under an upper window
                if k == 0:
                    x = w / 4; wx = min(1.4, w / 4) + .1; yy = y + f * 3.05 + .86; slab(x - wx / 2, .13, x + wx / 2, .36, yy, yy - .2, 'brick', PLANK, DETAIL); c = e.choice(('marigold', 'red', 'white'))
                    for i in range(5): post(x - wx / 2 + .15 + i * (wx - .3) / 4, .245, yy - .02, yy + e.uniform(.16, .3), .16, 'leaf', LEAVES, DETAIL, .05); post(x - wx / 2 + .15 + i * (wx - .3) / 4 + .03, .28, yy + .1, yy + .27, .06, c, PLASTER, DETAIL, .03)
    for f in range(floors):                                             # on the walls inside: shelves with pots, a picture of the month, clothes on hooks
        for k in (2, 3):
            s0 = -1 if k == 2 else 1
            with frame(s0 * (w / 2 - .25), 0, -s0 * math.pi / 2):
                for s in (-1, 1):
                    x, L, yy = s * (d / 4 + .28), d / 2 - 1.2, y + f * 3.05; kind = e.randrange(5)
                    if f and k == 3 or L < .7: continue
                    if kind < 2:
                        for h in (1.25, 1.75)[:1 + kind]:
                            slab(x - L / 2, .01, x + L / 2, .27, yy + h, yy + h - .05, 'wood', PLANK, DETAIL)
                            for i in range(3): q = x - L / 2 + (i + .5) * L / 3; c = e.choice(('brick', 'marigold', 'teal', 'grey', 'white', 'rust')); (post(q, .14, yy + h, yy + h + e.uniform(.16, .3), .09, c, PLASTER, DETAIL, .07) if e.random() < .6 else slab(q - .13, .04, q + .13, .24, yy + h + .2, yy + h, c, PANEL, DETAIL))
                    elif kind == 2: panel(x, yy + 1.65, .02, .5, .7, 'white'); panel(x, yy + 1.84, .026, .44, .26, e.choice(('teal', 'marigold', 'red', 'blue'))); [panel(x - .15 + .1 * (i % 4), yy + 1.62 - .09 * (i // 4), .026, .05, .045, 'dark') for i in range(12)]
                    elif kind == 3:
                        slab(x - L / 2, .01, x + L / 2, .05, yy + 1.86, yy + 1.8, 'dark', PLANK, DETAIL)
                        for i in range(3): panel(x - L / 3 + i * L / 3, yy + 1.42, .06, .34, .8, e.choice(('red', 'white', 'teal', 'blue', 'marigold')), SACK, e.uniform(-.05, .05))
    if y < 3 and n in (0, 3, 5, 7) or y > 4:                            # grass where the wall meets the ground
        for i in range(5):
            s = e.choice((-1, 1)); long = e.random() < .5; x = e.uniform(-.48, .48)
            if not (long and abs(x * w + s * w / 4) < 1.5): kept = R.getstate(); plant(TUFT, *((x * w, s * (d / 2 + .12)) if long else (s * (w / 2 + .12), x * d)), y - .04, e.uniform(.5, .9), e.choice(('grass', 'leaf', 'rice'))); R.setstate(kept)
    if roof == 'gable' and e.random() < .5 or roof == 'shed' and e.random() < .7:         # a cloth over a leaking roof, held down with bricks; a patch of moss or new iron
        s = 1 if roof == 'shed' else e.choice((-1, 1)); u = e.uniform(-.24, .24) * w; f0, f1 = e.uniform(.12, .25), e.uniform(.62, .8); hw = e.uniform(1.0, 1.5)
        at = (lambda f: (s * r * (1 - f), y + top - .25 + f * (rise + .05) + .03)) if roof == 'gable' else (lambda f: (d / 2 + .7 - f * (d + 1.2), y + top + .1 + 1.2 * f + .03))
        (v0, y0), (v1, y1) = at(f0), at(f1); ramp(u, v0, y0, u, v1, y1, 2 * hw, e.choice(('blue', 'teal', 'blue', 'marigold')), SACK, thick=.05, flags=DETAIL)
        for f in (f0 + .03, f1 - .03):
            for q in (-.86, .1, .88): v, yy = at(f); slab(u + q * hw - .12, v - .06, u + q * hw + .12, v + .06, yy + .16, yy - .02, 'brick', BRICK, DETAIL)
        for i in range(2):
            u2 = u + (2.2 + hw) * (1 if i else -1); f0 = e.uniform(.1, .5)
            if abs(u2) < w / 2 - .4: (v0, y0), (v1, y1) = at(f0), at(f0 + .3); ramp(u2, v0, y0 - .02, u2, v1, y1 - .02, e.uniform(.8, 1.4), 'moss' if i else 'rust', EARTH if i else IRON, thick=.04, flags=DETAIL)
    if roof == 'flat':                                                  # a bed of ropes under the sky, a box that cools the room
        t = y + floors * 3.05; u, v = e.uniform(-.15, .15) * w, -d / 2 + 1.5
        slab(u - .95, v - .45, u + .95, v + .45, t + .46, t + .38, 'jute', SACK, DETAIL)
        for p in (-.9, .9):
            for q in (-.4, .4): post(u + p, v + q, t, t + .5, .035, 'wood', PLANK, DETAIL)
        slab(w / 2 + .02, d / 4 - .4, w / 2 + .36, d / 4 + .4, y + 2.75, y + 2.25, 'white', IRON, DETAIL); slab(w / 2 + .36, d / 4 - .3, w / 2 + .37, d / 4 + .3, y + 2.7, y + 2.3, 'dark', IRON, DETAIL)
def panel_back(u, y, v, w, h, col, layer):
    with frame(u, v, math.pi): panel(0, y, 0, w, h, col, layer)
def lamp(u, y, v, w=.22, h=.2, d=None, far=3.4, power=.5, col='lamp', flags=DETAIL):
    """a thing that shines by itself, and its light on the ground"""
    d = d or w; slab(u - w / 2, v - d / 2, u + w / 2, v + d / 2, y + h / 2, y - h / 2, col, PLASTER, flags | LAMP); X, Z = W(u, v)
    if power: pools.append((X, Z, y, far, power))
def rope(u0, y0, v0, u1, y1, v1, col='jute', thick=.018): add(WIRE, (u0, y0, v0), (u1, y1, v1), col, SACK, DETAIL, 0.0, thick)
def bulbs(u0, y0, v0, u1, y1, v1, n, power=.3):
    """a line of small lamps, hanging a little"""
    rope(u0, y0, v0, u1, y1, v1, 'dark', .011)
    for i in range(n): f = (i + .5) / n; lamp(u0 + (u1 - u0) * f, y0 + (y1 - y0) * f - 3.6 * f * (1 - f) - .11, v0 + (v1 - v0) * f, .1, .14, None, 3.2, power if i % 2 else 0, 'bulb')
def smoke(u, y, v, r, rise, strength, col): add(SMOKE, (u, y, v), (r, rise, strength), col, PLASTER, 0)
def birds(u, y, v, r, n): add(BIRDS, (u, y, v), (r, 0, n), 'dark', PLASTER, 0)

def post(u, v, y0, y1, r, col, layer=CONCRETE, flags=SOLID, r1=None, g=0): add(POST, (u, (y0 + y1) / 2, v), (r, (y1 - y0) / 2, r if r1 is None else r1), col, layer, flags, g=g)
def palm(u, v, y, h=None): h = h or R.uniform(6.5, 10); add(PALM, (u, y, v), (R.uniform(2.3, 3.1), h, 0.16), 'palm', LEAVES, SOLID | LEAF, R.uniform(0, 6.28), R.uniform(-.09, .09))
def tree(u, v, y, s=1.0, col='leaf'): add(TREE, (u, y, v), (3.0 * s * R.uniform(.85, 1.15), 6.4 * s, 0.24 * s), col, LEAVES, SOLID | LEAF, R.uniform(0, 6.28))
def plant(t, u, v, y, s=1.0, col='leaf'): add(t, (u, y, v), (1.1 * s * R.uniform(.8, 1.2), (2.4 if t == BANANA else 6.0 if t == BAMBOO else 0.8) * s * R.uniform(.85, 1.2), 0), col, LEAVES, DETAIL | LEAF, R.uniform(0, 6.28))
def crate(u, v, y, s=1.1, col='wood', g=0, layer=CRATE, a=0.0):
    with frame(u, v, a): slab(-s / 2, -s / 2, s / 2, s / 2, y + s, y, col, layer, g=g); take(0, 0, s / 2, s / 2)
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
GRASSY, PATHWAY, STONES, ASPHALT, BED, MUD, SAND = (103, 120, 75), (150, 140, 118), (163, 149, 120), (100, 103, 104), (86, 90, 80), (120, 106, 82), (186, 170, 134)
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
# the twenty landings: (place, side, where on its wall). From each boat the stairs lead straight on, over the ring road, to a way over the
# wall, at least 58 m from boat to boat; where no way was, a wooden one climbs the wall (inside one runs down the steps or the bank)
LINES = ((0, 2, -28.7), (0, 2, 28.5), (0, 1, -39.5), (0, 1, 15.9), (3, 1, -35.9), (3, 1, 25.5), (6, 1, 18.6), (6, 0, -31.1), (6, 0, 23.9), (7, 0, -13.0), (8, 0, -26.8), (8, 0, 28.8), (8, 3, -26.7), (8, 3, 27.4), (5, 3, 14.2), (2, 3, -32.8), (2, 3, 24.7), (2, 2, -10.7), (1, 2, -36.8), (1, 2, 21.5))
for n in range(9):
    for k in range(4):
        S = SIDE[n][k]; S.outer = not S.ramps; S.kind = SIDES[n][k]
        if S.outer and S.kind != 'cart': S.ramps = [-18.6, 18.6] if (n, k) == (CINEMA, WEST) else [-S.L / 6, S.L / 6]        # (the stage of the cinema fills the middle)
        S.ramps.sort(); S.extra = [u for a, b, u in LINES if (a, b) == (n, k) and min([abs(u - r) for r in S.ramps] + [99]) > 1]
        if k == GATE[n]: S.gate = sum(S.ramps) / 2
WALLS = [('jute', BAGS), ('moss', STONE), ('jute', BAGS), ('brick', BRICK), ('jute', BAGS), ('cream', STONE)]; PIERS = []
def rails(u, v0, y0, v1, y1, w, g=0):
    """a rail of wood on both sides of a wooden way"""
    n = max(1, round(math.hypot(v1 - v0, y1 - y0) / 2.3))
    for e in (-w / 2 + .1, w / 2 - .1):
        for i in range(n + 1): f = min(max(i / n, .02), .98); post(u + e, v0 + (v1 - v0) * f, y0 + (y1 - y0) * f - .1, y0 + (y1 - y0) * f + .98, .055, 'dark', PLANK, DETAIL, g=g)
        ramp(u + e, v0, y0 + 1.0, u + e, v1, y1 + 1.0, .09, 'jute', PLANK, thick=.07, flags=DETAIL, g=g)
def way_up(u, y1, g, foot=-2.2, y0=2.0, w=4.0, slope=.479):
    """a stone way from the floor and a wooden one over the wall, which goes with the wall"""
    vm = -.6 - (y1 - H['berm']) / slope; vf = -.6 - (y1 - y0) / slope
    ramp(u, vf, y0, u, vm, H['berm'], w, 'cream', STAIRS, paint=STONES, flags=G); ramp(u, vm, H['berm'], u, -.6, y1, w, 'wood', PLANK, g=g); rails(u, vm, H['berm'], -.6, y1, w, g)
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
            strip(-2.2, 3.8, H['path'] + e, 4.0, cut=True, paint=PATHWAY, flags=G if S.outer else G | SLIME)
            if S.gate is not None: slab(S.gate - 3, -7.8, S.gate + 3, 4.8, H['bed'], 1.7, 'slate', STONE, flags=G, paint=BED)
            wide = (-7.5, 7.5) if S.kind == 'cart' else None; cuts = [S.ends(-1.4, 1.4)[0]] + ([-7.5, 7.5] if wide else S.ramps) + [S.ends(-1.4, 1.4)[1]]
            for i, (p, q) in enumerate(zip(cuts, cuts[1:])):            # the wall on the crest: sacks, old stone, bricks, in turns
                if wide and i == 1: continue
                wc, wl = WALLS[(n * 5 + k * 3 + i * 2) % len(WALLS)] if S.gate is None or i != 1 else ('jute', BAGS)
                for v, y0, y1, d in ((1.4, H['path'], H['bank1'], 0), (.6, H['bank1'], H['bank'], .6)):
                    p1, q1 = p + (d if i == 0 else 0), q - (d if i == len(cuts) - 2 else 0)
                    if S.gate is not None and i == 1:
                        slab(p1, -v, S.gate - 3, v, y1, y0, wc, wl, g=g); slab(S.gate + 3, -v, q1, v, y1, y0, wc, wl, g=g); slab(S.gate - 3, -v, S.gate + 3, v, y1 - .02, y0, 'slate', PLANK, g=gate_g)
                    else: slab(p1, -v, q1, v, y1 + .002 * i, y0, wc, wl, g=g)
            if wide:                                                    # the broad way over the crest, for carts
                ramp(0, -18.4, 1.95, 0, -5.6, 7.8, 15, 'clay', EARTH, thick=.8, flags=G, paint=(140, 122, 92)); ramp(0, -5.6, 7.8, 0, -.6, H['bank'], 15, 'wood', PLANK, g=g); slab(-7.5, -.62, 7.5, .62, H['bank'], 8.0, 'wood', PLANK, g=g); ramp(0, 6.6, H['path'], 0, .6, H['bank'], 15, 'wood', PLANK, g=g); rails(0, 6.6, H['path'], .6, H['bank'], 15, g); rails(0, -5.6, 7.8, -.6, H['bank'], 15, g)
                take(0, -9, 8, 10.5); way(*((u, v, y) for u in (-5, 0, 5) for v, y in ((-20.4, 2), (-12, 5), (0, 10), (7.6, 8)))); lane(0, -18, 0, -5, 9, (128, 112, 86), 150, 6.0)
            for u in S.extra:                                           # a landing's own way: planks from the road onto the wall
                ramp(u, 4.8, H['path'], u, .6, H['bank'], 4.0, 'wood', PLANK, g=g); rails(u, 4.8, H['path'], .6, H['bank'], 4.0, g); slab(u - 2, -.6, u + 2, .62, H['bank'] + .03, H['bank'] - .06, 'wood', PLANK, DETAIL, g=g); take(u, 3.4, 2.6, 3.4); way((u, 6.2, H['path']), (u, 0, H['bank']))
            for u in S.ramps:
                way_up(u, H['bank'] if S.outer else H['bridge'], g)
                if S.outer: rails(u, 4.8, H['path'], .6, H['bank'], 4.0, g); ramp(u, 4.8, H['path'], u, .6, H['bank'], 4.0, 'wood', PLANK, g=g); way((u, 6.2, H['path']))
            for i, u in enumerate((cuts[0], cuts[-1])):                 # a stone pier ends the wall, with a broad cap and now and then a lantern (part 5c)
                pc, pl = (('grey', STONE), ('cream', STONE), ('brick', BRICK))[(n + k) % 3]; slab(u - .9, -1.5, u + .9, 1.5, H['bank'] + .35, H['path'], pc, pl, g=g); PIERS.append((*W(u, 0), S.yaw, (n + k + i) % 2, g))
                slab(u - 1.05, -1.65, u + 1.05, 1.65, H['bank'] + .36, H['bank'] + .2, 'cream' if pc != 'cream' else 'grey', STONE, DETAIL, g=g)
for A, ua, B, ub in bridges:
    with A.frame(): p = W(ua, -.6)
    with B.frame(): q = W(ub, -.6)
    L = math.hypot(q[0] - p[0], q[1] - p[1]); g = group('bridge', A.n, B.n)
    with world((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, math.atan2(-(q[1] - p[1]), q[0] - p[0])):
        slab(-L / 2, -1.5, L / 2, 1.5, H['bridge'], H['bridge'] - .25, 'wood', PLANK, g=g); way((0, 0, H['bridge']))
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
        slab(far[0] - e0, -.5, far[1] + e1, gap, H['bed'], 1.7, flags=SOLID | HIDDEN); tops.append((4.4, top_of(shapes[-1]), 'water')); shapes[-1] = shapes[-1][:1] + (shapes[-1][1] | GROUND,) + shapes[-1][2:]      # (one stands on it, and reeds grow in it)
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
MOUTHS = {}; ARM = lambda i: {RING[i % RN][0], RING[(i + 1) % RN][0]} in ({TEA, COACH}, {CINEMA, PUMP}); WET = lambda t: (ROAD if t > 0 else FOOT) * math.sin(t)      # where the river arm goes through, a bank ends behind the mole, not over the water
for i in range(RN):
    j = (i + 1) % RN; L = math.hypot(RP[j][0] - RP[i][0], RP[j][1] - RP[i][1]); mouth = RING[i][0] != RING[j][0]; arm = ARM(i)
    ex = [0 if t > .7 else max(math.tan(t / 2), 0) for t in (RTURN[i], RTURN[j])]; e = .003 * (i % 3)
    with world((RP[i][0] + RP[j][0]) / 2, (RP[i][1] + RP[j][1]) / 2, RYAW[i]):
        if arm:                                                         # a road bridge over the river arm, a weir and two moles
            MOUTHS[i] = (TURN, L); slab(-L / 2 - 1, -.2, L / 2 + 1, ROAD, H['path'] + .008, 7.3, 'grey', CONCRETE, flags=G, paint=PATHWAY)
            for v in (.1, ROAD - .3): slab(-L / 2, v - .2, L / 2, v + .2, 8.95, 8.0, 'cream', STONE)
            for u in (-L / 6, L / 6):
                for v in (2.5, 8.5): post(u, v, 4.0, 7.4, .5, 'moss', STONE)
            slab(-L / 2, 12.4, L / 2, 13.6, 5.04, 1.0, 'moss', STONE, flags=G, paint=(150, 176, 172)); ramp(0, 20.5, .1, 0, 13.6, 4.9, L, 'moss', STAIRS, thick=1.0, flags=G, paint=(150, 176, 172))
            sheet(2, [(-L / 2, 12.2, 5.12), (L / 2, 12.2, 5.12), (L / 2, 13.7, 5.1), (-L / 2, 13.7, 5.1)]); sheet(2, [(-L / 2, 13.7, 5.1), (L / 2, 13.7, 5.1), (L / 2, 20.6, .7), (-L / 2, 20.6, .7)])
            for u in (-L / 2 - 1.2, L / 2 + 1.2):
                o = math.copysign(1, u); slab(min(u + o * .6, u + o * 2.8), 16.4, max(u + o * .6, u + o * 2.8), 20.6, H['land'] - .004, 3.4, 'clay', EARTH, flags=G, paint=(114, 126, 76))      # (no slit between its side and the shore)
                slab(u - 1.3, 10.6, u + 1.3, 38, 5.3, -.5, 'cream', STONE, flags=G, paint=STONES); ramp(u, 17.4, 5.3, u, 10.4, 8.0, 2.4, 'cream', STAIRS, paint=STONES, flags=G)
                post(u, 36.6, 5.3, 9.2, .12, 'dark', IRON); slab(u - .3, 36.3, u + .3, 36.9, 9.7, 9.2, 'lamp', PANEL, LAMP); pools.append((*W(u, 36.6), 9.4, 6.5, .7)); slab(u - .9, 34.6, u + .9, 35.6, 6.2, 5.3, 'moss', STONE); take(u, 25, 1.6, 14)
            take(0, 24, L / 2, 14); stroke([(-L / 2, 12.4), (L / 2, 12.4), (L / 2, 21), (-L / 2, 21)], (150, 176, 172), 255, 5.6); [lane(-L / 2 + 1 + i * 2.1, 13.4 + i % 2, -L / 2 + 1 + i * 2.1, 20.6 - i % 3, .5, (206, 216, 208), 200, 5.61) for i in range(int(L / 2.1))]
        else:
            slab(-L / 2 - ex[0] * ROAD, 1.0, L / 2 + ex[1] * ROAD, ROAD, H['path'] + .004 + e, 6.2, 'moss', STONE, flags=G, paint=PATHWAY)
            more = [WET(RTURN[i]) if ARM(i - 1) else ex[0] * FOOT, WET(RTURN[j]) if ARM(j) else ex[1] * FOOT]; mid = (more[1] - more[0]) / 2
            ramp(mid, FOOT + .3, H['land'] - .16, mid, ROAD, H['path'], L + more[0] + more[1], 'grass', GRASS, thick=1.0, flags=G, paint=GRASSY)
            if ARM(i - 1) or ARM(j): print('bank beside the river arm', i, [round(m, 2) for m in more], 'turns', round(RTURN[i], 2), round(RTURN[j], 2))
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
        L = math.hypot(b[0] - a[0], b[1] - a[1]); t0 = turn(yaw[i - 1], yaw[i]) if i else 0; t1 = turn(yaw[i], yaw[i + 1]) if i + 1 < len(yaw) else 0; last = i + 2 == len(line); deep = max(a[4], b[4]) + (3.5 if i and not last else 5.0)
        with world((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, yaw[i]):
            c = [deep * math.tan(max(-t, 0) / 2) for t in (t0, t1)]; e = [(BANK + 1) * math.tan(max(t, 0) / 2) for t in (t0, t1)]
            if not i: c[0] += 2.0; e[0] += 1.2                               # (into the mole, so that no slit stays beside it)
            if last: c[1] += 2.0; e[1] += 1.2
            slab(-L / 2 - c[0], -deep, L / 2 + c[1], .1, H['land'] + .003 * (i % 3), 3.4, 'clay', EARTH, flags=G, paint=LANDC)
            with frame((e[1] - e[0]) / 2, 0): ramp(0, BANK + 1.6, -.3, 0, -.05, H['land'] - .01, L + e[0] + e[1] + .1, 'clay', EARTH, thick=1.4, flags=G, paint=MUD)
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
    with frame(u, v, a): ramp(0, run, y0, 0, 0, y1, w, col, STAIRS if layer == STONE else layer, flags=G, paint=STONES); take(0, run / 2 + .6, w / 2 + .3, run / 2 + .6); way((0, -1.0, y1), (0, run / 2, (y0 + y1) / 2), (0, run + 1.2, y0))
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

@known('market_stall')
def stall(u, v, a, col):
    with frame(u, v, a):
        for p in (-1.6, 1.6):
            for q in (-1.1, 1.1): post(p, q, 2.0, 2.0 + (2.5 if q > 0 else 2.1), .05, 'wood', PLANK, DETAIL)
        ramp(0, -1.6, 4.05, 0, 1.6, 4.6, 4, col, SACK, thick=.06, flags=0); slab(-1.4, -.5, 1.4, .4, 2.95, 2.0, 'wood', CRATE); take(0, 0, 1.9, 1.5)
        for i in range(4): p, q = -1 + i * .66, R.uniform(-.1, .1); c = R.choice(['marigold', 'red', 'rice', 'cream', 'rust']); post(p, q, 2.95, 3.27, .29, c, SACK, DETAIL, .05)
        lamp(0, 3.95, .1, .12, .16, None, 3.4, .75, 'bulb')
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
            slab(-.5, 4.6, .5, 5.5, K + 15.5, K + 5.8, 'red'); slab(-5.6, 5.5, 5.6, 5.62, K + 9.4, K + 7.5, 'dark', PANEL, 0); write_('CINEMA', 0, K + 8.45, 5.66, 1.25, 'neon', 10, LAMP); [panel(0, K + e, 5.65, 11, .09, 'lamp', PLASTER, 0, LAMP) for e in (7.62, 9.28)]; sign(0, K + 4.55, 4.2, 0, 6, .8, 'TODAY: RAIN', 'dark'); slab(-5, 4.1, 5, 6.2, K + 3.3, K + 3.05, 'teal', PLASTER)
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
# ---- what people left standing: each place's own small things. Most are only seen; what one can hide behind has one plain body
KEPT = R.getstate()                              # (this part draws its chances elsewhere: what comes after it stays where it was)
def floor_of(n, more=0.0):
    """the floor's four corners: each side's foot, `more` metres farther in"""
    L = []
    for k in (NORTH, EAST, SOUTH, WEST):
        S = SIDE[n][k]; i = {'steps': 12.2, 'wall': 9.3, 'bank': 16.4, 'cart': 12.2}[S.kind] + more; a, b = math.sin(S.yaw), math.cos(S.yaw); L.append((a, b, a * S.x + b * S.z - i))
    out = []
    for (a, b, c), (d, e, f) in zip(L[-1:] + L[:-1], L): m = a * e - b * d; out.append(((c * e - f * b) / m, (a * f - d * c) / m))
    return out
def some(n, count, r, more=1.5, tries=60, R=R):
    """free points of a floor, each at least r from everything that stands"""
    q = floor_of(n, more); xs, zs = [p[0] for p in q], [p[1] for p in q]; out = []
    for _ in range(count * tries):
        if len(out) >= count: break
        x, z = R.uniform(min(xs), max(xs)), R.uniform(min(zs), max(zs))
        if inside(q, x, z) and clear(x, z, r) and all(math.hypot(x - p[0], z - p[1]) > 5.5 for p in out): out.append((x, z))
    return out
P = random.Random(64); LYING = math.pi / 2
def body(u0, v0, u1, v1, y0, y1): slab(u0, v0, u1, v1, y1, y0, 'dark', PLASTER, SOLID | HIDDEN)
def bit(u, y, v, w, h, d, col, layer=PLANK, a=0.0, p=0.0, flags=DETAIL): add(BOX, (u, y, v), (w / 2, h / 2, d / 2), col, layer, flags, a, p)
def heap(u, v, y, r, h, col, layer=EARTH, r1=.03, flags=DETAIL): post(u, v, y, y + h, r, col, layer, flags, r1)
def bar(u, y, v, L, r, a, col, layer=BARK, flags=DETAIL): add(POST, (u, y, v), (r, L / 2, r), col, layer, flags, a, LYING)
def wheel(u, y, v, r, w, a, col='dark'): bar(u, y, v, w, r, a, col, SACK); bar(u, y, v, w + .06, r * .42, a, 'cream', PLASTER)
def pot(u, v, y, s=1.0, col='brick'): post(u, v, y, y + .2 * s, .13 * s, col, PLASTER, DETAIL, .25 * s); post(u, v, y + .2 * s, y + .42 * s, .25 * s, col, PLASTER, DETAIL, .1 * s); post(u, v, y + .42 * s, y + .48 * s, .15 * s, col, PLASTER, DETAIL)
def basket(u, v, y, r, col, load=None):
    post(u, v, y, y + r * .8, r * .72, 'jute', THATCH, DETAIL, r)
    if load: heap(u, v, y + r * .7, r * .92, r * .6, load, LEAVES if load in ('tea', 'leaf', 'bottle') else SACK, .06)
def bench(u, v, y, a, L=1.8, col='wood'):
    with frame(u, v, a):
        for i in range(3): bit(0, y + .45, -.16 + i * .16, L, .05, .13, col)
        for s in (-1, 1): bit(s * (L / 2 - .2), y + .22, 0, .08, .44, .42, 'dark')
def board(u, y, v, a, w, h, text, col, ink='cream', posts=True, back=True):
    """a name on two posts, to be read from both sides"""
    with frame(u, v, a):
        if posts:
            for s in (-1, 1): post(s * (w / 2 - .15), -.02, 2.0 if y < 6 else K, y + h / 2 + .12, .07, 'white', PLASTER)
        sign(0, y, .06, 0, w, h, text, col, ink, 0)
        if back: sign(0, y, -.1, 180, w, h, text, col, ink, 0)
def cloth_roof(u, v, a, y, w, d, c1, c2, n=5, fall=.5):
    """a roof of striped cloth on the front of a shop"""
    with frame(u, v, a):
        for i in range(n):
            x = -w / 2 + (i + .5) * w / n; c = c1 if i % 2 == 0 else c2; ramp(x, d, y - fall, x, 0, y, w / n, c, SACK, thick=.05, flags=DETAIL); panel(x, y - fall - .13, d + .01, w / n * .98, .24, c, SACK)
            with frame(x, d, math.pi): panel(0, y - fall - .13, .02, w / n * .98, .24, c, SACK)
GOODS = dict(FRUIT=('marigold', 'red', 'rice', 'grass'), SPICES=('red', 'marigold', 'rust', 'rice'), RICE=('white', 'jute', 'cream', 'rice'), SALT=('white', 'white', 'grey', 'cream'), CHILLI=('red', 'red', 'rust', 'grass'), TEA=('bottle', 'dark', 'tea', 'rust'))
def shop(w, d, y, text, c1, c2, floors=1):
    """in a house's frame: what a shop shows at its front window"""
    x = w / 4; L = min(3.3, w * .46); cloth_roof(x, d / 2 + .02, 0, y + 2.86, L, 1.25, c1, c2)
    for i in range(2): bit(x, y + .86 - i * .3, d / 2 + .3 + i * .22, L - .3, .05, .44, 'wood')
    for s in (-1, 1): bit(x + s * (L / 2 - .25), y + .42, d / 2 + .4, .06, .84, .56, 'dark')
    lamp(x, y + 2.2, d / 2 + .7, .13, .18, None, 3.4, .7, 'bulb')
    for i in range(5):
        u = x - (L - .6) / 2 + i * (L - .6) / 4
        if text in GOODS: c = GOODS[text]; heap(u, d / 2 + .3, y + .88, .22, .26, c[i % 4], SACK); heap(u, d / 2 + .53, y + .58, .2, .22, c[(i + 2) % 4], SACK)
        elif text in ('POTS', 'MILK', 'LAMPS'): pot(u, d / 2 + .3, y + .88, .62, ('brick', 'marigold', 'grey')[i % 3] if text != 'MILK' else 'grey'); pot(u + .1, d / 2 + .54, y + .58, .5, 'rust' if text != 'MILK' else 'white')
        else: c = ('teal', 'red', 'marigold', 'blue', 'white', 'bottle'); [bit(u, y + .95 + j * .11, d / 2 + .3, .46, .1, .3, c[(i * 2 + j) % 6], SACK) for j in range(1 + i % 3)]; panel(u, y + 1.95, d / 2 + .06, .4, .9, c[(i + 3) % 6], SACK)
    sign(-w / 4 + (.35 if floors == 1 else .2), y + 2.62 if floors == 1 else y + 3.12, d / 2 + .1, 0, min(2.4, w * .34) if floors == 1 else w * .42, .46, text, P.choice(('teal', 'brick', 'bottle', 'blue')))
def settle(u, v, a, w, d):
    """as far towards the place's middle as it takes until all of a thing (half w by half d) stands on the floor, not in a step"""
    X, Z = W(0, 0); q = floor_of(min(range(9), key=lambda n: math.dist((X, Z), MID[n][:2])), .3)
    for k in range(16):
        f = 1 - .04 * k
        with frame(u * f, v * f, a): p = [W(s * w, t * d) for s in (-1, 1) for t in (-1, 1)]
        if all((e[0] - b[0]) * (z - b[1]) - (e[1] - b[1]) * (x - b[0]) > 0 for x, z in p for b, e in zip(q, q[1:] + q[:1])): return u * f, v * f
    return u, v
@known('hand_cart')
def handcart(u, v, a, load='jute'):
    with frame(*settle(u, v, a, 2.0, .9), a):
        bit(0, 2.74, 0, 2.3, .09, 1.15, 'wood'); wheel(.1, 2.5, .68, .5, .08, Q); wheel(.1, 2.5, -.68, .5, .08, -Q); bar(-1.9, 2.72, .38, 1.7, .035, 0, 'dark'); bar(-1.9, 2.72, -.38, 1.7, .035, 0, 'dark'); bit(-1.1, 2.3, 0, .07, .6, .07, 'dark')
        for i in range(3): bit(-.6 + i * .62, 2.98, 0, .56, .42, .84, load, SACK, P.uniform(-.08, .08))
        bit(-.25, 3.36, .05, .58, .38, .7, load, SACK, .2); body(-1.1, -.55, 1.1, .55, 2.0, 3.3); take(0, 0, 2, .9)
def floor(n, layer, more=-.2, col='cream'):
    """the place's own ground under the feet: only its grain, the colour is the picture's"""
    q = floor_of(n, more); a = MID[n][2]; c, s = math.cos(a), math.sin(a); cx, cz = (sum(p[i] for p in q) / 4 for i in (0, 1)); uv = [((x - cx) * c - (z - cz) * s, (x - cx) * s + (z - cz) * c) for x, z in q]
    u0, u1, v0, v1 = max(min(p[0] for p in uv), -40), min(max(p[0] for p in uv), 40), min(p[1] for p in uv), max(p[1] for p in uv)
    with world(cx, cz, a): add(BOX, ((u0 + u1) / 2, 1.905, (v0 + v1) / 2), ((u1 - u0) / 2 + 3, .1, (v1 - v0) / 2 + 3), col, layer, GROUND)
def flood_marks(u, v, a, y=2.0):
    """a tall board that shows how high the water once stood"""
    with frame(u, v, a):
        slab(-.24, -.06, .24, 0, y + 4.2, y, 'white', PLANK, 0)
        for i in range(8): panel(-.11 if i % 2 else .11, y + .42 + i * .5, .012, .2, .25, 'teal'); (write_(str(i // 2 + 1), .11, y + .42 + i * .5, .014, .26, 'dark') if i % 2 else None)

def umbrella(u, v, y, col, r=1.05, high=1.95):
    post(u, v, y, y + high + .3, .025, 'dark', IRON, DETAIL); post(u, v, y + high - .1, y + high + .3, r, col, SACK, DETAIL, .03)
def sack(u, v, y, load, s=1.0): post(u, v, y, y + .62 * s, .3 * s, 'jute', SACK, DETAIL, .34 * s); heap(u, v, y + .6 * s, .32 * s, .2 * s, load, SACK, .05)
def lights_on_post(u, v, y, a, h=4.4, arms=2):
    with frame(u, v, a):
        post(0, 0, y, y + h, .07, 'dark', IRON, 0); bit(0, y + h - .1, 0, 1.7 if arms == 2 else .9, .06, .06, 'dark', IRON)
        for s in (-1, 1)[:arms]: lamp(s * .78, y + h - .28, 0, .3, .26, None, 5.0, .7)
def tyres(u, v, y, n):
    for i in range(n): post(u + P.uniform(-.05, .05), v, y + i * .24, y + i * .24 + .2, .42, 'black', SACK, DETAIL)

# MAIN MARKET: a bazaar street under lines of lamps
floor(MARKET, STONE)
with place(MARKET):
    with frame(20, 0, D(6)):
        for u, v, a, w, d, fl, text, c1, c2 in ((5.7, -21.6, -Q, 8.2, 6.8, 2, 'SPICES', 'red', 'cream'), (5.6, -9.8, -Q, 7.6, 6.4, 2, 'CLOTH', 'teal', 'cream'), (5.4, 11.6, -Q, 8, 6.6, 2, 'LAMPS', 'marigold', 'cream'), (5.6, 22.2, -Q, 7.6, 6.6, 1, 'RICE', 'bottle', 'cream'),
                                                (-5.4, -18.6, Q, 7.6, 6, 1, 'FRUIT', 'marigold', 'white'), (-5.8, -8, Q, 7.4, 6, 1, 'TAILOR', 'blue', 'cream'), (-5.6, 10.4, Q, 7.6, 6, 1, 'POTS', 'brick', 'cream'), (-5.4, 20.4, Q, 7.6, 6, 2, 'TEA', 'teal', 'white')):
            with frame(u, v, a): shop(w, d, 2.0, text, c1, c2, fl)
        for i, v in enumerate((-25.4, -19.6, -13.6, -7.4, 8.6, 14.2, 19.8, 25.2)): s = 1 if i % 2 else -1; bulbs(-2.9, 2 + (4.7 if v in (19.8, 25.2) else 3.2), v - 1.3 * s, 2.7, 2 + (5.0 if v < 15 else 3.4), v + 1.3 * s, 8)
    with frame(-9, -2):
        for a, b, c, e in ((-6.6, 6.6, 6.6, 6.6), (6.6, 6.6, 6.6, -6.6), (6.6, -6.6, -6.6, -6.6), (-6.6, -6.6, -6.6, 6.6)): bulbs(a, K + 3.5, b, (a + c) / 2, K + 3.5, (b + e) / 2, 6); bulbs((a + c) / 2, K + 3.5, (b + e) / 2, c, K + 3.5, e, 6)
        lamp(0, K + 13.7, 0, 1.5, 1.4, None, 0, 0, 'bulb', 0)
    handcart(1.6, 14.2, D(24)); handcart(-24, -13.5, D(-70), 'white'); handcart(5.2, -17.6, D(100), 'jute')
    for u, v in ((-22.6, 14.6), (4.4, -26.4), (-4.4, 22.6)):
        for i in range(7): a = i * .9; r = .35 + .28 * (i % 3); pot(u + math.cos(a) * r * 1.5, v + math.sin(a) * r * 1.5, 2.0, P.uniform(.8, 1.4), P.choice(('brick', 'rust', 'brick', 'dark')))
        take(u, v, 1.1, 1.1)
    with frame(-28.2, -5.6):                                            # the well under its small roof
        for i in range(8):
            with frame(0, 0, i * Q / 2): slab(-.62, 1.2, .62, 1.52, 2.85, 1.9, 'moss', STONE, SOLID if i % 2 == 0 else 0)
        post(0, 0, 2.0, 2.45, 1.25, 'river', PLASTER, DETAIL)
        for s in (-1, 1): post(s * 1.35, 0, 2.0, 4.5, .09, 'wood', BARK, 0); ramp(0, s * 1.5, 4.35, 0, 0, 5.1, 3.6, 'brick', TILE, thick=.08, flags=0)
        bar(0, 4.2, 0, 2.7, .08, 0, 'wood'); rope(.2, 4.2, 0, .2, 2.9, .05); pot(1.1, 1.75, 2.0, 1.1, 'grey'); pot(1.55, 1.3, 2.0, .9, 'brick'); take(0, 0, 1.9, 1.9)
    flood_marks(2.4, 3.4, D(60)); birds(-9, K + 20, -2, 17, 9)

# BRICK FIELD: the fire looks out of the kiln
floor(KILN, BRICK)
with place(KILN):
    with frame(5, 1, D(-3)):
        for i in range(12):
            with frame(0, 0, i * math.pi / 6):
                panel(0, 2.72, 9.14, 1.02, 1.35, 'fire' if i % 3 != 1 else 'lamp', EARTH, 0, DETAIL | LAMP); bit(0, 3.98, 9.1, 1.9, .2, .34, 'cream', BRICK); X, Z = W(0, 10.6); pools.append((X, Z, 3.4, 3.6, .75))
        smoke(0, K + 21.4, 0, .95, 21, .62, 'slate'); birds(4, K + 24, 6, 24, 7)
    for u, v, a in ((-9.6, 17.4, 0), (-12, -21, .2), (22.4, -12.4, 1.1)):         # sand and clay in heaps, with a spade
        heap(u, v, 2.0, 1.9, 1.3, 'rust', EARTH, .2); heap(u + 1.8, v + .6, 2.0, 1.2, .8, 'brick', EARTH, .1); body(u - 1.0, v - 1.0, u + 1.0, v + 1.0, 2.0, 2.8); take(u, v, 2.4, 2); add(BOX, (u - .9, 3.0, v + .9), (.03, .8, .03), 'wood', PLANK, DETAIL, a, .3)
    for u, v, n in ((-17.2, 9.2, 9), (-17.4, 6.8, 9), (17.6, 21.6, 7), (17.2, 23.8, 7)):         # fresh bricks laid out on the ground to dry, straw over some
        for i in range(n): bit(u + i * .82, 2.14, v, .5, .26, 1.2, P.choice(('rust', 'brick', 'clay')), BRICK)
        if n == 9: ramp(u + 1.6, v - .9, 2.36, u + 1.6, v, 2.72, 3.4, 'jute', THATCH, thick=.08, flags=DETAIL); ramp(u + 1.6, v + .9, 2.36, u + 1.6, v, 2.72, 3.4, 'jute', THATCH, thick=.08, flags=DETAIL)
    handcart(-3.4, 14.2, D(12), 'brick'); handcart(19.4, 1.4, D(76), 'brick'); handcart(-24, 6.8, D(-20), 'brick'); flood_marks(-10.6, -7.4, D(-40))

# CINEMA: letters of light over a wet yard
floor(CINEMA, CONCRETE)
with place(CINEMA):
    with SIDE[CINEMA][WEST].frame():
        with frame(0, -10.2, math.pi):
            for x, c in ((-5.0, 'red'), (-2.6, 'teal'), (2.6, 'marigold'), (5.0, 'blue')):       # what is played, in frames with a lamp over each
                bit(x, K + 1.75, 4.14, 1.7, 2.3, .06, 'dark'); panel(x, K + 1.75, 4.18, 1.5, 2.1, c, PLASTER); panel(x, K + 2.2, 4.19, .8, .8, 'cream', PLASTER, .785); panel(x, K + 1.15, 4.19, 1.2, .16, 'cream'); panel(x, K + .92, 4.19, .8, .1, 'cream'); lamp(x, K + 3.0, 4.4, .5, .1, .2, 2.6, .7, 'bulb')
            for i in range(9): lamp(-4.6 + i * 1.15, K + 3.0, 6.12, .16, .16, None, 2.4 if i % 2 else 0, .4, 'bulb')
            for w, h in ((13.4, 8.4), (9.4, 10.2), (5.4, 12)):
                for i in range(int(w / .9)): lamp(-w / 2 + .45 + i * (w - .9) / (int(w / .9) - 1), K + h + .09, 4.35, .15, .16, None, 0, 0, 'bulb', 0)
    for u, v in ((4.4, 9.2), (14.6, 9.6), (4.6, -9.6), (14.8, -9.4)): post(u, v, 2, 6.6, .08, 'dark', IRON)
    for p, q in (((4.4, 9.2), (14.6, 9.6)), ((14.6, 9.6), (14.8, -9.4)), ((14.8, -9.4), (4.6, -9.6)), ((4.4, 9.2), (4.6, -9.6))): m = ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2); bulbs(p[0], 6.5, p[1], m[0], 6.3, m[1], 7); bulbs(m[0], 6.3, m[1], q[0], 6.5, q[1], 7)
    with frame(18.6, 3.0, D(-86)):                                      # where the tickets are sold
        slab(-1.1, -.9, 1.1, .9, 4.5, 2.0, 'red', PLANK); ramp(0, 1.5, 4.55, 0, -1.1, 4.95, 2.8, 'cream', IRON, thick=.08, flags=0); panel(0, 3.35, .91, 1.1, .7, 'lamp', PLASTER, 0, DETAIL | LAMP); X, Z = W(0, 1.9); pools.append((X, Z, 3.6, 3.4, .8)); sign(0, 4.15, .93, 0, 2.0, .42, 'TICKETS', 'dark'); take(0, 0, 1.5, 1.5)
        for i in range(4): post(-1.4 - i * 1.1, 2.0, 2, 3.0, .04, 'dark', IRON, DETAIL); (rope(-1.4 - i * 1.1, 2.95, 2.0, -2.5 - i * 1.1, 2.95, 2.0, 'red') if i < 3 else None)
    with frame(-8.6, -4.6, D(70)):                                      # a cart with hot corn
        bit(0, 2.75, 0, 1.7, .7, .9, 'marigold'); wheel(.1, 2.36, .5, .36, .07, Q); wheel(.1, 2.36, -.5, .36, .07, -Q); [post(s * .75, q * .38, 3.1, 4.2, .03, 'white', PLASTER, DETAIL) for s in (-1, 1) for q in (-1, 1)]; cloth_roof(0, -.7, 0, 4.45, 2.0, 1.4, 'red', 'cream', 5, .25); heap(-.3, 0, 3.1, .36, .34, 'bulb', SACK, .1); lamp(.4, 3.7, 0, .12, .16, None, 3.2, .7, 'bulb'); body(-.85, -.45, .85, .45, 2, 3.2); take(0, 0, 1.2, 1.0)
    flood_marks(24.6, 4.6, D(-80)); handcart(-14.4, 2.4, D(40), 'red'); birds(-6, K + 22, 0, 20, 6)

# TEA GARDEN: leaf in flat baskets, umbrellas between the rows
with place(TEA):
    for u, v, a in ((12.6, -7.2, D(82)), (12.0, -2.4, D(82)), (11.6, 2.4, D(82))):        # tables with leaf spread to dry
        with frame(u, v, a):
            for s in (-1, 1): bit(s * 1.7, 2.42, 0, .1, .84, 1.0, 'wood')
            bit(0, 2.88, 0, 4.2, .07, 1.3, 'wood'); [bit(-1.6 + i * 1.07, 2.97, 0, .98, .12, 1.16, ('tea', 'bottle', 'rust', 'dark')[i], LEAVES) for i in range(4)]; body(-2.1, -.6, 2.1, .6, 2.0, 2.95); take(0, 0, 2.2, 1)
    with frame(16.8, 11.6, D(20)):                                      # hot tea
        slab(-1.3, -.4, 1.3, .4, 2.95, 2.0, 'bottle', PLANK); [post(s * 1.3, q, 2, 4.5 - (.3 if q > 0 else 0), .04, 'wood', PLANK, DETAIL) for s in (-1, 1) for q in (-1.0, 1.1)]; cloth_roof(0, -1.2, 0, 4.7, 3.2, 2.6, 'bottle', 'white', 6, .45)
        post(-.7, 0, 2.95, 3.3, .2, 'grey', IRON, DETAIL, .14); post(-.7, 0, 3.3, 3.42, .1, 'dark', IRON, DETAIL, .03); [post(.1 + i * .22, .1 * (i % 2), 2.95, 3.08, .05, 'marigold', PLASTER, DETAIL) for i in range(5)]; lamp(.2, 4.0, .4, .12, .16, None, 3.6, .8, 'bulb'); smoke(-.7, 3.5, 0, .16, 2.6, .4, 'white'); take(0, 0, 1.8, 1.6)
        for q, l in ((2.6, .1), (3.4, 2.0)): bench(l - .8, q, 2.0, .1 * l, 1.9)
    for x, z in some(TEA, 7, 1.0, 1.0, R=P):
        with world(x, z, P.uniform(0, 6)): basket(0, 0, 2.0, .5, 'jute', 'tea'); basket(.95, .3, 2.0, .42, 'jute', 'leaf'); take(.4, .1, .9, .7)
    for i, (x, z) in enumerate(some(TEA, 5, .9, .5, R=P)):
        with world(x, z): umbrella(0, 0, 2.0, ('black', 'teal', 'red', 'marigold', 'black')[i], 1.15, 1.7); basket(.3, .2, 2.0, .42, 'jute', 'tea'); take(0, 0, .6, .6)
    with frame(-4, 2, D(-10)): [smoke(b, K + 14.0, 4.4 + a, .8, 9, .32, 'white') for a, b in ((-3.3, -2.2), (3.3, 2.2))]
    flood_marks(9.4, -13.6, D(70)); birds(-4, K + 21, 2, 19, 7); handcart(3.4, 19.4, D(8), 'tea')

# COACH YARD: carriages with lit windows, name boards, coal
floor(COACH, 8)
def carriage(u, v, w, d, text, stripe):
    """wheels, a stripe, window frames and lamps on a long house: a carriage or a bus"""
    with frame(u, v):
        for s in (-1, 1):
            with frame(0, 0, 0 if s > 0 else math.pi):
                for x in (-w / 2 + 1.5, -w / 2 + 2.7, w / 2 - 2.7, w / 2 - 1.5): bar(x, 2.36, d / 2 + .03, .12, .42, Q, 'black', PANEL); bar(x, 2.36, d / 2 + .07, .12, .17, Q, 'grey', PANEL)
                panel(0, 2.86, d / 2 + .035, w + .04, .16, stripe); panel(0, 4.62, d / 2 + .035, w + .04, .12, stripe); write_(text, w * .02, 4.38, d / 2 + .04, .26, 'cream', 3)
with place(COACH):
    with frame(0, 1, D(4)):
        for u, v, w, t, c in ((-9, -10.8, 13, 'COACH 4', 'cream'), (6.5, -10.8, 13, 'COACH 5', 'teal'), (8, 10.8, 13, 'COACH 9', 'marigold')): carriage(u, v, w, 3.3, t, c)
        for u in (-10.6, 11.0): board(u, K + 2.5, -3.7, 0, 4.2, .85, 'COACH YARD', 'teal')
        for u in (-7.4, 0.2): lights_on_post(u, 3.7, K, 0)
        for u, v in ((-4.6, 3.6), (-9.8, 3.2)): bench(u, v, K, math.pi, 2.2, 'bottle')
        for v in (-10.8, 10.8):                                         # the ends of the rails
            for u in (-32.6, 32.6): bit(u, 3.0, v, .34, .5, 2.6, 'red', PANEL, flags=0); [bit(u + (.5 if u > 0 else -.5), 2.5, v + e, .7, 1.1, .2, 'dark', PANEL) for e in (-.9, .9)]; [bar(u - (.26 if u > 0 else -.26), 3.0, v + e, .22, .26, 0, 'grey', PANEL) for e in (-.75, .75)]; lamp(u, 3.42, v, .26, .3, None, 3.4, .6, 'neon')
        with frame(7.5, .4): lamp(3, K + 14.4, 3.02, .36, .36, .2, None or 0, 0, 'green', 0); lamp(3, K + 15.6, 3.02, .36, .36, .2, 0, 0, 'neon', 0); [lamp(e * 1.6, K + 10.4, 2.62, 1.0, .7, .05, 0, 0, 'bulb', 0) for e in (-1, 1)]
    for u, v, r in ((-27.6, -8.6, 2.0), (-25.2, -7.2, 1.4), (27.4, 5.2, 1.8)): heap(u, v, 2.0, r, r * .62, 'black', EARTH, .2); body(u - r * .55, v - r * .55, u + r * .55, v + r * .55, 2.0, 2.0 + r * .45); take(u, v, r, r)
    for x, z in some(COACH, 4, 1.6, 1.0, R=P):
        with world(x, z, P.choice((0, Q)) + MID[COACH][2]):             # sleepers in a pile
            for j in range(3):
                for i in range(4): (bit(0, 2.12 + j * .24, -.7 + i * .47, 2.3, .22, .3, 'dark', BARK) if j % 2 == 0 else bit(-.8 + i * .53, 2.12 + j * .24, 0, .3, .22, 2.0, 'dark', BARK))
            body(-1.1, -.9, 1.1, .9, 2.0, 2.7); take(0, 0, 1.3, 1.1)
    flood_marks(-19.6, 4.4, D(30)); handcart(24.6, -4.6, D(80), 'grey'); birds(4, K + 22, -4, 22, 6); smoke(-24.5, 6.2, -19, .3, 6, .35, 'grey')

# TIMBER YARD: planks in piles, a saw, heaps of sawdust
with place(TIMBER):
    def planks(u, v, a, L=4.2, n=6):
        with frame(u, v, a):
            for j in range(n):
                for i in range(4): bit(P.uniform(-.08, .08), 2.14 + j * .2, -.72 + i * .48, L + P.uniform(-.2, .2), .1, .44, P.choice(('wood', 'jute', 'marigold', 'wood')))
                if j < n - 1: [bit(s * L * .36, 2.24 + j * .2, 0, .12, .1, 1.9, 'dark') for s in (-1, 1)]
            body(-L / 2, -.95, L / 2, .95, 2.0, 2.0 + n * .2); take(0, 0, L / 2 + .1, 1.1)
    for i, (x, z) in enumerate(some(TIMBER, 5, 2.4, 1.0, R=P)):
        with world(x, z, MID[TIMBER][2] + (0, Q, D(12), 0, Q)[i]): planks(0, 0, 0, 4.0, 4 + i % 3)
    for i, (x, z) in enumerate(some(TIMBER, 4, 1.7, 1.0, R=P)):
        with world(x, z): heap(0, 0, 2.0, 1.5, .85, 'bulb' if i % 2 else 'jute', EARTH, .15); heap(1.2, .5, 2.0, .8, .5, 'jute', EARTH, .1); post(-1.5, .7, 2.0, 2.5, .36, 'wood', BARK, DETAIL); take(0, 0, 1.6, 1.4)
    with frame(12.2, -20.4, D(4)):                                      # the saw under its roof
        bit(0, 2.86, 0, 3.6, .1, 1.3, 'wood'); [bit(s * 1.5, 2.4, 0, .14, .84, 1.1, 'dark') for s in (-1, 1)]; bar(.2, 2.95, 0, .035, .62, Q, 'white', PANEL); bar(-.4, 3.1, .12, 4.4, .24, 0, 'bark'); body(-1.8, -.65, 1.8, .65, 2.0, 2.9); heap(1.0, 1.4, 2.0, .9, .5, 'bulb', EARTH, .1); take(0, .3, 2.2, 1.6)
    with frame(1, 2): lamp(0, K + 11.4, 3.0, .7, .24, None, 9, .5); [lamp(a, K + 12.62, b, .34, .24, None, 0, 0, 'lamp', 0) for a, b in ((-15, 3), (9, 3))]; lights_on_post(-10, 7.2, K, 0, 4.2, 1)
    flood_marks(9.6, 12.6, D(120)); handcart(7.4, 21, D(-12), 'wood'); birds(-6, K + 23, 6, 21, 6)

# CHILLI YARD: red in rows on the ground, red on strings at the walls
floor(CHILLI, CONCRETE)
with place(CHILLI):
    for u, v, w, d in ((-15.5, -11, 7.6, 6), (12, -12.6, 6, 4.6), (12, 15.4, 7, 6), (-10.4, 14.4, 6.6, 4.6), (-20.6, 12.6, 5, 5)):
        m = int(d / .62); [bar(u, 2.02, v - d / 2 + .4 + i * (d - .8) / (m - 1), w - .5, .17, 0, P.choice(('red', 'red', 'brick', 'rust')), SACK) for i in range(m)]; bit(u + w / 2 - .7, 2.75, v + .3, .05, 1.5, .05, 'wood', PLANK, 0, .5)
        for i in range(3): basket(u - w / 2 - .5, v - .9 + i * .9, 2.0, .4, 'jute', 'red' if i != 1 else 'marigold')
    for x, z in some(CHILLI, 7, 1.2, 1.0, R=P):
        with world(x, z, P.uniform(0, 3)): [sack(i % 3 * .72 - .7, (i // 3) * .75 - .3, 2.0, ('red', 'rust', 'marigold', 'red', 'rice')[i], P.uniform(.9, 1.15)) for i in range(5)]; body(-1, -.6, 1, .7, 2.0, 2.65); take(0, 0, 1.2, .9)
    for x, y, z, w, d, k, fl, yaw in list(houses):
        if inside(CREST[CHILLI], x, z) and y < 3:
            with world(x, z, yaw):
                for s in (0, math.pi):
                    with frame(0, 0, s): [panel(-w * .04 + (i - 2.5) * .3, y + 2.1 - .1 * (i % 2), d / 2 + .05, .13, .95 + .2 * (i % 2), 'red' if i % 3 else 'rust', LEAVES) for i in range(6)]
    with frame(-1, 0, D(3)): lights_on_post(4.6, -3.4, K, 0, 4.2, 1); lights_on_post(-4.6, 3.4, K, math.pi, 4.2, 1)
    for u in (16.2, 22): lamp(u, K + 11.0, -18.3, .4, .3, None, 0, 0, 'lamp', 0)
    flood_marks(9.2, -3.2, D(80)); handcart(-14.6, 3.2, D(66), 'red'); handcart(19.6, -10.2, D(-14), 'jute'); birds(19, K + 20, -20, 15, 7)

# PUMP HOUSE: fat pipes with red wheels, a gate in the channel
floor(PUMP, STONE)
with place(PUMP):
    def pipes(u, v, a, L=5.0):
        with frame(u, v, a):
            bar(0, 2.78, 0, L, .46, 0, 'teal', PANEL)
            for x in (-L / 2 + .12, -.75, .75, L / 2 - .12): bar(x, 2.78, 0, .16, .6, 0, 'bottle', PANEL)
            for x in (-L / 2 + .8, L / 2 - .8): bit(x, 2.2, 0, .3, .42, .9, 'grey', CONCRETE)
            post(0, 0, 3.1, 3.75, .1, 'grey', PANEL, DETAIL); post(0, 0, 3.72, 3.8, .42, 'red', PANEL, DETAIL); post(0, 0, 3.8, 3.86, .14, 'cream', PANEL, DETAIL); body(-L / 2, -.5, L / 2, .5, 2.0, 3.3); take(0, 0, L / 2 + .2, .9)
    for i, (x, z) in enumerate(some(PUMP, 4, 2.9, 1.0, R=P)):
        with world(x, z, MID[PUMP][2]): pipes(0, 0, (0, Q, 0, Q)[i])
    with frame(2, 4, D(-1)):
        for s in (-1, 1): slab(s * 2.1, -20.3, s * 2.5, -19.9, 5.2, 2.0, 'grey', CONCRETE)
        bit(0, 5.1, -20.1, 4.9, .3, .4, 'grey', CONCRETE, flags=0); bit(0, 3.6, -20.1, 4.1, 1.5, .12, 'rust', PANEL, flags=0); post(0, -20.1, 5.2, 6.0, .06, 'dark', IRON, DETAIL); post(0, -20.1, 5.95, 6.03, .5, 'red', PANEL, DETAIL)
        for a in range(4):
            with frame(0, 0, a * Q): lamp(2.75, K + 8.3, 2.75, .4, .3, None, 5, .5, 'lamp', 0)
        for a, b in ((6.9, 6.9), (-6.9, -6.9)): lights_on_post(a, b, K, D(45), 4.0)
    flood_marks(10.8, -9.4, D(60)); board(-14.6, 4.4, -8.8, D(20), 3.6, .7, 'DEEP WATER', 'red'); handcart(13.4, 15, D(30), 'grey'); birds(2, K + 23, 4, 20, 8)

# BUS STAND: buses with lamps on, benches in the dry, lines on the wet road
floor(BUS, 8)
with place(BUS):
    for u, v, a, c, t in ((-15, 13, D(-3), 'cream', 'TOWN 2'), (-4.2, 13, D(-3), 'red', 'RIVER 5'), (23.4, -7.6, D(-1) + Q, 'cream', 'HILLS 8'), (9.6, 19, D(62), 'cream', 'FERRY 3')):
        with frame(u, v, a):
            carriage(0, 0, 9.4, 3.1, t, c)
            with frame(0, 0, Q):                                        # the front: the wide window, its lamps, where it goes
                panel(0, 4.05, 4.735, 2.5, 1.15, 'slate', PANEL); panel(0, 4.88, 4.74, 1.9, .36, 'bulb', PLASTER, 0, DETAIL | LAMP); write_(t, 0, 4.88, 4.76, .2, 'dark', 1.7); [lamp(s * 1.1, 2.95, 4.78, .3, .26, .1, 0, 0, 'bulb') for s in (-1, 1)]; bit(0, 2.5, 4.8, 3.0, .22, .2, 'grey', PANEL); X, Z = W(0, 7.4); pools.append((X, Z, 3.2, 3.8, .6))
            bit(-1, 4.98 + .75, 0, 4.4, .06, 1.9, 'dark', IRON); [bit(-2.4 + i * 1.3, 5.98, (-.3, .4, 0)[i], 1.0, .44, .7, ('rust', 'teal', 'jute')[i], SACK) for i in range(3)]
    with frame(-11.6, 13, D(-3)):
        for i, u in enumerate((-9.4, -2.6, 4.2, 10.4)): sign(u, 4.75, 3.5, 0, 1.0, .5, str(i + 1), 'marigold', 'dark'); lamp(u - 1.9, 4.7, 0, .9, .1, .16, 4.2, .6, 'bulb')
        for u in (-6, 1, 8): bench(u, -4.3, 2.0, 0, 2.4, 'teal'); take(u, -4.3, 1.4, .5)
    with frame(1, -6, D(-1)):
        for a, b in ((12.2, 4.2), (4.6, -4.2)): lights_on_post(a, b, K, 0, 4.2)
        for u in (3.4, 6.4): bench(u, 3.9, K, math.pi, 2.2, 'teal')
        board(-1.2, K + 2.4, -4.2, 0, 4.0, .85, 'BUS STAND', 'red')
    for x, z in some(BUS, 3, 1.2, 1.0, R=P):
        with world(x, z): tyres(0, 0, 2.0, 5); tyres(.95, .2, 2.0, 3); tyres(.3, .95, 2.0, 2); body(-.4, -.4, 1.3, .6, 2.0, 3.0); take(.4, .3, 1.1, 1.0)
    for i in range(7): lane(-31 + i * 8.6, 6.4, -27 + i * 8.6, 6.2, .22, (214, 208, 190), 210)
    for u in (-20.8, -9.6, 1.2): lane(u, 9.2, u, 16.8, .18, (214, 208, 190), 200)
    flood_marks(17.2, 3.2, D(-60)); handcart(-24.6, 3.2, D(80), 'jute'); birds(-6, K + 21, -6, 18, 6)

# green on the steps of the hills: tufts at the foot of each riser, some hanging over an edge
for n in (TEA, TIMBER, CHILLI, PUMP, BUS, COACH, MARKET):
    kept = [s for s in shapes if s[1] & GROUND and s[0] == BOX and abs(s[8]) < .01 and 3 < s[5][1] + s[6][1] < 7 and s[6][0] < 22 and math.hypot(s[5][0] - MID[n][0], s[5][2] - MID[n][1]) < 13]
    for s in kept:
        t = top_of(s); y = s[5][1] + s[6][1]; m = max(3, int((s[6][0] + s[6][2]) / 3.2))
        for i in range(m if n != MARKET else m // 2):
            j = P.randrange(4); f = P.uniform(.06, .94); (x0, z0), (x1, z1) = t[j], t[(j + 1) % 4]; x, z = x0 + (x1 - x0) * f, z0 + (z1 - z0) * f; d = math.hypot(x - s[5][0], z - s[5][2]); e = P.choice((.35, .5, 1.15)) / d; x, z = x + (s[5][0] - x) * e, z + (s[5][2] - z) * e
            with world(x, z): plant(TUFT, 0, 0, y - .05, P.uniform(.55, .95), P.choice(('grass', 'leaf', 'rice')))
R.setstate(KEPT)

# ---- what helps one on the way: at every way down and at both ends of every bridge a board with the name of the place behind it, each place in its own colour
OWN = {TEA: 'bottle', COACH: 'slate', KILN: 'brick', TIMBER: 'wood', MARKET: 'red', CHILLI: 'rust', CINEMA: 'teal', PUMP: 'blue', BUS: 'marigold'}
def finger(u, v, y, n, g=0):
    first = len(shapes); w = .29 * len(NAMES[n]) + .42
    with frame(u + w / 2, v):
        post(0, -.05, y, y + 2.55, .05, 'white', PLASTER, DETAIL); bit(0, y + 2.2, 0, w, .5, .05, OWN[n], PLANK); panel(0, y + 2.42, .031, w, .05, 'cream'); panel(0, y + 1.98, .031, w, .05, 'cream'); write_(NAMES[n], 0, y + 2.2, .04, .29, 'cream' if OWN[n] != 'marigold' else 'dark', w - .3)
    for i in range(first, len(shapes)): shapes[i] = (*shapes[i][:3], g, *shapes[i][4:])      # (what stands on a wall goes with the wall)
for n in range(9):
    for k in range(4):
        S = SIDE[n][k]
        if S.outer:
            with S.frame(): [finger(u + 2.2, 5.2, H['path'], n) for u in S.ramps]
for A, ua, B, ub in bridges:
    for S, u in ((A, ua), (B, ub)):
        with S.frame(): finger(u + 1.8, .3, H['bank'], S.n, group('bank%d' % (1 + S.k % 2), S.n))

# cloths over the bazaar, from roof to roof, and lines of lamps from the picture house over its yard
with place(MARKET):
    with frame(20, 0, D(6)):
        for i, (v, a, b) in enumerate(((-23.4, 5.0, 6.9), (-17.0, 5.2, 6.7), (-11.2, 5.1, 6.8), (9.4, 5.2, 6.8), (16.2, 5.9, 6.6), (21.6, 6.9, 5.0))):
            low = min(a, b) - .25; c = ('marigold', 'red', 'cream', 'teal', 'marigold', 'red')[i]; ramp(-2.75, v, a, -.1, v + .2, low, 2.0, c, SACK, thick=.04, flags=0); ramp(-.1, v + .2, low, 2.75, v, b, 2.0, c, SACK, thick=.04, flags=0)
with place(CINEMA): yard = [W(u, v) for u, v in ((4.4, 9.2), (14.6, 9.6), (4.6, -9.6), (14.8, -9.4))]
with SIDE[CINEMA][WEST].frame():
    with frame(0, -10.2, math.pi): front = [W(s * 5.2, 5.6) for s in (-1, 1)]
with world(0, 0):
    for x, z in yard:
        a, b = min(front, key=lambda q: math.dist(q, (x, z))); m = [(a + x) / 2, (b + z) / 2]; bulbs(a, K + 9.4, b, m[0], (K + 9.4 + 6.5) / 2 - .5, m[1], 8, 0); bulbs(m[0], (K + 9.4 + 6.5) / 2 - .5, m[1], x, 6.5, z, 8, .3)
def egret(u, v, y, a):
    """a white bird that stands in shallow water"""
    with frame(u, v, a):
        for s in (-.03, .03): post(0, s, y, y + .34, .012, 'dark', PLASTER, DETAIL)
        add(POST, (-.03, y + .43, 0), (.05, .24, .11), 'white', PLASTER, DETAIL, 0, 1.25); post(.17, 0, y + .5, y + .78, .035, 'white', PLASTER, DETAIL, .022); bit(.2, y + .8, 0, .1, .06, .05, 'white', PLASTER); bit(.31, y + .79, 0, .14, .018, .018, 'marigold', PLASTER)

for x, z, yaw, lit, g in PIERS:                                          # lanterns on the stone piers at the ends of the walls
    if lit:
        with world(x, z, yaw):
            slab(-.2, -.2, .2, .2, H['bank'] + .6, H['bank'] + .36, 'grey', STONE, DETAIL, g=g); slab(-.3, -.3, .3, .3, H['bank'] + 1.1, H['bank'] + 1.02, 'dark', IRON, DETAIL, g=g)
            if g: slab(-.17, -.17, .17, .17, H['bank'] + 1.02, H['bank'] + .6, 'lamp', PANEL, LAMP, g=g)
            else: lamp(0, H['bank'] + .81, 0, .34, .42, None, 4.5, .5, flags=0)
print('piers', len(PIERS), 'of a group', sum(p[4] > 0 for p in PIERS))
# ---- what stands about: cover on the floors, green, lamps with their wires
poles = []
FIRST = [[(*W_, *MID[n][:2]) for S in SIDE[n] for W_ in [(S.x + r * math.cos(S.yaw), S.z - r * math.sin(S.yaw)) for r in S.ramps + S.extra]] for n in range(9)]
with SIDE[CINEMA][WEST].frame(): STAGE = W(0, -14)
for S in SIDE[CINEMA]: FIRST[CINEMA] += [(S.x + r * math.cos(S.yaw), S.z - r * math.sin(S.yaw), *STAGE) for r in S.ramps if S.k != WEST]
def clear_view(n):
    """the tree just planted goes again when it stands in the first look from the top of a way down to the place's middle"""
    x, _, z = shapes[-1][5]
    for a, b, c, d in FIRST[n]:
        L = math.hypot(c - a, d - b); far = ((x - a) * (c - a) + (z - b) * (d - b)) / L; aside = abs((x - a) * (d - b) - (z - b) * (c - a)) / L
        if -2 < far < (34 if (c, d) == MID[n][:2] else L - 3) and aside < max(2.6, min(far * .34, 6 if (c, d) != MID[n][:2] else 99)): shapes.pop(); return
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
        with world(x, z): tree(0, 0, 2.0, R.uniform(.9, 1.2)); take(0, 0, .5, .5); clear_view(n)
    for k in range(4):
        S = SIDE[n][k]; free_u = lambda u: min([abs(u - r) for r in S.ramps + S.extra] + [abs(u - S.gate) if S.gate is not None else 99, 99 if S.kind != 'cart' else abs(u) - 6]) > 3.6
        with S.frame():
            half = S.L / 2 - 6; y = {-3.9: 6.8, -6.7: 5.6, -8.9: 4.4, -11.1: 3.2} if S.kind == 'steps' else {-3.9: 6.8, -6: 6.8} if S.kind == 'wall' else {}
            if S.kind == 'bank' and n == TEA: y = {}
            elif S.kind in ('bank', 'cart'): y = {v: 8.0 - (abs(v) - 2) * 6.15 / 14.4 - .1 for v in (-3.9, -7, -11)}
            u = -half + R.uniform(0, 5)
            while y and u < half:
                v = R.choice(list(y)[:2])
                if free_u(u): (palm if R.random() < .55 else tree)(u, v, y[v]); clear_view(n)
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
                    u = f * (S.L / 2 - 3); u += 3.4 if min(abs(u - r) for r in S.ramps) < 2.6 else 0; poles.append((*W(u, 2.4), 14.0))
                    post(u, 3.2, 8, 14.4, .11, 'dark', PLANK); slab(u - .06, 2.3, u + .06, 4.1, 14.05, 13.9, 'dark', PLANK, DETAIL)
                    if f in (-.4, .96): slab(u - .04, .9, u + .04, 3.2, 13.1, 13.0, 'dark', PLANK, 0); lamp(u, 12.94, .9, .34, .16, .5, 7.0, .6, flags=0)
                    if last is not None:
                        for e in (2.4, 4.0): add(WIRE, (last, 14.0, e), (u, 14.0, e), 'dark', PLASTER, DETAIL)
                    last = u
for n, spots in ((COACH, ((3, 2.7), (-8, -1), (-6.4, 2.5))), (BUS, ((9, -2.6), (3, -3.4), (-1.6, 3), (11.4, .4))), (CHILLI, ((3, -9), (-3.4, -8), (3, 9), (-3, 6))), (MARKET, ((4, 4), (-4.4, -3)))):
    a = {COACH: D(4), BUS: D(-1), CHILLI: D(3), MARKET: 0}[n]
    with place(n):
        with frame(*{COACH: (0, 1), BUS: (1, -6), CHILLI: (-1, 0), MARKET: (-9, -2)}[n], a):
            for u, v in spots: crate(u, v, K, 1.15, R.choice(['wood', 'jute', 'wood']))
def blob(u, v, hw, hd, y, a, col, paint):
    with frame(u, v, a): slab(-hw, -hd, hw, hd, y, -.2, col, EARTH, G, paint=paint)
# ---- twenty landings along the shore, each with a pier, stone stairs up the bank and one way to the ring road
@known('boat', None)
def boat(u, v, y, a, col='wood'):
    with frame(u, v, a):
        for b, w, h, yy, c in ((0, .72, .12, .15, 'dark'), (.78, .1, .34, .4, col), (-.78, .1, .34, .4, col)): add(BOX, (0, y + yy, b), (2.7, h, w), c, PLANK, 0)
        for s in (1, -1): add(BOX, (s * 3.2, y + .62, 0), (.8, .12, .5), col, PLANK, 0, 0, s * .45)
        add(BOX, (-.6, y + 1.5, 0), (1.2, .06, .95), 'jute', THATCH, 0)
def lids(x, z, r=12.0):
    """the ground round a point as a function: how high the highest box under a point lies, below `top`"""
    near = [(c, h, math.cos(q), math.sin(q), math.cos(p), math.sin(p)) for t, fl, la, g, col, c, h, q, p in shapes if t == BOX and fl & SOLID and math.hypot(c[0] - x, c[2] - z) < r + math.hypot(h[0], h[2])]
    def lid(X, Z, top):
        best = -9.0
        for c, h, cy, sy, cp, sp in near:
            dx, dz = X - c[0] + h[1] * cy * sp, Z - c[2] - h[1] * sy * sp; a, b = (dx * cy - dz * sy) / cp, dx * sy + dz * cy
            if abs(a) <= h[0] and abs(b) <= h[2] and best < c[1] + a * sp + h[1] * cp < top: best = c[1] + a * sp + h[1] * cp
        return best
    return lambda v, w=3.2, top=8.6: max(lid(*W(u, v), top) for u in (-w / 2, -w / 4, 0, w / 4, w / 2))
def flight(v0, y0, v1, y1, w, ground):
    """stone stairs from v0 up to v1 which lie on the ground everywhere: straight, or in two or three parts where the bank bulges"""
    row = [(0, y0)] + [(f, ground(v0 + (v1 - v0) * f, w) + .03) for f in (i / 40 for i in range(3, 39))] + [(1, y1)]; hull = []; rise = lambda a, b: (b[1] - a[1]) / (b[0] - a[0])
    for p in row:
        while len(hull) > 1 and rise(hull[-2], hull[-1]) <= rise(hull[-2], p): hull.pop()
        hull.append(p)
    over = lambda i: hull[i][1] - hull[i - 1][1] - rise(hull[i - 1], hull[i + 1]) * (hull[i][0] - hull[i - 1][0])
    while len(hull) > 2 and (len(hull) > 4 or min(over(i) for i in range(1, len(hull) - 1)) < .12): del hull[min(range(1, len(hull) - 1), key=over)]
    line = lambda f: next(a[1] + rise(a, b) * (f - a[0]) for a, b in zip(hull, hull[1:]) if f <= b[0]); up = max(max(y - line(f) for f, y in row), 0)
    for a, b in zip(hull, hull[1:]): ramp(0, v0 + (v1 - v0) * a[0], a[1] + up, 0, v0 + (v1 - v0) * b[0], b[1] + up, w, 'cream', STAIRS, flags=G, paint=STONES)
def on_line(n, k, u):
    """the point of the shore whose own straight line inland ends at the way over the wall at u"""
    S = SIDE[n][k]; best = None
    for line in edge:
        for q in resample(line, .5, False)[8:-8]:
            v0, v1 = S.v_of(q[0], q[1]), S.v_of(q[0] - q[2], q[1] - q[3])
            if v1 - v0 > -.9: continue
            t = (5.4 - v0) / (v1 - v0); w = S.u_of(q[0] - q[2] * t, q[1] - q[3] * t)
            if t > 5 and (best is None or abs(w - u) < best[0]): best = (abs(w - u), q, t)
    return tuple(best[1]) + (best[2],)
spots, reach = [], []                                                    # reach: how far it is from the land's edge to the foot of the way over the wall
for n, k, u in LINES: q = on_line(n, k, min(SIDE[n][k].ramps + SIDE[n][k].extra, key=lambda r: abs(r - u))); spots.append(tuple(q[:5])); reach.append(q[5])
def bank_y(v): return 4.79 - .3729 * (v + .05)
with world(0, 0):                                                       # the ring road: lamps outside, trees on its slope, carts' loads as cover
    for i, (x, z, ox, oz) in enumerate(resample(ring_line(0), 21.0)):
        if all(math.hypot(x - m[0][0], z - m[0][1]) > 16 for m in MOUTHS.values()):
            with world(x, z, math.atan2(ox, oz)):
                X, Z = W(0, 10.5)
                if all(abs((X - q[0]) * q[3] - (Z - q[1]) * q[2]) > 3.2 or (X - q[0]) * q[2] + (Z - q[1]) * q[3] < -r - 1 for q, r in zip(spots, reach)):      # (never before a landing's board)
                    poles.append((X, Z, 14.05)); post(0, 10.5, 8, 14.2, .11, 'dark', PLANK); slab(-.05, 8.7, .05, 10.6, 14.1, 13.98, 'dark', PLANK, 0); lamp(0, 13.88, 8.8, .4, .18, .6, 7.5, .62, flags=0)
                if i % 3 != 1: (palm if i % 2 else tree)(8.5, 14.2, 6.2)
                if i % 4 == 2: crate(5.5, R.choice([4.6, 9.4]), 8.0, 1.2, R.choice(['wood', 'grey', 'wood']))
                way((0, 7.2, 8.0), (10.5, 7.2, 8.0))
def room(x, z, ox, oz, lim=199.0): return min(((lim - abs(p)) / abs(q) if p * q > 0 and abs(q) > .05 else 99) for p, q in ((x, ox), (z, oz)))
def village(name, end):
    """what the people of a river place live from; u along the shore, v out to the river, the land's edge at 0"""
    if name == 'FERRY ROPE':                                            # a raft on a rope over the river
        for u in (-3.4, 3.4): post(u, 9.6, .2, 5.4, .22, 'dark', BARK); rope(u, 5.1, 9.6, u * .4 - 3.6, 1.3, end + 9)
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
            rope(15, 7.05, v, 25, 7.05, v)
            for i in range(5): u = 16.2 + i * 1.9; hang = 7.05 - 3.6 * ((u - 15) / 10) * (1 - (u - 15) / 10); slab(u - .75, v - .03, u + .75, v + .03, hang, hang - R.uniform(1.1, 1.5), R.choice(['teal', 'marigold', 'white', 'red', 'river']), SACK, DETAIL)
    elif name == 'LOTUS POND':                                          # a pond in a rim of stone, lotus on it
        u0, v0, u1, v1 = 15.4, -13, 28.4, -3.4; stroke([(u0, v0), (u1, v0), (u1, v1), (u0, v1)], (62, 104, 92), 255, 5.0); take((u0 + u1) / 2, (v0 + v1) / 2, 7, 5.4)
        for q in ((u0 - .5, v0 - .5, u1 + .5, v0), (u0 - .5, v1, u1 + .5, v1 + .5), (u0 - .5, v0, u0, v1), (u1, v0, u1 + .5, v1)): slab(*q, 5.35, 4.6, 'moss', STONE)
        sheet(2, [(u0, v0, 5.02), (u1, v0, 5.02), (u1, v1, 5.02), (u0, v1, 5.02)])
        for i in range(26):
            u, v, r = R.uniform(u0 + .8, u1 - .8), R.uniform(v0 + .8, v1 - .8), R.uniform(.35, .7); post(u, v, 5.02, 5.07, r, 'leaf' if i % 3 else 'rice', LEAVES, DETAIL)
            if i % 3 == 0: post(u + .2, v, 5.07, 5.42, .05, 'white', PLASTER, DETAIL, .2)
    elif name == 'NET RACKS':                                           # a great net on four poles over the water, nets hung up to dry
        for s in (-1, 1): post(-7 + s * 2.2, 8.8, .3, 7.6, .16, 'wood', BARK); rope(-7 + s * 2.2, 7.4, 8.8, -7 + s * 2.7, 3.5, 16.4)
        slab(-9.4, 8.7, -4.6, 8.95, 7.7, 7.45, 'wood', PLANK, DETAIL)
        for i in range(5): rope(-9.7, 3.5, 10.6 + i * 1.45, -4.3, 3.5, 10.6 + i * 1.45); rope(-9.7 + i * 1.35, 3.5, 10.6, -9.7 + i * 1.35, 3.5, 16.4)
        for j in range(3):
            v = -11.4 + j * 3
            for u in (15, 20, 25): post(u, v, 4.8, 6.9, .08, 'wood', BARK, DETAIL)
            for k in range(4): slab(15, v - .03, 25, v + .03, 6.85 - k * .42, 6.8 - k * .42, 'river', SACK, DETAIL)
villages = {}
def hut(u, v, w, d, y, a, *look, **more):
    """a house of the shore on a plinth of stone: where the bank already falls, its floor does not hang"""
    with frame(u, v, a): slab(-w / 2 - .16, -d / 2 - .16, w / 2 + .16, d / 2 + .16, y + .006, y - 1.7, 'grey', STONE, flags=G, paint=STONES)
    house(u, v, w, d, y, a, *look, **more)
def dry(u, v):
    """no house stands on a mole of the river arm"""
    x, z = W(u, v); return all(not (abs((x - t[0]) * math.cos(t[2]) - (z - t[1]) * math.sin(t[2])) < L / 2 + 6.6 and 4 < (x - t[0]) * math.sin(t[2]) + (z - t[1]) * math.cos(t[2]) < 44) for t, L in MOUTHS.values())
for name, x, z in OUTER: villages[min((i for i in range(20) if i not in villages), key=lambda i: math.hypot(spots[i][0] - x, spots[i][1] - z))] = name
HUTS = {'FERRY ROPE': ('teal', 'rust'), 'RICE STEPS': ('cream', 'rust'), 'BOAT STEPS': ('white', 'red'), 'BETEL ROWS': ('clay', 'bottle'), 'SALT PANS': ('white', 'slate'), 'WASHING STONES': ('cream', 'brick'), 'LOTUS POND': ('river', 'brick'), 'NET RACKS': ('wood', 'river')}
for i, (x, z, ox, oz, deep) in enumerate(spots):
    with world(x, z, math.atan2(ox, oz)):
        take(0, -reach[i] / 2, 2.4, reach[i] / 2); end = min(16.4, room(x, z, ox, oz)); at = min(12.6, end - 1.6); wide = 1.3
        slab(-wide, 8.7, wide, end, 1.35, 1.1, 'wood', PLANK); ground = lids(x, z, 12 + deep); flight(9.6, 1.2, -.2, 4.87, 3.2, ground); foot = next(v for v in (-1 - .1 * j for j in range(400)) if ground(v) > 4.92); head = next(v for v in (foot - .1 * j for j in range(120)) if ground(v) > 7.96)
        flight(foot + .5, 4.6, head - .1, 8.06, 3.2, ground); slab(-1.6, foot - .4, 1.6, 0, 4.87, 4.4, 'cream', STONE, G, paint=STONES)
        for v in (11.5, end - .3):
            for s in (-1, 1): post(s * (wide + .1), v, -.5, 2.3, .1, 'dark', PLANK, DETAIL)
        for s in (-1, 1): post(s * 2.0, -deep - 5.4, 7.6, 10.4, .12, 'dark', PLANK); slab(s * 2.0 - .22, -deep - 5.62, s * 2.0 + .22, -deep - 5.18, 10.8, 10.4, 'lamp', PANEL, LAMP); pools.append((*W(s * 2.0, -deep - 5.4), 10.6, 3.2, .22))
        side = -1 if i % 2 else 1; post(side * (wide + .1), end - .3, 2.2, 4.5, .07, 'dark', PLANK, DETAIL); bit(side * (wide - .15), 4.44, end - .3, .6, .06, .06, 'dark', IRON); lamp(side * (wide - .4), 4.22, end - .3, .3, .34, None, 0, 0)       # a light at the end of the pier
        for q in range(26):                                             # reeds and stones along the water
            s = P.choice((-1, 1)); u, v = s * P.uniform(3.2, 15), P.uniform(3.6, 10.6)
            if q % 4 == 3: post(u, v, bank_y(v) - .25, bank_y(v) + P.uniform(.12, .4), P.uniform(.25, .6), P.choice(('grey', 'moss', 'clay')), STONE, DETAIL, P.uniform(.12, .22))
            else: kept_ = R.getstate(); plant(TUFT, u, v, bank_y(v) - .08, P.uniform(1.0, 1.9), P.choice(('rice', 'grass', 'leaf', 'palm'))); R.setstate(kept_)
        n = min(range(9), key=lambda n: math.dist(W(0, -26), MID[n][:2])); w = 1.02 * .62 * len(NAMES[n]) + .9                    # over the stairs' head the name of the place that lies nearest
        with frame(0, -deep - 5.4):
            for s in (-1, 1): post(s * 2.0, 0, 10.6, 11.36, .09, 'dark', PLANK, 0)          # (up to the board, never before its words)
            slab(-w / 2, -.06, w / 2, .06, 12.5, 11.35, OWN[n], PLANK, 0)
            for e in (11.42, 12.43): panel(0, e, .065, w, .07, 'cream', flags=0)
            write_(NAMES[n], 0, 11.925, .075, .64, 'cream' if OWN[n] != 'marigold' else 'dark', w - .4, 0)
        X, Z = W(0, at); landings.append((X, 1.35, Z, math.atan2(-ox, -oz))); take(0, 4, 2.4, 14 + deep / 2)
        way((0, at, 1.35), (0, 4, bank_y(4)), (0, -1.5, 4.87), (0, -deep + .8, 4.87), (0, -deep - 7.2, 8.0), (0, -reach[i], 8.0)); boat(R.choice([-4.2, 4.2]), end - 2.5, .62, Q + R.uniform(-.3, .3), R.choice(['teal', 'brick', 'wood']))
        if i in villages:
            name = villages[i]; col, rcol = HUTS[name]; wl = PLANK if col == 'wood' else PLASTER; X, Z = W(0, -5); places.append((name, X, Z, '', -1, (0,) * 8, 0, (0, 0, 0)))
            hut(-9.5, -4.6, 7, 5.8, 4.8, D(3), col, 'gable', rcol, wall=wl); hut(9.8, -4.9, 7, 5.8, 4.8, D(-4), 'cream' if col != 'cream' else 'clay', 'gable', rcol); t = -1 if dry(-19.5, -4.4) else 1; hut(19.5 * t, -4.4, 6, 5.2, 4.8, D(8), 'wood', 'shed', 'river', wall=PLANK)
            for u, v in ((-5.2, -9), (5, -1.4), (15.4, -6), (-14.6, -7.4)): crate(u, v, 4.8, 1.15, R.choice(['wood', 'jute']))
            village(name, end); boat(6.6, end - 1.4, .62, Q, 'teal'); way((-14, -8.4, 4.8), (-5, -1.6, 4.8), (5, -8.6, 4.8), (15, -2, 4.8), (3.4, -4, 4.8), (-4.4, -5, 4.8), (23.6 * t, -5, 4.8))
with world(0, 0):                                                       # a wire from the nearest pole to each house
    for X, y, Z, w, d, _, floors, a in houses:
        x, z, h = min(poles, key=lambda p: math.dist(p[:2], (X, Z)))
        with world(X, Z, a): u, v = min(((s * (w / 2 - .1), t * (d / 2 - .1)) for s in (-1, 1) for t in (-1, 1)), key=lambda q: math.dist(W(*q), (x, z))); X1, Z1 = W(u, v)
        if math.dist((x, z), (X1, Z1)) < 42: rope(x, h, z, X1, y + floors * 3.05 - .3, Z1, 'dark', .014)
PL = places; places = []
for n in range(9):
    S = SIDE[n][GATE[n]]
    with S.frame(): gx, gz = W(S.gate, 0)
    places.append((NAMES[n], MID[n][0], MID[n][1], 'SWNE'[GATE[n]], n, tuple(c for p in CREST[n] for c in p), MID[n][2], (gx, gz, S.yaw)))
places += PL
for line in edge:                                                       # white birds at the water's edge
    for x, z, ox, oz, deep in resample(line, 23.0, False)[1:-1]:
        with world(x, z, math.atan2(ox, oz)):
            for _ in range(P.choice((0, 1, 1, 2)) if min(math.dist((x, z), (p[0], p[2])) for p in landings) > 15 else 0): v = P.uniform(8.6, 11.4); egret(P.uniform(-6, 6), v, max(bank_y(v), .62), P.uniform(0, 6.3))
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
# ---- life on the canals: on each side stone stairs down to the water (the way out for whoever fell in), a lantern at their head, a
# boat between poles at their foot, lilies and reeds
V = random.Random(641); ghats = 0
def lilies(u, v, y, n, r):
    for i in range(n):
        a, d = V.uniform(0, 2 * math.pi), r * math.sqrt(V.random()); p, q, s = u + d * math.cos(a) * 1.9, v + d * math.sin(a), V.uniform(.26, .56); post(p, q, y - .03, y + .02 + .004 * i, s, V.choice(('leaf', 'rice', 'palm')), LEAVES, DETAIL)
        if i % 4 == 0: post(p + s * .3, q, y + .02, y + .3, .05, V.choice(('white', 'white', 'red')), PLASTER, DETAIL, .17)
for a, ka, b, kb in PAIRS:
    for S, T in ((SIDE[a][ka], SIDE[b][kb]), (SIDE[b][kb], SIDE[a][ka])):
        with S.frame():
            wide = min(S.v_of(*T.a), S.v_of(*T.b)) - 7.6; busy = [q for A, ua, B, ub in bridges for Z, q in ((A, ua), (B, ub)) if Z is S] + ([S.gate] if S.gate is not None else [])
            free = lambda u, r: abs(u) < S.L / 2 - 8 and all(abs(u - q) > r for q in busy)
            spots_ = [V.uniform(-S.L / 2 + 9, S.L / 2 - 9) for _ in range(200)]
            for u in spots_:                                            # the stairs: a platform before the path, a flight along the wall
                way_ = V.choice((-1, 1))
                if not all(free(u + way_ * d, 4.6) for d in range(0, 14, 2)): continue
                slab(min(u, u - way_ * 1.8), 3.7, max(u, u - way_ * 1.8), 5.7, 8.012, 4.1, 'cream', STONE, flags=G, paint=STONES); ramp(u - way_ * .02, 4.7, 8.01, u + way_ * 7.4, 4.7, 4.36, 2.0, 'cream', STAIRS, flags=G, paint=STONES); ghats += 1
                post(u - way_ * 1.6, 5.5, 8.0, 10.5, .06, 'dark', IRON, DETAIL); slab(u - way_ * 1.6 - .3, 5.44, u - way_ * 1.6 + .3, 5.56, 10.5, 10.44, 'dark', IRON, DETAIL); lamp(u - way_ * 1.6, 10.2, 5.2, .26, .34, None, 4.0, .5, flags=0)
                p = u + way_ * 12.6; boat(p, 5.1, 4.87, D(V.uniform(-5, 5)) + (math.pi if way_ < 0 else 0), V.choice(('teal', 'brick', 'wood', 'marigold')))
                for d in (-3.3, 3.3): post(p + d, 6.3, 4.2, V.uniform(6.2, 6.8), .07, 'dark', BARK, DETAIL)
                busy += [u + way_ * 3, u + way_ * 7, u + way_ * 12]; break
            for u in [q for q in spots_ if free(q, 5.0)][:2]:           # lilies along the wall, where no boat lies
                lilies(u, 5.6 + V.uniform(0, max(wide - 5.5, .1)), 5.0, V.randint(9, 14), V.uniform(1.0, 1.7)); busy.append(u)
            kept = R.getstate()
            for i, u in enumerate(spots_[100:100 + int(S.L / 6)]):      # grass on the edge of the path, reeds in the water at the wall's foot
                if not free(u, 3.4): continue
                if i % 2: plant(TUFT, u, 3.5, 8.0, V.uniform(.5, .8), V.choice(('leaf', 'palm', 'rice')))
                else:
                    for j in range(V.randint(2, 4)): plant(TUFT, u + (j - 1.5) * V.uniform(.5, .9), V.uniform(4.2, 4.8), 4.4, V.uniform(1.3, 2.0), V.choice(('rice', 'palm', 'grass')))
            R.setstate(kept)
print('stairs into the canals', ghats)
# ---- the end of the world: where the river gets too deep a line of fishing stakes with ropes and floats, boats tied to it, and before
# each pier a board that says why (four unseen walls stand behind it)
T_ = random.Random(88); END = 199.75
for a in range(4):
    with world(0, 0, a * Q):
        u = -END; last = None
        while u < END:
            y, v = T_.uniform(1.7, 2.7), END + T_.uniform(-.2, .15); post(u, v, -.4, y, T_.uniform(.045, .06), T_.choice(('bark', 'dark', 'wood')), BARK, DETAIL)
            if last:
                rope(last[0], last[2] - .1, last[1], u, y - .1, v, 'jute', .022); rope(last[0], last[2] - .75, last[1], u, y - .75, v, 'dark', .014)
                post(last[0] + (u - last[0]) * .5, v - .12, .68, .92, .15, T_.choice(('marigold', 'red', 'white')), PLASTER, DETAIL, .07)
            last = (u, v, y); u += T_.uniform(4.6, 7.2)
        u = -END + 26
        while u < END - 24:                                             # boats tied to the stakes, never before a pier
            x, z = W(u, END - 2.4)
            if min(math.dist((x, z), (p[0], p[2])) for p in landings) > 17: boat(u, END - 2.6, .62, D(T_.uniform(-7, 7)), T_.choice(('teal', 'brick', 'wood', 'marigold')))
            u += T_.uniform(44, 66)
for (x, z, ox, oz, deep) in spots:
    with world(x, z, math.atan2(ox, oz)):
        v = room(x, z, ox, oz, END) - .1
        for s in (-1.45, 1.45): post(s, v + .12, -.4, 3.5, .08, 'white', PLASTER, 0)
        with frame(0, v, math.pi): sign(0, 2.95, .06, 0, 3.3, .72, 'DEEP WATER', 'red', 'cream', 0)
# (not in the map of today: python3 make_bay.py <folder> gardens; its last form was never looked at)
if 'gardens' in sys.argv[2:]:
    # ---- the first step on land: beside the stairs of every landing the bank is somebody's garden or place of work (terraces of flowers,
    # painted pots, beans on sticks, stones and ferns, goods that wait for the boat), and white stones mark the edge of the road
    Q_ = random.Random(1207)
    @known('flowers', None)
    def bloom(u, v, y, a=0.0, s=1.0, col='red'): add(BOX, (u, y + .26 * s, v), (.42 * s, .3 * s, .42 * s), col, LEAVES, DETAIL | LEAF, a)
    def bench(u, v, y, a):
        with frame(u, v, a):
            slab(-.95, -.22, .95, .22, y + .46, y + .38, 'wood', PLANK); [slab(p - .06, -.18, p + .06, .18, y + .38, y - .1, 'dark', PLANK, DETAIL) for p in (-.7, .7)]
            for h in (.72, .92): slab(-.95, .2, .95, .25, y + h + .06, y + h - .06, 'wood', PLANK, DETAIL)
            for p in (-.8, .8): slab(p - .04, .22, p + .04, .28, y + .98, y + .3, 'dark', PLANK, DETAIL)
        take(u, v, 1.1, .5, a)
    def pot(u, v, y, s=1.0, plant_=True):
        post(u, v, y - .06, y + .44 * s, .17 * s, 'brick', PLASTER, DETAIL, .27 * s); post(u, v, y + .2 * s, y + .3 * s, .235 * s, 'white', PLASTER, DETAIL, .255 * s); post(u, v, y + .43 * s, y + .45 * s, .23 * s, 'dark', EARTH, DETAIL)
        if plant_: bloom(u, v, y + .36 * s, Q_.uniform(0, 6.2), .74 * s)
    kinds_ = ['terrace', 'pots', 'beans', 'stones', 'goods']
    for i, (x, z, ox, oz, deep) in enumerate(spots):
        with world(x, z, math.atan2(ox, oz)):
            ground = lids(x, z, 14 + deep); kind = kinds_[(i * 2 + i // 5) % 5]; kept_ = R.getstate()
            def low(u, v):
                with frame(u, v): return ground(0, 0)
            def open_(u, v, r): X, Z = W(u, v); return clear(X, Z, r)
            for s in (-1, 1):
                foot = next((v for v in (-1 - .1 * j for j in range(300)) if low(s * 4, v) > 4.95), None); head = next((v for v in ((foot or 0) - .1 * j for j in range(130)) if low(s * 4, v) > 7.93), None)
                if foot is None or head is None or foot - head < 4: continue
                run = foot - head; at_f = lambda f: foot - run * f
                for j in range(7):                                          # the road's white stones
                    u = s * (2.3 + j * 1.25)
                    if low(u, head - .25) > 7.9 and open_(u, head - .25, .1) or j == 0: slab(u - .18, head - .38, u + .18, head - .12, 8.24, 7.9, 'white', STONE, DETAIL)
                if kind == 'terrace':
                    for j, f in enumerate((.16, .42, .68)):
                        v = at_f(f); col = ('red', 'marigold', 'white')[(i + j) % 3]
                        for k in range(4):
                            u0, u1 = s * (2.05 + k * 1.3), s * (2.05 + (k + 1) * 1.3); a, b = low(u0, v), low(u1, v)
                            if a < 4 or b < 4 or abs(a - b) > .5 or not (k == 0 or open_((u0 + u1) / 2, v, .5)): break
                            add(BOX, ((u0 + u1) / 2, (a + b) / 2 + .04, v), (.66, .17, .13), 'cream' if j % 2 else 'grey', STONE, DETAIL, 0, math.atan2(b - a, u1 - u0) if u1 > u0 else math.atan2(a - b, u0 - u1))
                            for q in (.28, .8): u = u0 + (u1 - u0) * q; bloom(u, v - .5, low(u, v - .5) - .02, Q_.uniform(0, 6.2), Q_.uniform(.85, 1.15), col)
                elif kind == 'pots':
                    for j in range(6): v = at_f(.04 + j * .185); pot(s * 2.12, v, low(s * 2.12, v), Q_.uniform(.9, 1.15))
                    for j in range(9):
                        u, v = s * Q_.uniform(3.0, 7.2), at_f(Q_.uniform(.02, .9))
                        if open_(u, v, .4): (bloom(u, v, low(u, v) - .02, Q_.uniform(0, 6.2), Q_.uniform(.8, 1.2)) if j % 3 else plant(TUFT, u, v, low(u, v) - .05, Q_.uniform(.7, 1.1), 'grass'))
                elif kind == 'beans':
                    last = None
                    for j in range(8):
                        v = at_f(j / 7); y = low(s * 2.05, v); post(s * 2.05, v, y - .2, y + Q_.uniform(.88, 1.0), .035, 'wood', BARK, DETAIL)
                        if last: [rope(s * 2.05, last[1] + h, last[0], s * 2.05, y + h, v, 'jute', .034) for h in (.42, .8)]
                        last = (v, y)
                    for j in range(3):                                      # three beds of dark earth across the slope, each with its row of round heads
                        v, us = at_f(.2 + j * .27), [s * (2.9 + k * .82) for k in range(6)]; us = [u for u in us if open_(u, v, .35)]
                        if len(us) < 3: continue
                        for p, q in zip(us, us[1:]):
                            y0, y1 = low(p, v), low(q, v)
                            if abs(p - q) < .9 and abs(y0 - y1) < .4: add(BOX, ((p + q) / 2, (y0 + y1) / 2 - .02, v), (.44, .09, .36), 'mud', EARTH, DETAIL, 0, math.atan2(y1 - y0, q - p) if q > p else math.atan2(y0 - y1, p - q))
                        for u in us:
                            y, r = low(u, v) + .05, Q_.uniform(.25, .33); col = ('leaf', 'grass', 'palm')[j]
                            post(u, v, y - .05, y + r * .62, r * .62, col, LEAVES, DETAIL, r); post(u, v, y + r * .62, y + r * 1.35, r, col, LEAVES, DETAIL, r * .3)
                            if j == 1: bit(u + .1, y + r * 1.3, v - .08, .09, .09, .09, 'marigold', PLASTER)
                elif kind == 'stones':
                    for j in range(9):
                        u, v, r = s * (2.15 + Q_.random() ** 1.5 * 4.6), at_f(Q_.uniform(.02, .98)), Q_.uniform(.22, .55)
                        if u * s < 2.5 or open_(u, v, r): y = low(u, v); post(u, v, y - .3, y + r * Q_.uniform(.5, .9), r, Q_.choice(('grey', 'moss', 'grey', 'clay')), STONE, DETAIL, r * Q_.uniform(.45, .7))
                    for j in range(8):
                        u, v = s * Q_.uniform(2.3, 7), at_f(Q_.random())
                        if open_(u, v, .4) or u * s < 2.6: (bloom(u, v, low(u, v) - .02, Q_.uniform(0, 6.2), .9) if j % 4 == 0 else plant(TUFT, u, v, low(u, v) - .06, Q_.uniform(.8, 1.35), Q_.choice(('palm', 'leaf'))))
                elif i not in villages:                                     # goods: on a floor of planks at the foot of the bank, under nets and sacks
                    u, v = s * 4.6, foot + 1.9
                    if open_(u, v, 1.7) and abs(low(u, v) - 4.8) < .2:
                        with frame(u, v, D(Q_.uniform(-6, 6))):
                            slab(-1.8, -1.25, 1.8, 1.25, 4.92, 4.7, 'wood', PLANK, DETAIL)
                            if s < 0: crate(-.9, -.4, 4.9, 1.15, 'wood', a=D(4)); crate(.55, -.45, 4.9, 1.15, 'grey', a=D(-7)); crate(-.7, -.35, 6.05, .9, 'jute', a=D(20)); post(1.25, .6, 4.9, 5.7, .32, 'teal', IRON, DETAIL)
                            else: stack(0, -.45, 2.6, 1.1, 4.9, 'jute', BAGS, .95); [post(p, .75, 4.9, 5.68, .31, c, IRON, DETAIL) for p, c in ((-.9, 'brick'), (-.2, 'teal'))]
                    for j in range(6):
                        u, v = s * Q_.uniform(2.4, 7), at_f(Q_.random())
                        if open_(u, v, .4): plant(TUFT, u, v, low(u, v) - .06, Q_.uniform(.8, 1.2), Q_.choice(('grass', 'leaf')))
            if i not in villages and kind != 'goods':                       # and where one waits for the boat
                for s in ((1, -1) if i % 2 else (-1, 1)):
                    u, v = s * 5.2, -1.6
                    if not open_(u, v, 1.6) or abs(low(u, v) - 4.8) > .25: continue
                    bench(u, v, low(u, v), Q_.uniform(-.2, .2)); pot(u + 1.5, v, low(u + 1.5, v), 1.2); pot(u - 1.5, v, low(u - 1.5, v), 1.2); break
            R.setstate(kept_)
    print('landings:', ', '.join('%d %s' % (i, kinds_[(i * 2 + i // 5) % 5]) for i in range(len(spots))))
# (not in the map of today: python3 make_bay.py <folder> 48; the landings for forty-eight people)
if '48' in sys.argv[2:]:
    # ---- twenty-eight small landings between the great ones, so that forty-eight land at once and each at a place of his own: a pier of planks,
    # a trodden path up the bank to the ring road and, where no way over the wall lies straight ahead, a wooden one more. They are built last:
    # nothing else moves for them, only what stands in their way goes
    SMALL = ((0, 43), (0, 94), (0, 118), (0, 165), (0, 229), (0, 290), (0, 344), (0, 367), (0, 428), (0, 448), (0, 507), (0, 551),
             (1, 50), (1, 76), (1, 130), (1, 187), (1, 207), (1, 257), (1, 316), (1, 341), (1, 398), (1, 458), (1, 516), (1, 543), (1, 611), (1, 629), (1, 670), (1, 728))      # (line of the shore, metre on it)
    N_ = random.Random(4801); shore_ = [resample(line, 1.0, False) for line in edge]; small_ = []
    def ahead(x, z, ox, oz):
        """the outer wall that lies straight inland of a point of the shore: (side, where on it, how far)"""
        best = None
        for n in range(9):
            for k in range(4):
                S = SIDE[n][k]
                if not S.outer: continue
                v0, v1 = S.v_of(x, z), S.v_of(x - ox, z - oz)
                if v1 - v0 > -.7: continue
                t = (5.4 - v0) / (v1 - v0); u = S.u_of(x - ox * t, z - oz * t)
                if t > 5 and abs(u) < S.L / 2 - 3.4 and (best is None or t < best[2]): best = (S, u, t, k)
        return best
    def out_of_the_way(x, z, ox, oz, v0, v1, wide):
        """small things (grass, stones, a crate, a tree) between two points of a landing's line go"""
        for i in reversed(range(len(shapes))):
            t, fl, la, g, col, c, h, yaw, p = shapes[i]; dx, dz = c[0] - x, c[2] - z; v = dx * ox + dz * oz; u = abs(dx * oz - dz * ox)
            if t in (WIRE, SMOKE, BIRDS) or fl & (GROUND | HIDDEN) or v < v0 - 1 or v > v1 + 1: continue
            r = 1.0 if t in (PALM, TREE, BANANA, BAMBOO) else .3 if t == TUFT else max(h[0], h[2]) if t != SIGN else h[0]
            if u < wide + r and max(h[0], h[2]) < 1.6 + 9 * (t in (PALM, TREE, BANANA, BAMBOO, TUFT)):
                del shapes[i]; gone_.append((t, la, round(v, 1)))
                for q in KNOWN: q[5] -= q[5] > i
    for ln, m in SMALL:
        x, z, ox, oz, deep = shore_[ln][m]; gone_ = []; wall = ahead(x, z, ox, oz); kind = 'road'
        with world(x, z, math.atan2(ox, oz)):
            ground = lids(x, z, 14 + deep); end = min(14.4, room(x, z, ox, oz, 199.0) - 1.2); at = end - 1.9
            foot = next((v for v in (-1 - .1 * j for j in range(400)) if ground(v, 1.6) > 4.92), -deep); head = next((v for v in (foot - .1 * j for j in range(120)) if ground(v, 1.6) > 7.9), foot - 8)
            out_of_the_way(x, z, ox, oz, head - .6, end + 1.5, 1.0)
            slab(-.95, 8.55, .95, end, 1.35, 1.17, 'wood', PLANK)
            for v in (11.2, end - .2):
                for s in (-1, 1): post(s * 1.05, v, -.5, 2.05 if v > 12 else 1.6, .085, 'dark', PLANK, DETAIL)
            bend = [(N_.uniform(-.25, .25), v) for v in (6.4, 3.2, 0, -2.4)]                                                                                       # the trodden path, never quite straight
            row = [(0, 8.9)] + bend + [(0, foot + .4), (0, head - 1.4)]
            for (u0, v0), (u1, v1) in zip(row, row[1:]): lane(u0, v0 + .3, u1, v1 - .3, 1.5, (150, 128, 92), 150, 8.4); lane(u0, v0 + .3, u1, v1 - .3, .8, (164, 144, 106), 150, 8.4)
            for v in [q for q in (7.6, 6.2, 4.8, 3.4, 2.0, .7)] + [foot + (head - foot) * f for f in (.12, .32, .52, .72, .92)]:                               # logs as steps
                y = ground(v, 1.2); slab(-.72 + N_.uniform(-.06, .06), v - .08, .72 + N_.uniform(-.06, .06), v + .08, y + .07, y - .12, N_.choice(('bark', 'dark', 'wood')), BARK, DETAIL)
            X, Z = W(0, at); landings.append((X, 1.35, Z, math.atan2(-ox, -oz))); take(0, 4, 1.4, 14 + deep / 2)
            way((0, at, 1.35), (0, 4, bank_y(4)), (0, -1.5, 4.87), (0, foot + .8, 4.87), (0, head - 1.4, 8.0))
            far = -head + 6.0
        if wall:
            S, u, t, k = wall; near_ = [r for r in S.ramps + S.extra if abs(u - r) <= 1.5]; clash = [r for r in S.ramps + S.extra if 1.5 < abs(u - r) < 5.0] + ([0] if S.kind == 'cart' and 5.6 < abs(u) < 10 else [])
            if near_ or S.kind == 'cart' and abs(u) <= 5.6: kind = 'straight'; far = t
            elif not clash and (S.gate is None or abs(u - S.gate) > 6):
                kind = 'own way'; far = t; S.extra.append(u); g = group('bank%d' % (1 + k % 2), S.n)
                with S.frame():
                    X, Z = W(u, 3.2); a_ = math.atan2(ox, oz); out_of_the_way(X, Z, ox, oz, -4.2, 3.4, 1.7)
                    ramp(u, 4.8, H['path'], u, .6, H['bank'], 4.0, 'wood', PLANK, g=g); rails(u, 4.8, H['path'], .6, H['bank'], 4.0, g); slab(u - 2, -.6, u + 2, .62, H['bank'] + .03, H['bank'] - .06, 'wood', PLANK, DETAIL, g=g); take(u, 3.4, 2.6, 3.4); way((u, 6.2, H['path']), (u, 0, H['bank']))
            else: kind = 'beside'
        spots.append((x, z, ox, oz, deep)); reach.append(far); small_.append(kind); print('small', len(spots) - 1, (ln, m), kind, NAMES[wall[0].n] if wall else '-', round(wall[1], 1) if wall else '', 'deep', round(deep, 1), 'end', round(end, 1), 'foot', round(foot, 1), 'head', round(head, 1), 'gone', len(gone_), [q for q in gone_ if q[0] != TUFT][:6])
    print('small landings:', len(small_), {q: small_.count(q) for q in set(small_)}, 'nearest two', round(min(math.dist(a[:2], b[:2]) for i, a in enumerate(spots) for b in spots[:i]), 1))
# ---- from every landing the stone stairs, the lamps at their top and what rises behind them stay in sight: trees that stand before them go
aside_ = 0
for (X, _, Z, w), far_ in zip(landings, reach):
    for i in reversed(range(len(shapes))):
        if shapes[i][0] in (PALM, TREE):
            x, _, z = shapes[i][5]; far = (x - X) * math.sin(w) + (z - Z) * math.cos(w); aside = abs((x - X) * math.cos(w) - (z - Z) * math.sin(w))
            if 0 < far < 62 and aside < 2.4 + far * .07:
                del shapes[i]
                for k in KNOWN: k[5] -= k[5] > i
        elif shapes[i][0] in (BOX, POST, PRISM) and not shapes[i][1] & (GROUND | HIDDEN) and 7.9 < shapes[i][5][1] < 10.4 and max(shapes[i][6][0], shapes[i][6][2]) < 1.5:      # nothing stands on the crossing of the road
            x, _, z = shapes[i][5]; far = (x - X) * math.sin(w) + (z - Z) * math.cos(w); aside = abs((x - X) * math.cos(w) - (z - Z) * math.sin(w))
            if far_ - 13 < far - 12.6 < far_ - .8 and aside < 1.9:
                aside_ += 1; print('off the crossing', shapes[i][0], shapes[i][2], [round(c, 1) for c in shapes[i][5]], [round(c, 1) for c in shapes[i][6]]); del shapes[i]
                for k in KNOWN: k[5] -= k[5] > i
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
# (not in the map of today: the same 48: the places for their things)
if '48' in sys.argv[2:]:
    # ---- twice as many places for things to lie, for forty-eight people: up to two more on each floor of a house, in the yards beside crates
    # and walls (never in the open), one beside the path of every landing that has nothing near it. The old ones keep their numbers
    L_ = random.Random(4802); soft_ = {}; first_ = len(loot)
    for t, fl, la, g, col, c, h, yaw, p in shapes:                          # what is drawn and stops nobody: nothing lies inside of it
        if t in (BOX, POST) and not fl & (SOLID | GROUND | HIDDEN) and h[1] > .03:
            r = math.hypot(h[0], h[2]) if t == BOX else h[0]
            for X in range(int((c[0] - r + 210) // 5), int((c[0] + r + 210) // 5) + 1):
                for Z in range(int((c[2] - r + 210) // 5), int((c[2] + r + 210) // 5) + 1): soft_.setdefault((X, Z), []).append((c, (h if t == BOX else (h[0], h[1], h[0])), axes(yaw, p)))
    def lies(x, z, y):
        """the height of a flat free place of 0.4 m round this point at about y, or None"""
        out = None
        for a, b in ((0, 0), (.4, 0), (-.4, 0), (0, .4), (0, -.4), (.28, .28), (-.28, .28), (.28, -.28), (-.28, -.28)):
            col = column(x + a, z + b); st = [t for q, t in col if abs(t - y) < .3]
            if not st: return None
            t = max(st)
            if any(q < t + 1.5 and tp > t + .08 for q, tp in col) or out is not None and abs(out - t) > .12: return None
            out = t if out is None else out
        for c, h, A in soft_.get((int((x + 210) // 5), int((z + 210) // 5)), ()):
            d = (x - c[0], out + .2 - c[1], z - c[2])
            if all(abs(sum(d[j] * A[i][j] for j in range(3))) < h[i] + (.18 if i != 1 else .15) for i in range(3)): return None
        return out
    def behind(x, z, y):
        """does something as high as a crate stand within 1.3 m?"""
        return any(q < y + .5 and tp > y + .85 for i in range(8) for q, tp in column(x + 1.15 * math.cos(i * .785), z + 1.15 * math.sin(i * .785)))
    def far_from_all(x, y, z): return min(math.dist((x, y * 3, z), (l[0], l[1] * 3, l[2])) for l in loot)
    def walked(x, y, z): return any(abs(x - q[0]) < 5.5 and abs(z - q[2]) < 5.5 and abs(y - q[1]) < .5 and walk(q[0], q[1], q[2], x, z, .3) is not None for q in nodes)
    def lay(points, many, apart_, worth, want=None):
        """the points farthest from all others, one after the other"""
        row = [(x, y, z) for x, z, y0 in points for y in [lies(x, z, y0)] if y is not None and (want is None or want(x, z, y))]; got = 0
        while row and got < many:
            row = [p for p in row if far_from_all(*p) > apart_]
            if not row: break
            p = max(row, key=lambda q: far_from_all(*q)); row.remove(p)
            if walked(*p): loot.append((p[0], p[1], p[2], worth)); got += 1
        return got
    sum_ = [0, 0, 0, 0]
    for X, y, Z, w, d, k, floors, yaw in houses:
        with world(X, Z, yaw):
            for f in range(floors):
                row = [(*W(-w / 2 + .85 + i * .45, -d / 2 + .85 + j * .45), y + f * 3.05) for i in range(int((w - 1.7) / .45) + 1) for j in range(int((d - 1.7) / .45) + 1) if not (abs(-w / 2 + .85 + i * .45 + w / 4) < 1.0 and j * .45 > d - 3.2)]      # (never in the door)
                sum_[f] += lay(row, 2 if w > 5.5 and f == 0 else 1, 1.7, 1 if f == 0 else 2)
    for n in range(9):
        q = floor_of(n, 1.4)
        with place(n): row = [(*W(-40 + i * 1.3, -40 + j * 1.3), 2.0) for i in range(62) for j in range(62) if inside(q, *W(-40 + i * 1.3, -40 + j * 1.3))]
        sum_[2] += lay(row, 7, 6.5, 1, lambda x, z, y: behind(x, z, y))
    for x, z, ox, oz, deep in spots:                                        # (beside the path of every landing that has nothing near it)
        with world(x, z, math.atan2(ox, oz)): row = [(*W(s * u, -v * .7), 4.8) for s in (-1, 1) for u in (1.7, 2.6, 3.6, 4.6) for v in range(3, int(deep / .7))]; X, Z = W(0, -4)
        if min(math.dist((X, Z), (l[0], l[2])) for l in loot) > 9: sum_[3] += lay(row, 1, 2.0, 1)
    print('places for things', first_, 'and new: houses', sum_[0], 'upstairs', sum_[1], 'yards', sum_[2], 'landings', sum_[3])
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
PROPS = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'props'); os.makedirs(PROPS, exist_ok=True)
open(os.path.join(PROPS, 'places.json'), 'w').write('[\n' + ',\n'.join(json.dumps(k) for k in KNOWN) + '\n]\n')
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
SHADE = (.52, .58, .65)                                                   # what is left of the light in a shadow (the sun's part of it is gone)
def roofs():
    """the pitched roofs as pieces of one height each, for their shadows"""
    out = []
    for s in shapes:
        if s[0] == BOX and s[1] & SOLID and not s[1] & (HIDDEN | GROUND) and abs(s[8]) > .05 and s[5][1] < 26:
            c, h, yaw, p = s[5], s[6], s[7], s[8]
            for i in range(6):
                e = (i + .5) / 6 * 2 - 1; t = (*s[:5], (c[0] + e * h[0] * math.cos(yaw) * math.cos(p), c[1] + e * h[0] * math.sin(p), c[2] - e * h[0] * math.sin(yaw) * math.cos(p)), (h[0] / 6, h[1], h[2]), yaw, p); out.append((t[5][1], top_of(t)))
    return out
A = np.asarray(paint_ground(BED, BED)).astype(float)
gm = heights([(t, p) for t, p, c in tops]); hm = np.maximum(gm, heights([(s[5][1] + s[6][1], top_of(s)) for s in shapes if s[0] == BOX and s[1] & SOLID and not s[1] & HIDDEN and s[5][1] + s[6][1] < 26]))
shade = np.clip(1 - .11 * np.clip(blur(hm, 3.2) - gm, 0, 5) - .05 * np.clip(blur(hm, 9) - gm, 0, 5), .42, 1)
# the low sun stands in the north-west: what is higher throws its shadow over the ground, softer the farther it falls
SUN = (-.788, -.616, .90); shadow = np.zeros((S, S)); hs = np.maximum(hm, heights([(t + .01, p) for t, p in roofs()] + [(s[5][1] + s[6][1], [(s[5][0] + s[6][0] * math.cos(i * .785), s[5][2] + s[6][0] * math.sin(i * .785)) for i in range(8)]) for s in shapes if s[0] == POST and s[6][0] > .3 and abs(s[8]) < .1]))
for k in range(1, 68):
    d = k * .36; sx, sz = d * SUN[0] * PX, d * SUN[1] * PX; far = np.roll(np.roll(hs, -int(round(sx)), 1), -int(round(sz)), 0)
    shadow = np.maximum(shadow, np.clip((far - gm - .15 - d * SUN[2]) / (.3 + .05 * d), 0, 1))
for s in shapes:                                                        # the crowns: a round soft shadow each
    if s[0] in (TREE, PALM):
        hc = s[6][1] * (.72 if s[0] == TREE else .95); r = s[6][0] * (.86 if s[0] == TREE else .62); X, Z = s[5][0], s[5][2]; gy = gm[min(S - 1, max(0, int((Z + 200) * PX))), min(S - 1, max(0, int((X + 200) * PX)))]; d = (s[5][1] + hc - gy) / SUN[2]; X, Z = (X - d * SUN[0] + 200) * PX, (Z - d * SUN[1] + 200) * PX; R_ = r * PX * 1.25; x0, x1, z0, z1 = int(max(0, X - R_ - 2)), int(min(S, X + R_ + 3)), int(max(0, Z - R_ - 2)), int(min(S, Z + R_ + 3))
        if x1 > x0 and z1 > z0: yy_, xx_ = np.mgrid[z0:z1, x0:x1]; q = np.hypot(xx_ - X, yy_ - Z) / R_; shadow[z0:z1, x0:x1] = np.maximum(shadow[z0:z1, x0:x1], np.clip((1 - q) * 2.4, 0, .82))
shadow = blur(shadow, .55).clip(0, 1)[..., None]
n1, n2, n3 = noise(S, 160, 1), noise(S, 44, 2), noise(S, 330, 3)
zz_, xx_ = np.mgrid[0:S, 0:S] / PX - 200; shore = np.maximum(np.abs(xx_), np.abs(zz_)) > 158
bank = np.clip((gm - 2.1) / 2.3 + (n2 * .5 + n1 * .3 + n3 * .2 - .5) * 2.8, 0, 1) * shore * (np.abs(A - np.array(MUD)).sum(2) < 24)      # the river's bank: mud at the water, grass above, the one in tongues into the other
A = A + (np.array([103, 120, 73]) + (n3[..., None] - .5) * 30 - A) * blur(bank, .5).clip(0, 1)[..., None]
mix = np.clip((n2 * .6 + n1 * .4 - .5) * 3.0, 0, 1)[..., None]; A = A * (1 - mix * .35) + np.array([106, 98, 72]) * mix * .35
# water stands in the small hollows of all that is level, most in the lanes and on the road; round it the ground is damp. The picture's fourth number says how wet
gz_, gx_ = np.gradient(gm); level = blur(((np.hypot(gx_, gz_) * PX < .06) & ((np.abs(gm - 2) < .1) | (np.abs(gm - 8) < .1) | ((gm > 4.6) & (gm < 5.0)))).astype(float), .8); lanes_ = blur(heights([(1, p) for t, p, c, al in strokes if 200 < sum(c) < 560 and al > 150]).clip(0, 1), 1.2)
hollow = noise(S, 96, 7) * .42 + noise(S, 210, 8) * .30 + noise(S, 38, 9) * .28; line = np.percentile(hollow, 94.5); over = hollow - line + .035 * lanes_
wet = np.clip(over * 13 + .5, 0, 1) * np.clip(level * 3 - 2, 0, 1); wet = np.maximum(wet, np.clip((3.9 - gm) * .5, 0, .40) * (gm > .3) * (gm < 3.9) * shore); damp = np.clip(blur(np.clip(over * 7 + .75, 0, 1), 2.2) * 1.5, 0, 1) * np.clip(level * 3 - 2, 0, 1)
A = A * (1 - .34 * damp[..., None])
A = A * (.86 + .28 * n3[..., None]) * shade[..., None] * (1 - shadow * (1 - np.array(SHADE)))
glow = np.zeros((S, S))                                                 # the lamps' light on the ground
for x, z, y, far, power in pools:
    X, Z, r = (x + 200) * PX, (z + 200) * PX, far * PX; x0, x1, z0, z1 = max(0, int(X - r)), min(S, int(X + r) + 2), max(0, int(Z - r)), min(S, int(Z + r) + 2)
    if x1 > x0 and z1 > z0: yy_, xx_ = np.mgrid[z0:z1, x0:x1]; q = np.clip(1 - np.hypot(xx_ - X, yy_ - Z) / r, 0, 1); glow[z0:z1, x0:x1] += power * q * q * (3 - 2 * q) * (gm[z0:z1, x0:x1] < y)
roofed = blur((hm - gm > 1.9).astype(float), .8).clip(0, 1)[..., None]; glow = ((1 - np.exp(-1.15 * glow)) * .74)[..., None]      # (by daylight a lamp under the open sky shows little on the ground, one under a roof more)
glow = glow.clip(0, .7) * roofed + glow.clip(0, .35) * (1 - roofed); A = A * (1 + glow * (np.array([.92, .52, .10]) * roofed + np.array([.55, .34, .10]) * (1 - roofed))) + glow * (np.array([40, 20, 2]) * roofed + np.array([16, 9, 2]) * (1 - roofed))
Image.fromarray(np.dstack([np.clip(A, 0, 255), wet * 255]).astype('uint8'), 'RGBA').save(os.path.join(OUT, 'bay_ground.png'), optimize=True)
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
c = .46 * noise(T, 4, 131) + .27 * noise(T, 9, 132) + .16 * noise(T, 21, 133) + .11 * noise(T, 47, 134); lay((c - np.percentile(c, 2)) / (np.percentile(c, 98) - np.percentile(c, 2)))      # the clouds of the sky
st, on = xx // 32, xx % 32; tone = np.random.default_rng(8).random((8, 4)); joint = (yy + st * 53 + (st % 3) * 17) % 86; q = tone[st, ((yy + st * 53 + (st % 3) * 17) // 86) % 3]
lay(np.select([on < 2, on < 9, on < 12], [.40, .50, 1.0], .84 - .13 * np.clip(on - 24, 0, 8) / 8) * (.90 + .16 * q) + .09 * n_(60, 26) - .04 - .22 * (joint < 2) * (on >= 2))      # stone stairs, eight in 2.2 m, upward to the right: a dark riser, its light edge, the tread
r = yy * 5 // 256; q = (xx + (r % 2) * 64 + (r % 5) * 11) % 256; py, qx = (yy * 5 / 256 - r) * 2 - 1, (q % 128) / 64 - 1; tone = np.random.default_rng(12).random((5, 2))[r, q // 128]
h = np.sqrt(np.clip(1 - np.abs(qx) ** 7, 0, 1) * np.clip(1 - np.abs(py) ** 3.2, 0, 1)); lay(.24 + .50 * h + .14 * h * py + .12 * (tone - .5) + .10 * n_(120, 27) + .04 * n_(30, 28) - .10 * (np.abs(qx - .8) < .03) * h)      # full sacks in courses of a quarter metre: round, dark in the seams, tied at one end
open(os.path.join(OUT, 'bay_detail.bytes'), 'wb').write(b''.join(a.tobytes() for a in layers))
print('shapes', len(shapes), 'solid', len(SOL), 'groups', len(groups), 'houses', len(houses), 'loot', len(good), 'of', len(loot), 'ways', len(nodes), len(edges), 'cut off', len(lost), 'bytes', len(out),
      'landings in the ways', sum(any(math.hypot(l[0] - q[0], l[2] - q[2]) < 1.5 for q in nodes) for l in landings))
