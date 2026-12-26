"""MONSOON BAY: the twelve large things that give each place its face, built and baked by script.
python3 heroes.py <work folder> <all | name ...> [fast] [look]"""
import math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit
from kit import *

P, B, W, T_, S = 'plaster', 'brick', 'wood', 'tin', 'steel'


def ladder(t, x, y, z0, z1, w=.42, step=.42, tint=SLATE, lod='n', rz=0, lean=0):
    with t.at(x, y, z0, rz, lean):
        for s in (-1, 1): t.box((s * w / 2, 0, 0), (.05, .05, z1 - z0), S, tint, 'rail', lod, 'd')
        for i in range(int((z1 - z0) / step)): t.box((0, 0, .3 + i * step), (w, .035, .035), S, tint, 'rung', lod, 'lr')


def rail(t, pts, h=1.0, tint=SLATE, lod='n', key='hand', posts=True):
    """a railing over a line of points"""
    for a, b in zip(pts, pts[1:]):
        L = math.dist(a, b); an = math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))
        with t.at(a[0], a[1], a[2], an):
            for z in (h, h * .52): t.box((L / 2, 0, z), (L, .05, .05), S, tint, key + 'bar', lod, 'lr')
            if posts:
                for i in range(int(L / 1.4) + 1): t.box((min(L, i * L / max(1, int(L / 1.4))), 0, 0), (.05, .05, h), S, tint, key + 'post', lod, 'd')


def bar(t, a, b, w, skin, tint, key, lod='nf', d=None):
    """a straight iron from a to b, four sides"""
    a, b = Vector(a), Vector(b); L = (b - a).length; r = along(b - a); t.M.append(t.M[-1] @ Matrix.Translation(a) @ r)
    t.box((0, 0, 0), (w, d or w, L), skin, tint, key, lod, 'ud'); t.M.pop()


def frame(t, x, y, z, w, h, tint, glass='glass', k='win', b=.09, bars=(1, 1), lod='n', gt=OLD, deep=.05):
    """a window that looks to -y: glass, its frame, its bars"""
    t.rect4((x - w / 2, y, z), (x + w / 2, y, z), (x + w / 2, y, z + h), (x - w / 2, y, z + h), glass, gt, k + 'g', lod)
    for s in (-1, 1): t.box((x + s * (w / 2 + b / 2 - .01), y - deep / 2, z - b), (b, deep, h + 2 * b), W if glass == 'glass' else P, tint, k + 'v', lod, 'bud'); t.box((x, y - deep * .7, z - b if s < 0 else z + h), (w + 2 * b + (.12 if s < 0 else 0), deep * 1.4, b), W, tint, k + 'h', lod, 'b')
    for i in range(1, bars[0] + 1): t.box((x - w / 2 + w * i / (bars[0] + 1), y - .012, z), (.045, .03, h), W, tint, k + 'i', lod, 'bud')
    for i in range(1, bars[1] + 1): t.box((x, y - .012, z + h * i / (bars[1] + 1) - .02), (w, .03, .045), W, tint, k + 'j', lod, 'blr')


def cinema():
    """the front of a picture house: steps, a fin with its name, the painted board. It stands before a house 13 m wide with a door at x -3.25"""
    t = Thing('cinema', (1024, 1024), foot=.45, streak=.65, moss=.5, boxes=[(-6.45, 4.4, .45, .9, 8.8, .9), (6.45, 4.4, .45, .9, 8.8, .9), (0, 1.5, .5, 3.0, 3.0, 1.0)]); z = 5.75
    for i, (w, h) in enumerate(((13.4, 8.4), (9.4, 10.2), (5.4, 12.0))):
        t.box((0, -.25, z), (w, .5, h - z), P, OLD, 'plate%d' % i, 'nf', 'd', share=False, proj=True, q=.75); t.box((0, -.27, h - .12), (w + .22, .74, .2), P, WHITE, 'cope%d' % i, 'nf', 'd', q=.7); t.box((0, -.53, h - .52), (w - .3, .1, .12), P, JADE, 'line%d' % i, 'n', 'b', q=.7); z = h
    for s in (-1, 1):
        t.box((s * 6.45, -.42, 0), (.9, .84, 8.8), P, OLD, 'pylon', 'nf', 'd', proj=True, q=.85); t.box((s * 6.45, -.42, 0), (1.0, .94, 1.1), 'stone', JADE, 'foot', 'n', 'bd'); t.box((s * 6.45, -.42, 8.8), (1.06, 1.0, .22), P, WHITE, 'cap', 'nf', 'd'); t.lathe([(.36, 0), (.30, .34), (.02, .5)], 8, P, GOLD, 'knob', 'n', c=(s * 6.45, -.42, 9.02))
        for i in range(3): t.box((s * 6.45, -.42, 2.6 + i * 1.9), (.98, .92, .13), P, JADE, 'belt', 'n', 'bd')
        for i in range(3): t.box((s * (4.75 + i * .44), -.55, 5.95), (.2, .12, 1.8), P, JADE, 'rib', 'n', 'bd')
        t.box((s * 5.35, -.05, .82), (1.24, .1, 1.76), W, DARK, 'case', 'n', 'd'); x = s * 5.35; t.rect4((x - .53, -.108, .92), (x + .53, -.108, .92), (x + .53, -.108, 2.48), (x - .53, -.108, 2.48), 'poster_a' if s < 0 else 'poster_b', OLD, 'poster%d' % s, 'n', q=1.6)
    r = [(-5.5, 0), (-5.5, -1.5), (-5.32, -1.86), (-4.9, -2.05), (4.9, -2.05), (5.32, -1.86), (5.5, -1.5), (5.5, 0)]
    t.prism(r, 3.02, 3.62, P, JADE, 'concrete', OLD, 'canopy', 'nf', True, .8, [r[0], (-5.5, -1.7), (-5.0, -2.05), (5.0, -2.05), (5.5, -1.7), r[-1]]); r2 = [(x * 1.012, y * 1.03) for x, y in r]
    for z in (3.08, 3.5): t.prism(r2, z, z + .09, P, GOLD if z > 3.2 else WHITE, None, None, 'trim', 'n', q=.7)
    for i in range(15): t.box((-4.76 + i * .68, -2.13, 3.27), (.13, .1, .13), P, 0xFFE9B0, 'bulb', 'n', 'b')
    for x in (-3.4, 3.4): bar(t, (x, -1.75, 3.6), (x, -.1, 5.6), .06, S, SLATE, 'stay', 'n')
    y, a, b, lo, hi = -.98, -4.3, 4.3, 5.95, 10.25; t.rect4((a, y, lo), (b, y, lo), (b, y, hi), (a, y, hi), 'cinema_board', OLD, 'board', 'nf', q=1.9); t.rect4((b, y + .1, lo), (a, y + .1, lo), (a, y + .1, hi), (b, y + .1, hi), W, WOOD, 'boardback', 'nf', 1, q=.45)
    for z in (lo - .13, hi): t.box((0, y + .02, z), (b - a + .36, .2, .13), W, DARK, 'fh', 'nf', '', 1, q=.7)
    for x in (a - .09, b + .09): t.box((x, y + .02, lo), (.18, .2, hi - lo), W, DARK, 'fv', 'nf', 'ud', q=.7)
    for x in (-3.6, 0, 3.6):
        for z in (6.4, 9.6 if abs(x) < 1 else 8.0): t.round((x, -.45, z), (x, y + .1, z), .05, .05, 5, W, WOOD, 'strut', 'n')
    t.box((0, -.95, 10.42), (1.0, .9, 5.1), P, RED, 'finx', 'f', 'dfb'); f = [(-.5, -1.4), (.5, -1.4), (.5, -.5), (-.5, -.5)]
    for i in range(4): p, q = f[i], f[(i + 1) % 4]; t.rect4((*p, 10.42), (*q, 10.42), (*q, 15.5), (*p, 15.5), 'fin', RED, 'fin' if i % 2 == 0 else 'fins', 'nf' if i % 2 == 0 else 'n', q=1.15)
    for x, y in f: t.box((x, y, 10.3), (.12, .12, 5.35), P, GOLD, 'neon', 'n', 'd', q=.6)
    t.box((0, -.95, 15.5), (1.16, 1.06, .16), P, OLD, 'fincap', 'nf', 'd'); t.box((0, -.95, 10.24), (1.16, 1.06, .18), P, OLD, 'finfoot', 'nf', ''); t.round((0, -.95, 15.66), (0, -.95, 17.0), .05, .02, 5, S, SLATE, 'rod', 'n')
    o = [(-1.5, 0), (-1.5, -.6), (-1.05, -1.0), (1.05, -1.0), (1.5, -.6), (1.5, 0)]; t.prism(o, 0, 2.98, P, OLD, None, None, 'booth', 'nf', proj=True); t.prism([(x * 1.05, y * 1.06) for x, y in o], 0, .95, 'stone', JADE, None, None, 'boothfoot', 'n'); t.box((0, -1.12, .98), (2.0, .4, .08), W, WOOD, 'shelf', 'n', 'b')
    for x in (-.52, .52): frame(t, x, -1.01, 1.2, .72, 1.0, JADE, 'dark', 'ticket', .08, (4, 0))
    return t


def chimney():
    """the kiln's chimney, 21.6 m: a square foot with four fire doors, a round shaft with iron bands"""
    t = Thing('chimney', (1024, 1024), foot=.9, streak=.35, moss=.5, reach=1.2, soot=(15.5, 21.5)); t.box((0, 0, 0), (4.6, 4.6, 2.7), B, OLD, 'foot', 'nf', 'du', q=2.1, proj=True)
    for i in range(4):
        with t.at(rz=90 * i):
            t.box((0, -2.33, 2.32), (4.78, .2, .2), B, OLD, 'ledge', 'n', 'bd', q=1.2); t.box((0, -2.33, 0), (4.78, .2, .3), 'concrete', OLD, 'sole', 'n', 'bd', q=1.0); t.rect4((-2.3, -2.3, 2.7), (2.3, -2.3, 2.7), (1.86, -1.86, 3.35), (-1.86, -1.86, 3.35), B, OLD, 'slope', 'nf', q=1.2)
            a = [(-.62, .3), (.62, .3), (.62, 1.25)] + [(.62 * math.cos(math.radians(x)), 1.25 + .5 * math.sin(math.radians(x))) for x in (30, 60, 90, 120, 150)] + [(-.62, 1.25)]; t.poly([(x, -2.315, z) for x, z in a], 'dark', DARK, 'mouth', 'n', 1.3); u = [(-.62, .3)] + a[3:][::-1][0:1] + a[::-1][1:0:-1][-1:]
            for s in (-1, 1): t.box((s * .74, -2.36, .3), (.24, .16, 1.0), B, OLD, 'jamb', 'n', 'bd', q=1.3)
            for k in range(6): an = 15 + 30 * k; x, z = .74 * math.cos(math.radians(an)), 1.28 + .60 * math.sin(math.radians(an)); m = t.M[-1]; t.M.append(m @ Matrix.Translation((x, -2.36, z)) @ Matrix.Rotation(math.radians(90 - an), 4, 'Y')); t.box((0, 0, -.13), (.38, .17, .27), B, OLD, 'arch', 'n', 'bd', q=1.3); t.M.pop()
            if i == 0: t.box((0, -2.32, .3), (1.2, .06, .92), 'rust', OLD, 'door', 'n', 'bd', q=1.3); t.box((0, -2.36, .62), (1.2, .04, .07), S, DARK, 'doorbar', 'n', 'b')
    t.poly([(-1.86, -1.86, 3.35), (1.86, -1.86, 3.35), (1.86, 1.86, 3.35), (-1.86, 1.86, 3.35)], B, OLD, 'lid', 'nf', .6); t.lathe([(1.93, 3.0), (1.75, 7.6), (1.56, 12.2), (1.36, 17.0)], 14, B, OLD, 'shaft', nf=8, q=1.25); t.lathe([(1.38, 17.0), (1.31, 18.7)], 14, P, OLD, 'band', nf=8, q=1.1); t.lathe([(1.29, 18.7), (1.2, 20.5)], 14, B, OLD, 'neck', nf=8, q=1.1); t.lathe([(1.2, 20.5), (1.5, 20.85), (1.5, 21.35), (1.34, 21.6), (.95, 21.6), (.9, 20.9)], 14, B, OLD, 'crown', nf=8, q=1.1)
    t.poly([(.92 * math.cos(-i * math.pi / 4), .92 * math.sin(-i * math.pi / 4), 20.95) for i in range(8)][::-1], 'dark', DARK, 'hole', 'nf', .4)
    for z, r in ((4.6, 1.885), (7.6, 1.76), (10.2, 1.65), (12.9, 1.54), (15.5, 1.43)): t.lathe([(r + .012, z), (r + .055, z + .03), (r + .05, z + .13), (r + .008, z + .16)], 14, 'rust', OLD, 'hoop', 'n', q=.9)
    with t.at(rz=35):
        for i in range(43): z = 3.5 + i * .4; r = 1.93 - (z - 3) * .0408; t.box((0, -r - .1, z), (.4, .04, .04), S, SLATE, 'rung', 'n', 'b'); [t.box((s * .2, -r - .03, z), (.035, .16, .035), S, SLATE, 'pin', 'n', 'bd') for s in (-1, 1)] if i % 2 == 0 else None
    t.round((0, 1.3, 21.3), (0, 1.3, 23.0), .035, .015, 4, S, SLATE, 'spike', 'n'); return t


def tank():
    """the water tank on its legs, 13.6 m, a gauge and one word on its front (it stands in two places, so it names neither)"""
    t = Thing('tank', (1024, 512), foot=.6, streak=.9, moss=.45, reach=1.6); L = 2.16
    for i, (x, y) in enumerate(((-L, -L), (L, -L), (L, L), (-L, L))):
        t.box((x, y, .0), (.62, .62, .42), 'concrete', OLD, 'block', 'nf', 'd', q=.9); t.box((x, y, .42), (.36, .36, 8.1), S, JADE, 'leg', 'nf', 'ud', q=.75); t.box((x, y, .42), (.5, .5, .05), S, JADE, 'plate', 'n', 'd'); t.box((x, y, 7.9), (.62, .62, .2), S, JADE, 'head', 'n', '')
    for i in range(4):
        with t.at(rz=90 * i):
            for z in (3.0, 5.7): t.box((0, -L, z), (2 * L, .16, .2), S, JADE, 'tie', 'nf', 'lr', q=.6)
            for z0, z1 in ((.6, 3.0), (3.2, 5.7), (5.9, 8.1)):
                for s in (-1, 1): bar(t, (-s * L, -L - .03 * s, z0), (s * L, -L - .03 * s, z1), .07, S, JADE, 'brace', 'nf', .05)
            t.box((0, -L, 8.2), (5.5, .3, .3), S, JADE, 'girder', 'n', 'bd', q=.6)
    t.box((0, 0, 8.5), (5.9, 5.9, .26), S, SLATE, 'deck', 'nf', '', q=.55); e = 2.9; rail(t, [(-e, -e, 8.76), (e, -e, 8.76), (e, e, 8.76), (-e, e, 8.76), (-e, -e, 8.76)], .95, SLATE, 'n', 'deckrail')
    t.lathe([(2.62, 8.76), (2.7, 8.86), (2.7, 10.1)], 20, S, JADE, 'drumlow', nf=10, q=.95); t.lathe([(2.7, 10.1), (2.7, 12.62)], 20, S, WHITE, 'drum', nf=10, q=.95)
    for z in (9.45, 10.1, 11.35, 12.5): t.lathe([(2.7, z - .06), (2.75, z - .04), (2.75, z + .04), (2.7, z + .06)], 20, S, JADE if z < 10.2 else OLD, 'seam', 'n', q=.8)
    for i in range(10):
        with t.at(rz=36 * i + 18): t.box((0, -2.715, 8.9), (.09, .05, 3.65), S, OLD, 'stave', 'n', 'bdu', q=.8)
    t.lathe([(2.94, 12.55), (2.94, 12.62), (.34, 13.62), (.30, 13.62)], 20, T_, RED, 'roof', nf=10, q=.75); t.lathe([(2.7, 12.5), (2.94, 12.55)], 20, S, DARK, 'eave', 'n', q=.5); t.lathe([(.3, 13.5), (.3, 13.95), (.44, 13.97), (.02, 14.25)], 8, S, SLATE, 'vent', nf=5)
    t.round((0, 0, 0), (0, 0, 8.5), .4, .4, 10, S, JADE, 'pipe', 'nf', 5, q=.75)
    for z in (.0, 2.6, 5.6): t.lathe([(.4, z), (.56, z + .02), (.56, z + .16), (.4, z + .18)], 10, S, JADE, 'flange', 'n')
    t.pipe([(1.1, -2.6, 9.4), (1.35, -3.05, 9.3), (1.4, -3.12, 8.9), (1.4, -3.12, .9), (1.4, -3.3, .5)], .09, 6, S, SLATE, 'over', 'n', q=.6); ladder(t, -1.5, -3.08, 0, 9.9)
    with t.at(rz=0): t.box((0, -2.8, 9.0), (.5, .07, 3.4), W, DARK, 'gback', 'nf', 'b', q=.6); t.rect4((-.22, -2.845, 9.02), (.22, -2.845, 9.02), (.22, -2.845, 12.38), (-.22, -2.845, 12.38), 'gauge', OLD, 'gauge', 'nf', q=1.5)
    with t.at(rz=0): t.box((0, -3.0, 7.3), (3.6, .08, .72), W, DARK, 'nback', 'nf', '', q=.6); t.rect4((-1.75, -3.045, 7.34), (1.75, -3.045, 7.34), (1.75, -3.045, 7.98), (-1.75, -3.045, 7.98), 'water', OLD, 'name', 'nf', q=1.4)
    return t


def signal():
    """a small railway cabin on iron legs with signal lamps on its mast, 12 m"""
    t = Thing('signal', (1024, 1024), foot=.6, streak=.6, moss=.4, boxes=[(x, 3.3, z, .3, 6.6, .3) for x in (-1.2, 1.2) for z in (-1.2, 1.2)]); L = 1.2
    for x in (-L, L):
        for y in (-L, L): t.box((x, y, 0), (.6, .6, .35), 'concrete', OLD, 'block', 'nf', 'd'); t.box((x, y, .35), (.24, .24, 6.4), S, SLATE, 'leg', 'nf', 'ud', q=.8)
    for i in range(4):
        with t.at(rz=90 * i):
            for z in (2.35, 4.5): t.box((0, -L, z), (2 * L, .1, .14), S, SLATE, 'tie', 'nf', 'lr')
            for z0, z1 in ((.45, 2.35), (2.45, 4.5), (4.6, 6.6)):
                for s in (-1, 1): bar(t, (-s * L, -L - .02 * s, z0), (s * L, -L - .02 * s, z1), .06, S, SLATE, 'brace', 'nf', .04)
    t.box((0, 0, 6.6), (4.0, 4.0, .16), 'planks', WOOD, 'floor', 'nf', '', 1, q=.7)
    for x in (-1.2, 0, 1.2): t.box((x, 0, 6.42), (.14, 3.9, .18), W, WOOD, 'joist', 'n', 'u', 1)
    e = 1.95; rail(t, [(-.7, -e, 6.76), (-e, -e, 6.76), (-e, e, 6.76), (e, e, 6.76), (e, -e, 6.76), (.1, -e, 6.76)], .95, OLD, 'n')
    t.box((0, 0, 6.76), (2.7, 2.7, 2.3), 'planks', JADE, 'cabin', 'nf', 'du', share=False, proj=True, q=1.15); t.box((0, 0, 6.76), (2.76, 2.76, .9), 'planks', OLD, 'skirt', 'n', 'du', q=1.1)
    for i in range(4):
        with t.at(rz=90 * i):
            if i != 1: [frame(t, x, -1.36, 7.75, .98, .86, OLD, k='w%d' % (i % 2), bars=(1, 1), b=.07) for x in (-.6, .6)]
            else: t.box((.3, -1.37, 6.76), (.86, .06, 1.95), 'planks', RED, 'door', 'n', 'bd'); frame(t, .3, -1.41, 7.8, .5, .6, OLD, k='wd', bars=(0, 1), b=.06); t.box((-.75, -1.37, 7.3), (.7, .05, .9), W, OLD, 'chart', 'n', 'bd')
            t.box((-1.36, -1.36, 6.76), (.12, .12, 2.3), W, OLD, 'post', 'n', 'ud')
            n = Vector((0, -1, 0)); t.poly([(-1.95, -1.95, 8.98), (1.95, -1.95, 8.98), (0, 0, 10.35)], T_, RED, 'roof', 'nf', .9); t.poly([(1.95, -1.95, 8.98), (-1.95, -1.95, 8.98), (-1.3, -1.3, 9.06), (1.3, -1.3, 9.06)], W, WOOD, 'soffit', 'nf', .5); t.box((0, -1.95, 8.9), (3.9, .05, .16), W, OLD, 'fascia', 'n', 'lr')
    t.lathe([(.16, 10.2), (.12, 10.45), (.2, 10.6), (.02, 10.95)], 6, S, OLD, 'knob', 'n'); t.box((0, -1.42, 8.62), (1.9, .06, .3), W, DARK, 'nb', 'n', 'b'); t.rect4((-.92, -1.456, 8.63), (.92, -1.456, 8.63), (.92, -1.456, 8.91), (-.92, -1.456, 8.91), 'signal', OLD, 'name', 'n', q=1.6)
    t.round((1.72, -1.72, 0), (1.72, -1.72, 12.0), .13, .07, 7, S, WHITE, 'mast', 'nf', 4, q=.7); t.lathe([(.1, 12.0), (.17, 12.1), (.02, 12.5)], 6, S, SLATE, 'top', 'n', c=(1.72, -1.72, 0))
    for z, turn, lamps in ((10.95, 0, (0xE8452C, 0x5FC2A2)), (9.7, 90, (0xF0A21C,))):                 # lamps, no arms: from afar an arm looks like a flag
        with t.at(1.72, -1.72, z, turn):
            n = len(lamps); h = .5 * n + .16; t.box((0, -.2, 0), (.6, .08, h), S, DARK, 'lboard%d' % n, 'nf', q=1.1); t.box((0, -.17, -.05), (.72, .05, h + .1), S, WHITE, 'lrim%d' % n, 'nf', q=.8); t.box((0, -.09, h * .5), (.09, .16, .09), S, SLATE, 'larm', 'n', 'b')
            for i, c in enumerate(lamps):
                m = .33 + .5 * i; t.poly([(.17 * math.cos(a * math.pi / 4), -.245, m + .17 * math.sin(a * math.pi / 4)) for a in range(8)], P, c, 'lens%d%d' % (n, i), 'nf', .8); t.round((0, -.24, m), (0, -.5, m), .2, .2, 8, S, DARK, 'hood%d' % n, 'n', part=(-90, 90), q=.7)
    ladder(t, -.3, -2.02, 0, 7.7); ladder(t, 1.72, -1.96, 7.2, 11.4, .3, .5); t.box((-1.2, -1.75, 0), (.7, .5, 1.05), S, JADE, 'box', 'nf', 'd', q=.9); t.box((-1.2, -1.75, 1.05), (.8, .6, .07), S, OLD, 'boxlid', 'n', 'd')
    for i in range(4): bar(t, (-1.4 + i * .14, -1.75, .95), (-1.45 + i * .14, -1.95 - .05 * i, 1.75), .035, S, (RED, WHITE, SLATE, RED)[i], 'lever%d' % (i % 3), 'n')
    return t


def clock():
    """the clock that stopped at a quarter past four: a square tower, 13 m to its roof, 16 m with it"""
    t = Thing('clock', (1024, 1024), foot=1.0, streak=.75, moss=.55, reach=1.4); t.box((0, 0, 0), (3.4, 3.4, 9.0), P, OLD, 'shaft', 'nf', 'du', proj=True, q=.95); t.box((0, 0, 9.4), (3.4, 3.4, 3.6), P, WHITE, 'stage', 'nf', 'du', proj=True, q=.9)
    for i in range(4):
        with t.at(rz=90 * i):
            t.box((0, -1.72, 0), (3.56, .16, 1.15), 'stone', OLD, 'plinth', 'n', 'bd', q=.95); t.box((0, -1.76, 1.15), (3.66, .22, .14), P, WHITE, 'pcap', 'n', 'bd')
            for j in range(13):
                for s in (-1, 1): t.box((s * (1.7 - (.21 if j % 2 else .3)), -1.715, 1.32 + j * .58), (.42 if j % 2 else .62, .09, .5), B, OLD, 'quoin%d' % (j % 2), 'n', 'bd', q=1.1)
            a = [(-.66, .02), (.66, .02), (.66, 1.75)] + [(.66 * math.cos(math.radians(x)), 1.75 + .66 * math.sin(math.radians(x))) for x in (30, 60, 90, 120, 150)] + [(-.66, 1.75)]; t.poly([(x, -1.708, 1.3 + z) for x, z in a], 'planks', JADE if i % 2 == 0 else BOTTLE, 'door%d' % (i % 2), 'n', 1.0)
            for s in (-1, 1): t.box((s * .76, -1.73, 1.3), (.2, .12, 1.78), P, WHITE, 'jamb', 'n', 'bd')
            for k in range(6): an = 15 + 30 * k; t.M.append(t.M[-1] @ Matrix.Translation((.76 * math.cos(math.radians(an)), -1.73, 3.05 + .76 * math.sin(math.radians(an)))) @ Matrix.Rotation(math.radians(90 - an), 4, 'Y')); t.box((0, 0, -.1), (.42, .13, .2), P, WHITE, 'arch', 'n', 'bd'); t.M.pop()
            frame(t, 0, -1.71, 5.2, .5, 1.5, JADE, k='slit', bars=(1, 2)); frame(t, 0, -1.71, 7.35, .5, .9, JADE, k='slit2', bars=(1, 1))
            t.box((0, -1.78, 9.0), (3.92, .36, .16), P, WHITE, 'b1', 'nf', 'b'); t.box((0, -1.84, 9.16), (4.16, .48, .24), B, OLD, 'b2', 'nf', 'b'); t.box((0, -1.8, 13.0), (3.98, .4, .16), P, WHITE, 'b1', 'nf', 'b'); t.box((0, -1.88, 13.16), (4.24, .56, .24), B, OLD, 'b2', 'nf', 'b')
            with t.at(0, -1.7, 11.2, 0, 90): t.lathe([(1.18, .0), (1.36, .02), (1.36, .16), (1.2, .2), (1.18, .03)], 20, S, SLATE, 'ring', 'n', q=.8)
            n, r = 20, 1.24; pts = [(r * math.cos(2 * math.pi * k / n), -1.76, 11.2 + r * math.sin(2 * math.pi * k / n)) for k in range(n)]; t.poly(pts, 'clock', OLD, 'face', 'n', 1.7); pts = [(1.32 * math.cos(2 * math.pi * k / 8 + .3927), -1.75, 11.2 + 1.32 * math.sin(2 * math.pi * k / 8 + .3927)) for k in range(8)]; t.poly(pts, 'clock', OLD, 'face', 'f', 1.7)
            for s in (-1, 1): t.box((s * 1.52, -1.74, 9.4), (.34, .1, 3.6), P, JADE, 'pil', 'n', 'bdu')
            t.rect4((-2.3, -2.3, 13.4), (2.3, -2.3, 13.4), (1.15, -1.15, 14.7), (-1.15, -1.15, 14.7), 'tile', OLD, 'r1', 'nf', q=.9); t.poly([(-1.15, -1.15, 14.7), (1.15, -1.15, 14.7), (0, 0, 16.35)], 'tile', OLD, 'r2', 'nf', .9); t.poly([(2.3, -2.3, 13.4), (-2.3, -2.3, 13.4), (-1.7, -1.7, 13.42), (1.7, -1.7, 13.42)], W, DARK, 'rlow', 'nf', .4)
            with t.at(0, -1.75, 13.75): t.box((0, 0, 0), (.9, .8, .62), P, WHITE, 'dorm', 'n', 'bdu'); t.poly([(-.45, -.4, .62), (.45, -.4, .62), (0, -.4, 1.05)], P, WHITE, 'dgab', 'n'); [t.box((0, -.42, .1 + k * .16), (.66, .05, .07), W, JADE, 'louv', 'n', 'b') for k in range(3)]; t.rect4((-.55, .75, .56), (-.55, -.5, .56), (0, -.5, 1.1), (0, .75, 1.1), 'tile', OLD, 'dr', 'n', 1); t.rect4((.55, -.5, .56), (.55, .75, .56), (0, .75, 1.1), (0, -.5, 1.1), 'tile', OLD, 'dr', 'n', 1); [t.rect4((s * .55, y1, .52), (s * .55, y0, .52), (0, y0, 1.06), (0, y1, 1.06), W, OLD, 'drund', 'n', 1) for s, y0, y1 in ((-1, .75, -.5), (1, -.5, .75))]
    t.box((1.42, -1.83, 1.3), (.42, .06, 3.3), W, DARK, 'gback', 'n', 'b'); t.rect4((1.22, -1.866, 1.32), (1.62, -1.866, 1.32), (1.62, -1.866, 4.58), (1.22, -1.866, 4.58), 'gauge', OLD, 'gauge', 'n', q=1.4)
    t.round((0, 0, 16.2), (0, 0, 17.7), .05, .03, 5, S, SLATE, 'vane', 'nf', 3); t.poly([(-.62, 0, 17.25), (-.36, 0, 17.42), (.1, 0, 17.5), (.42, 0, 17.4), (.66, 0, 17.56), (.6, 0, 17.32), (.68, 0, 17.1), (.42, 0, 17.22), (.05, 0, 17.08), (-.36, 0, 17.12)], S, GOLD, 'fish', 'nf', 1.0, True); return t


HEROES = dict(cinema=(cinema, (-26, 1.7, 7.5)), chimney=(chimney, (-24, 1.6, 6)), tank=(tank, (-24, 2.6, 7)), signal=(signal, (-24, 7.6, 6)), clock=(clock, (-24, 1.8, 6)))
if __name__ == '__main__':
    from heroes2 import MORE
    a = sys.argv[1:]; kit.WORK[0] = a[0]; every = {**HEROES, **MORE}; names = [n for n in a[1:] if n in every] or (list(every) if 'all' in a else []); out = os.path.join(a[0], 'things')
    for n in names:
        make, close = every[n]
        if 'only' not in a: make().bake('fast' in a).save(out)
        if 'look' in a or 'only' in a: look(out, n, os.path.join(a[0], 'look_' + n), close=close)
