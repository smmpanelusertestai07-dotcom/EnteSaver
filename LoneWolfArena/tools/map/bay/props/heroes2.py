"""MONSOON BAY: the second half of the twelve large things (see heroes.py)."""
import math, random
from kit import *
from heroes import P, B, W, T_, S, bar, frame, ladder, rail
from bay import PIPES, LENGTH, LIFT


def bus():
    """an old bus without its wheels on blocks and bricks, a shelter from the rain: 9.2 x 2.5 x 3.3 m"""
    t = Thing('bus', (1024, 1024), foot=.8, streak=.8, moss=.6, reach=1.0, boxes=[(0, 1.6, 0, 9.0, 2.7, 2.5)]); x0, x1, h = -4.5, 4.35, 2.62; low, belt = .5, 1.42
    for s in (-1, 1):
        y = 1.25 * s; o = [(x0, low), (x1, low), (4.5, 1.3), (4.16, h), (x0, h)]; pts = [(x, y, z) for x, z in o]; t.poly(pts if s < 0 else pts[::-1], S, RED, 'side%d' % s, 'nf', 1.15, proj=True)
        with t.at(rz=0 if s < 0 else 180):
            f = 1 if s < 0 else -1; q = lambda x: x * f
            def panel(a, b, z, hh, d, skin, tint, key, lod='n'): t.box((q((a + b) / 2), -1.25 - d / 2 + .01, z), (abs(b - a), d, hh), skin, tint, key, lod, 'b')
            panel(x0, 4.34, 1.30, .12, .03, S, OLD, 'stripe'); panel(x0, 4.3, .92, .05, .02, S, GOLD, 'thin'); panel(x0, 4.32, low - .02, .1, .05, S, SLATE, 'sill')
            for i in range(7):
                a = -4.2 + i * 1.03
                if s < 0 and i == 6: continue
                if i in ((2,) if s < 0 else (4, 5)): [t.box((q(a + .43), -1.27, belt + .05 + k * .3), (.98, .05, .26), W, WOOD, 'patch%d' % (k % 2), 'n', 'b', 1) for k in range(3)]
                else: frame(t, q(a + .43), -1.262, belt + .06, .8, .82, OLD, k='bw', b=.055, bars=(1, 0) if i % 3 else (0, 1), deep=.03)
            for a in (-3.1, 2.75): pts = [(q(a + .56 * math.cos(math.radians(k * 30))) * 1.0, -1.268, .5 + .56 * math.sin(math.radians(k * 30))) for k in range(7)]; t.poly(pts if f > 0 else pts[::-1], 'dark', DARK, 'arch', 'n', .8); t.box((q(a), -1.1, 0), (.62, .5, .24), W, WOOD, 'block', 'n', 'd'); t.box((q(a + .06), -1.12, .24), (.44, .42, .24), B, OLD, 'bricks', 'n', 'd')
            if s < 0: t.rect4((2.03, -1.266, .52), (2.85, -1.266, .52), (2.85, -1.266, 2.4), (2.03, -1.266, 2.4), 'dark', DARK, 'door', 'n', q=.5); t.box((2.0, -1.28, .5), (.06, .06, 1.95), S, OLD, 'dj', 'n', 'bd'); t.box((2.88, -1.28, .5), (.06, .06, 1.95), S, OLD, 'dj', 'n', 'bd'); t.box((2.44, -1.42, .3), (.84, .36, .06), S, SLATE, 'step', 'n', 'b'); t.M.append(t.M[-1] @ Matrix.Translation((2.9, -1.3, .52)) @ Matrix.Rotation(math.radians(-62), 4, 'Z')); t.box((-.4, 0, 0), (.8, .04, 1.86), S, RED, 'leafdoor', 'n', 'd'); t.M.pop()
    t.sheet([(-1.25, h), (-1.2, 2.76), (-.95, 2.9), (0, 2.99), (.95, 2.9), (1.2, 2.76), (1.25, h)], x0, 4.16, S, WHITE, 'roof', 'nf', q=.8, far=[(-1.25, h), (-.95, 2.9), (0, 2.99), (.95, 2.9), (1.25, h)]); nose = [(-1.25, h), (-1.2, 2.76), (-.95, 2.9), (0, 2.99), (.95, 2.9), (1.2, 2.76), (1.25, h)]; t.poly([(4.16, y, z) for y, z in nose[::-1]], S, WHITE, 'nose', 'nf', .8); t.poly([(x0, y, z) for y, z in nose], S, WHITE, 'nose', 'nf', .8)
    with t.at(rz=90):                                                   # its face looks to +x
        t.rect4((-1.25, -4.35, low), (1.25, -4.35, low), (1.25, -4.5, 1.3), (-1.25, -4.5, 1.3), S, RED, 'face1', 'nf', q=1.15, proj=True); t.rect4((-1.25, -4.5, 1.3), (1.25, -4.5, 1.3), (1.25, -4.16, h), (-1.25, -4.16, h), S, OLD, 'face2', 'nf', q=1.15, proj=True)
        with t.at(0, -4.49, 1.34, 0, -14.4): [frame(t, s * .57, -.01, .06, .98, .84, DARK, k='wind', b=.06, bars=(0, 0), deep=.03) for s in (-1, 1)]; t.box((0, -.05, 1.0), (1.5, .08, .26), S, DARK, 'db', 'n', 'b'); t.rect4((-.72, -.095, 1.01), (.72, -.095, 1.01), (.72, -.095, 1.25), (-.72, -.095, 1.25), 'bus', OLD, 'dest', 'n', q=2.0); bar(t, (-.5, -.05, .02), (-.1, -.05, .6), .03, S, DARK, 'wiper', 'n')
        with t.at(0, -4.36, low, 0, 10.6):
            t.box((0, -.03, .16), (1.0, .06, .5), S, SLATE, 'grille', 'n', 'b')
            for k in range(6): t.box((0, -.075, .2 + k * .075), (.94, .03, .03), S, WHITE, 'slat', 'n', 'blr')
            for s in (-1, 1): t.M.append(t.M[-1] @ Matrix.Translation((s * .84, 0, .42)) @ Matrix.Rotation(math.radians(90), 4, 'X')); t.lathe([(.2, 0), (.2, .07), (.15, .09), (.0, .11)], 10, S, WHITE, 'lampring', 'n'); t.M.pop()
        t.box((0, -4.5, .4), (2.5, .16, .2), S, SLATE, 'bumper', 'nf', ''); [t.box((s * 1.38, -4.3, 1.75), (.06, .2, .34), S, SLATE, 'mirror', 'n') for s in (-1, 1)]
    with t.at(rz=-90): t.rect4((-1.25, -4.5, low), (1.25, -4.5, low), (1.25, -4.5, h), (-1.25, -4.5, h), S, RED, 'back', 'nf', q=1.0, proj=True); frame(t, 0, -4.51, 1.5, 1.5, .74, OLD, k='rw', bars=(1, 0)); t.box((0, -4.54, 1.3), (2.5, .04, .1), S, OLD, 'bstripe', 'n', 'b'); ladder(t, .92, -4.62, .5, 3.0, .36, .36); [t.box((s * 1.0, -4.53, .8), (.16, .05, .26), S, 0xC0452F, 'tail', 'n', 'b') for s in (-1,)]; t.box((0, -4.56, .4), (2.4, .12, .16), S, SLATE, 'bumper2', 'n', 'b')
    for y in (-1.0, 1.0): t.box((-.6, y, 3.12), (6.4, .05, .05), S, SLATE, 'rack', 'n', 'lr', 1); [t.box((x, y, 2.84), (.05, .05, .3), S, SLATE, 'rackp', 'n', 'ud') for x in (-3.7, -1.6, .5, 2.5)]
    for x in (-3.7, -1.6, .5, 2.5): t.box((x, 0, 3.0), (.05, 2.0, .04), S, SLATE, 'rackc', 'n', 'fb', 1)
    t.sheet([(-1.12, 2.86), (-1.05, 3.16), (-.5, 3.42), (.1, 3.3), (.7, 3.44), (1.06, 3.14), (1.14, 2.84)], -3.4, -.5, 'cloth', JADE, 'tarp', 'nf', q=.8, far=[(-1.12, 2.86), (-.8, 3.32), (.7, 3.44), (1.14, 2.84)]); [t.poly([(x, y, z) for y, z in (((-1.12, 2.86), (-1.05, 3.16), (-.5, 3.42), (.1, 3.3), (.7, 3.44), (1.06, 3.14), (1.14, 2.84)) if x < -1 else ((1.14, 2.84), (1.06, 3.14), (.7, 3.44), (.1, 3.3), (-.5, 3.42), (-1.05, 3.16), (-1.12, 2.86)))], 'cloth', JADE, 'tarpend', 'nf', .7) for x in (-3.4, -.5)]
    for x, y, w, d, hh, c in ((1.0, -.35, .9, .7, .42, WOOD), (1.95, .3, .7, 1.0, .5, RED), (.35, .55, .7, .5, .3, OLD)): t.box((x, y, 3.02), (w, d, hh), W if c == WOOD else S, c, 'bag%d' % (c % 97), 'nf', 'd', 1)
    return t


def stand():
    """the roof of the bus stand: a concrete butterfly on three posts, benches, its name, 12 x 5.6 x 4.6 m"""
    t = Thing('stand', (512, 512), foot=.7, streak=.7, moss=.8, reach=1.6, boxes=[(x, 1.7, 0, .5, 3.4, .5) for x in (-4.5, 0, 4.5)] + [(x, .24, 0, 3.0, .48, .62) for x in (-2.25, 2.25)])
    for x in (-4.5, 0, 4.5):
        t.box((x, 0, 0), (.46, .46, 3.3), 'concrete', OLD, 'post', 'nf', 'du', q=.9); t.box((x, 0, 0), (.52, .52, .85), P, JADE, 'postlow', 'n', 'd'); w = .3
        for s in (-1, 1): a = [(x - w / 2, s * .23, 2.5), (x + w / 2, s * .23, 2.5), (x + w / 2, s * 2.5, 4.02), (x - w / 2, s * 2.5, 4.02)]; b = [(x + w / 2, 0, 3.32), (x - w / 2, 0, 3.32), (x - w / 2, s * 2.5, 4.16), (x + w / 2, s * 2.5, 4.16)]; t.rect4(*(a if s < 0 else a[1::-1] + a[:1:-1]), 'concrete', OLD, 'arm', 'nf', 1, q=.7); [t.poly([(xx, y * s, z) for y, z in ((0, 2.5), (.23, 2.5), (2.5, 4.02), (2.5, 4.16), (0, 3.32))][::(1 if (xx > x) == (s > 0) else -1)], 'concrete', OLD, 'armside', 'nf', .7) for xx in (x - w / 2, x + w / 2)]
    pr = [(-2.8, 4.32), (-.25, 3.42), (.25, 3.42), (2.8, 4.32)]; t.sheet(pr, -6, 6, 'concrete', OLD, 'top', 'nf', q=.75, smooth=False); t.sheet([(y, z - .16) for y, z in pr[::-1]], -6, 6, 'plaster', WHITE, 'under', 'nf', q=.75, smooth=False)
    for s in (-1, 1): t.box((0, s * 2.8, 4.12), (12.0, .1, .26), P, JADE, 'edge', 'nf', 'lr'); a = [(s * 6, y, z) for y, z in pr] + [(s * 6, y, z - .16) for y, z in pr[::-1]]; [t.rect4(*((a[i], a[7 - i], a[6 - i], a[i + 1]) if s > 0 else (a[i + 1], a[6 - i], a[7 - i], a[i])), P, JADE, 'end%d' % i, 'nf', 1) for i in range(3)]
    for x in (-2.25, 2.25):
        for y in (-.24, .24): t.box((x, y, .42), (3.4, .4, .07), W, WOOD, 'seat', 'nf', '', 1, q=1.1)
        t.box((x, 0, .55), (3.4, .07, .44), 'planks', JADE, 'backrest', 'n', 'd', 1); [t.box((x + e, 0, 0), (.1, .8, .42), 'concrete', OLD, 'leg', 'nf', 'd') for e in (-1.3, 1.3)]
    t.box((0, -2.88, 4.3), (4.9, .1, .82), W, DARK, 'signback', 'nf', '', q=.7); t.rect4((-2.38, -2.94, 4.36), (2.38, -2.94, 4.36), (2.38, -2.94, 5.06), (-2.38, -2.94, 5.06), 'stand', OLD, 'sign', 'nf', q=1.5); [bar(t, (x, -2.8, 4.2), (x, -2.3, 5.0), .05, S, SLATE, 'prop', 'n') for x in (-2, 2)]
    for x in (-3.4, -1.1, 1.1, 3.4): t.box((x, .0, 3.12), (1.3, .1, .08), P, 0xFFF3D0, 'tube', 'n'); [t.box((x + e, 0, 3.2), (.03, .03, .12), S, DARK, 'tubew', 'n', 'ud') for e in (-.4, .4)]
    t.box((-5.4, .0, .0), (.08, .08, 2.2), S, SLATE, 'boardpost', 'n', 'd'); t.box((-5.4, -.05, 1.1), (.96, .06, 1.2), S, JADE, 'timetable', 'nf', ''); t.box((-5.4, -.09, 1.18), (.82, .02, 1.0), P, WHITE, 'paper', 'n', 'b'); [t.box((-5.4, -.105, 1.3 + k * .13), (.64, .01, .04), P, DARK, 'line', 'n', 'blrud') for k in range(6)]
    return t


def pump():
    """the pump house: a brick front with arched windows, two fat pipes that go into the ground, the wheel of its valve"""
    t = Thing('pump', (1024, 1024), foot=.8, streak=.7, moss=.55, reach=1.2, boxes=[(0, 2.3, -1.0, 7.4, 4.6, 2.6), (-1.75, .8, 1.25, 1.5, 1.6, 2.0), (1.75, .8, 1.25, 1.5, 1.6, 2.0)]); w, h, y0, y1 = 3.7, 4.0, -.3, 2.3
    o = [(-w, 0), (w, 0), (w, h), (0, 5.5), (-w, h)]; t.poly([(x, y0, z) for x, z in o], B, OLD, 'front', 'nf', 1.05, proj=True); t.poly([(x, y1, z) for x, z in o[::-1]], B, OLD, 'back', 'nf', .8)
    for s in (-1, 1): a = [(s * w, y1, 0), (s * w, y0, 0), (s * w, y0, h), (s * w, y1, h)]; t.rect4(*(a if s < 0 else a[1::-1] + a[:1:-1]), B, OLD, 'side', 'nf', q=.8); r = [(s * 4.05, y0 - .4, h - .16), (s * 4.05, y1 + .35, h - .16), (0, y1 + .35, 5.62), (0, y0 - .4, 5.62)]; t.rect4(*(r if s > 0 else r[1::-1] + r[:1:-1]), T_, SLATE, 'roof', 'nf', q=.65); v = [(x, y, z - .09) for x, y, z in r]; t.rect4(*(v[1::-1] + v[:1:-1] if s > 0 else v), W, WOOD, 'roofunder', 'nf', q=.4); L = math.hypot(4.05, 5.62 - h + .16); t.M.append(t.M[-1] @ Matrix.Translation((0, y0 - .42, 5.62)) @ Matrix.Rotation(math.radians(math.degrees(math.atan2(5.62 - h + .16, 4.05)) * s), 4, 'Y')); t.box((s * L / 2, 0, -.2), (L, .07, .22), P, WHITE, 'barge', 'nf', '', 1); t.box((s * L / 2, y1 - y0 + .76, -.13), (L, .05, .14), P, WHITE, 'barge2', 'nf', '', 1, q=.6); t.box((s * (L + .02), (y1 - y0 + .8) / 2, -.13), (.06, y1 - y0 + .7, .14), P, WHITE, 'eave', 'nf', '', 1, q=.6); t.M.pop()
    t.box((0, y0 - .06, 0), (7.42, .16, .7), 'stone', OLD, 'plinth', 'n', 'bd'); t.box((0, y0 - .05, 3.0), (7.42, .14, .16), P, WHITE, 'belt', 'n', 'b')
    for x, k in ((-2.55, 'aw'), (2.55, 'aw'), (0, 'dw')):
        q, z0, z1 = (.5, 1.25, 2.1) if x else (.66, .0, 1.95); a = [(x - q, z0), (x + q, z0), (x + q, z1)] + [(x + q * math.cos(math.radians(e)), z1 + q * math.sin(math.radians(e))) for e in (30, 60, 90, 120, 150)] + [(x - q, z1)]; t.poly([(p, y0 - .012, z) for p, z in a], 'glass' if x else 'planks', OLD if x else JADE, k, 'n', 1.1)
        for m in range(6): an = 15 + 30 * m; t.M.append(t.M[-1] @ Matrix.Translation((x + (q + .1) * math.cos(math.radians(an)), y0 - .02, z1 + (q + .1) * math.sin(math.radians(an)))) @ Matrix.Rotation(math.radians(90 - an), 4, 'Y')); t.box((0, 0, -.1), ((q + .1) * .55, .12, .2), P, WHITE, 'arch', 'n', 'bd'); t.M.pop()
        if x: t.box((x, y0 - .05, z0 - .12), (1.3, .2, .12), P, WHITE, 'sill', 'n', 'b'); [t.box((x + e, y0 - .025, z0), (.05, .04, 1.3), S, JADE, 'wbar', 'n', 'bd') for e in (-.25, 0, .25)]; [t.box((x, y0 - .025, z), (1.0, .04, .05), S, JADE, 'wbarh', 'n', 'blr') for z in (1.6, 2.05)]
        else: [t.box((s * .8, y0 - .03, 0), (.18, .14, 1.95), P, WHITE, 'djamb', 'n', 'bd') for s in (-1, 1)]
    t.box((0, y0 - .07, 3.3), (3.7, .1, .74), W, DARK, 'nameback', 'nf', 'b', q=.6); t.rect4((-1.8, y0 - .13, 3.35), (1.8, y0 - .13, 3.35), (1.8, y0 - .13, 3.99), (-1.8, y0 - .13, 3.99), 'pump', OLD, 'name', 'nf', q=1.4); t.M.append(t.M[-1] @ Matrix.Translation((0, y0 - .02, 4.75)) @ Matrix.Rotation(math.radians(90), 4, 'X')); t.lathe([(.3, 0), (.3, .08), (.24, .09), (0, .1)], 12, P, WHITE, 'round', 'n'); t.M.pop()
    for x in (-1.75, 1.75):
        c = [(x, y0 + .1, 1.05), (x, -1.1, 1.05), (x, -1.5, .98), (x, -1.82, .72), (x, -1.98, .34), (x, -2.0, -.1)]; t.pipe(c, .5, 14, S, JADE, 'fat', 'nf', 7, q=1.0)
        for y, r in ((-.36, .64), (-1.02, .64)): t.M.append(t.M[-1] @ Matrix.Translation((x, y, 1.05)) @ Matrix.Rotation(math.radians(90), 4, 'X')); t.lathe([(.5, 0), (r, .0), (r, .1), (.5, .1)], 14, S, JADE, 'flange', 'n'); [t.round((.57 * math.cos(b * .785), .57 * math.sin(b * .785), .1), (.57 * math.cos(b * .785), .57 * math.sin(b * .785), .15), .045, .045, 5, 'rust', OLD, 'bolt', 'n', caps='b') for b in range(8)]; t.M.pop()
        t.box((x, -2.0, 0), (1.45, 1.3, .22), 'concrete', OLD, 'pad', 'nf', 'd'); t.box((x, -.72, .0), (.5, .34, .62), 'concrete', OLD, 'saddle', 'nf', 'd'); t.lathe([(.52, .22), (.66, .22), (.66, .34), (.5, .36)], 14, S, JADE, 'collar', 'n', c=(x, -2.0, 0))
    t.round((-1.75, -.7, 1.5), (-1.75, -.7, 2.05), .13, .1, 8, S, JADE, 'stem', 'nf', 4); t.round((-1.75, -.7, 2.05), (-1.75, -.98, 2.05), .05, .05, 6, S, SLATE, 'axle', 'n'); t.M.append(t.M[-1] @ Matrix.Translation((-1.75, -1.0, 2.05)) @ Matrix.Rotation(math.radians(90), 4, 'X'))
    rr = .52; n = 16
    for form, m, k in (('n', 16, 5), ('f', 8, 3)):
        for i in range(m):
            a, b = 2 * math.pi * i / m, 2 * math.pi * (i + 1) / m; bar(t, (rr * math.cos(a), rr * math.sin(a), 0), (rr * math.cos(b), rr * math.sin(b), 0), .075, S, RED, 'wheelrim', form)
    [bar(t, (0, 0, 0), (rr * math.cos(i * math.pi * 2 / 5), rr * math.sin(i * math.pi * 2 / 5), 0), .05, S, RED, 'spoke', 'nf') for i in range(5)]; t.lathe([(.1, -.06), (.1, .06), (0, .08)], 8, S, RED, 'hub', 'n'); t.M.pop()
    t.box((3.0, y0 - .06, .72), (.36, .05, 2.2), W, DARK, 'gback', 'n', 'b'); t.rect4((2.86, y0 - .095, .74), (3.14, y0 - .095, .74), (3.14, y0 - .095, 2.9), (2.86, y0 - .095, 2.9), 'gauge', OLD, 'gauge', 'n', q=1.4); t.round((-3.3, y0 - .12, 0), (-3.3, y0 - .12, 3.95), .07, .07, 6, S, SLATE, 'rainpipe', 'n'); return t


def teashed():
    """the shed where tea dries: walls of slats, a tin roof with a raised vent along its ridge and two round ventilators"""
    t = Thing('teashed', (1024, 1024), foot=.7, streak=.6, moss=.5, reach=1.4, boxes=[(0, 1.6, 0, 10.0, 3.2, 5.0)]); w, d, h = 5.0, 2.5, 3.0; rz = 4.7
    for s in (-1, 1):
        with t.at(rz=0 if s < 0 else 180):
            t.rect4((-w, -d, 0), (w, -d, 0), (w, -d, h + .28), (-w, -d, h + .28), 'planks', OLD, 'wall%d' % s, 'nf', q=.95, proj=True); t.box((0, -d - .02, 0), (10.1, .1, .55), 'stone', OLD, 'base', 'n', 'bd', q=.8); t.box((0, -d - .03, h - .16), (10.1, .1, .14), W, BOTTLE, 'beam', 'n', 'b', 1)
            for i in range(6): t.box((-w + .06 + i * 1.976, -d - .035, .0), (.14, .12, h), W, BOTTLE, 'post', 'n', 'bdu')
            for i in range(5):
                x = -3.95 + i * 1.976
                if i == 2 and s < 0: t.box((x, -d - .02, 0), (1.5, .07, 2.3), 'planks', BOTTLE, 'door', 'n', 'bd', q=1.1); bar(t, (x - .7, -d - .08, .3), (x + .7, -d - .08, 2.0), .09, W, OLD, 'z', 'n'); [t.box((x, -d - .07, z), (1.5, .05, .12), W, OLD, 'zz', 'n', 'b', 1) for z in (.2, 2.02)]
                else:
                    t.rect4((x - .7, -d - .012, 1.05), (x + .7, -d - .012, 1.05), (x + .7, -d - .012, 2.5), (x - .7, -d - .012, 2.5), 'dark', DARK, 'gap', 'n', q=.4)
                    for k in range(7): t.M.append(t.M[-1] @ Matrix.Translation((x, -d - .06, 1.1 + k * .2)) @ Matrix.Rotation(math.radians(-32), 4, 'X')); t.box((0, 0, 0), (1.44, .03, .19), W, BOTTLE, 'slat', 'n', 'blr', 1); t.M.pop()
            a, b = (-w - .5, -d - .6, h - .1), (w + .5, -d - .6, h - .1); y = -.75; t.rect4(a, b, (w + .5, y, rz - .12), (-w - .5, y, rz - .12), 'trough', RIVER, 'roof', 'nf', q=.75); t.rect4((b[0], b[1], b[2] - .08), (a[0], a[1], a[2] - .08), (-w - .5, y, rz - .2), (w + .5, y, rz - .2), W, WOOD, 'under', 'nf', q=.4); t.box((0, -d - .6, h - .2), (11.0, .05, .14), W, OLD, 'fascia', 'n', '', 1, q=.7)
            t.rect4((-3.9, -.75, 4.35), (3.9, -.75, 4.35), (3.9, -.75, 5.25), (-3.9, -.75, 5.25), 'dark', DARK, 'ventw', 'nf', q=.7, proj=True)
            for k in range(4): t.M.append(t.M[-1] @ Matrix.Translation((0, -.8, 4.6 + k * .18)) @ Matrix.Rotation(math.radians(-32), 4, 'X')); t.box((0, 0, 0), (7.8, .03, .17), W, OLD, 'vslat', 'n', 'blr', 1, q=.8); t.M.pop()
            t.rect4((-4.2, -1.15, 5.15), (4.2, -1.15, 5.15), (4.2, 0, 5.75), (-4.2, 0, 5.75), 'trough', RIVER, 'vroof', 'nf', q=.75); t.rect4((4.2, -1.15, 5.09), (-4.2, -1.15, 5.09), (-4.2, 0, 5.69), (4.2, 0, 5.69), W, WOOD, 'vunder', 'nf', q=.35)
            t.poly([(-w - .5, -d - .6, h - .1), (-w - .5, y, rz - .12), (-w - .5, y, rz - .22), (-w - .5, -d - .6, h - .22)], W, OLD, 'verge', 'nf', .8); t.poly([(w + .5, y, rz - .12), (w + .5, -d - .6, h - .1), (w + .5, -d - .6, h - .22), (w + .5, y, rz - .22)], W, OLD, 'verge', 'nf', .8)
            for x, y_, za, zb in ((w + .5, y, rz - .12, rz + .42), (4.2, -1.15, 5.15, 5.75)):
                for e in (-1, 1): q = [(e * x, y_, za), (e * x, 0, zb), (e * x, 0, zb - .1), (e * x, y_, za - .1)]; t.poly(q if e < 0 else q[1::-1] + q[:1:-1], W, OLD, 'verge', 'nf', .8)
            for e in (-1, 1): x0, x1 = sorted((e * 3.88, e * 5.5)); t.rect4((x0, y, rz - .12), (x1, y, rz - .12), (x1, 0, rz + .42), (x0, 0, rz + .42), 'trough', RIVER, 'roofend', 'nf', q=.75); t.rect4((x1, y, rz - .2), (x0, y, rz - .2), (x0, 0, rz + .34), (x1, 0, rz + .34), W, WOOD, 'under', 'n', q=.4)
            t.box((0, -1.15, 5.06), (8.5, .05, .1), W, OLD, 'vfascia', 'nf', 'd', 1, q=.5); t.box((0, -d - .62, h - .23), (11.0, .04, .15), W, OLD, 'fascia', 'f', 'dlr', 1, q=.7)
            with t.at(rz=-90): t.poly([(-d, -w, 0), (d, -w, 0), (d, -w, h + .28), (0, -w, 5.02), (-d, -w, h + .28)], 'planks', OLD, 'gable%d' % s, 'nf', .9, proj=True); t.box((0, -w - .02, 0), (5.1, .08, .55), 'stone', OLD, 'base2', 'n', 'bd', q=.8); frame(t, 0, -w - .012, 1.3, 1.1, 1.1, BOTTLE, k='gw', bars=(1, 1)); t.rect4((-.75, -3.9, 4.35), (.75, -3.9, 4.35), (.75, -3.9, 5.25), (-.75, -3.9, 5.25), 'planks', OLD, 'vend', 'nf', q=.7); t.poly([(-.75, -3.9, 5.25), (.75, -3.9, 5.25), (0, -3.9, 5.68)], 'planks', OLD, 'vgab', 'nf', .7)
    for x in (-2.3, 2.3): t.lathe([(.34, 5.5), (.32, 6.1), (.62, 6.2), (.62, 6.28), (.05, 6.62)], 10, T_, OLD, 'cowl', nf=6, q=.9, c=(x, 0, 0)); t.lathe([(.3, 5.9), (.42, 5.95), (.42, 6.05), (.3, 6.08)], 10, S, DARK, 'cowlgap', 'n', c=(x, 0, 0))
    t.box((0, -d - .1, 2.44), (2.5, .08, .46), W, DARK, 'nb', 'nf', 'b'); t.rect4((-1.2, -d - .15, 2.46), (1.2, -d - .15, 2.46), (1.2, -d - .15, 2.88), (-1.2, -d - .15, 2.88), 'tea', OLD, 'name', 'nf', q=1.6)
    for i, x in enumerate((-4.0, 3.1)): t.lathe([(.36, 0), (.5, .3), (.46, .52), (.40, .5), (.0, .42)], 9, 'jute', OLD, 'basket', 'n', c=(x, -d - .75, 0)); t.lathe([(.38, .44), (.2, .6), (0, .66)], 9, 'thatch', BOTTLE, 'tea', 'n', c=(x, -d - .75, 0))
    return t


def rack():
    """timber: a rack of posts with three floors of sawn planks"""
    t = Thing('rack', (512, 512), foot=.5, streak=.4, moss=.35, boxes=[(0, 1.25, 0, 4.6, 2.5, 1.5)]); r = random.Random(8)
    for x in (-1.9, 0, 1.9):
        for y in (-.72, .72): t.box((x, y, 0), (.15, .15, 2.75), W, WOOD, 'post', 'nf', 'd')
        for z in (.22, 1.02, 1.82): t.box((x, 0, z), (.12, 1.6, .13), W, WOOD, 'arm', 'nf', '', 1)
    for x in (-1.9, 1.9): bar(t, (x, -.66, .4), (x, .66, 2.4), .08, W, WOOD, 'cross', 'n')
    for k, (z, n) in enumerate(((.35, 6), (1.15, 6), (1.95, 5))):
        for lay in range(3):
            off = r.uniform(-.12, .12); L = r.uniform(4.2, 4.7); t.box((off, 0, z + lay * .145), (L, 1.26, .13), 'wood', OLD, 'l%d' % ((k + lay) % 3), 'n', 'fb' if lay == 0 else 'fbd', 1, q=.8)
            for j in range(4): t.box((off + r.uniform(-.1, .1), -.62 + .02 + (j * .0), z + lay * .145), (L, .05, .13), W, OLD, 'e%d' % (lay % 3), 'n', 'bdulr', 1) if j == 0 else None
            for s in (-1, 1):
                for j in range(5): t.box((off + s * L / 2 - s * .02 + r.uniform(-.05, .05), -.5 + j * .25, z + lay * .145), (.12, .235, .122), W, (OLD, WOOD, GOLD)[(j + lay) % 3], 'end%d' % ((j + lay) % 4), 'n', 'd')
            t.box((off, .6, z + lay * .145), (L, .05, .13), W, OLD, 'e%d' % (lay % 3), 'n', 'fdulr', 1)
        t.box((0, 0, z), (4.45, 1.3, .43), 'wood', OLD, 'far%d' % k, 'f', 'd', 1, share=True)
    for i in range(3): t.M.append(t.M[-1] @ Matrix.Translation((-1.3 + i * .32, -.98 - .05 * i, 0)) @ Matrix.Rotation(math.radians(-9), 4, 'X') @ Matrix.Rotation(math.radians(4 - 3 * i), 4, 'Y')); t.box((0, 0, 0), (.24, .05, 2.7 - .3 * i), W, OLD, 'lean%d' % i, 'nf' if i == 0 else 'n', 'd'); t.M.pop()
    t.sheet([(-.95, 2.78), (0, 3.0), (.95, 2.86)], -2.45, 2.45, T_, RIVER, 'roof', 'nf', True, q=.7); return t


def chilli():
    """a yard where chillies dry: red cloth of chillies on mats, heaps, baskets, a rake, sacks; one walks over the mats"""
    t = Thing('chilli', (1024, 512), foot=0, streak=0, moss=.0, wear=.2, reach=.8, boxes=[(3.55, .42, 1.9, 1.5, .84, 1.0)]); r = random.Random(5)
    def mat(x, y, w, d, a, k, keep=1.0):
        with t.at(x, y, 0, a):
            t.box((0, 0, 0), (w, d, .035), 'jute', OLD, 'mat', 'nf', 'd', q=.7); o = []; m = 14
            for i in range(m): f = 2 * math.pi * i / m; c, s = math.cos(f), math.sin(f); e = max(abs(c), abs(s)) ** .72; o.append((c / e * (w / 2 - .22) * keep + r.uniform(-.09, .09), s / e * (d / 2 - .2) + r.uniform(-.09, .09)))
            q = [(u * .86, v * .84) for u, v in o]; key = 'red%d' % k
            for form, st in (('n', 1), ('f', 2)): oo, qq = o[::st], q[::st]; n = len(oo); [t.poly([(*oo[i], .036), (*oo[(i + 1) % n], .036), (*qq[(i + 1) % n], .125), (*qq[i], .125)], 'chilli', RED, 'rim%d' % (i % 4), form, 1.0) for i in range(n)]; t.poly([(*p, .125) for p in qq], 'chilli', RED, key, form, 1.0)
    mat(-2.5, -1.75, 4.3, 3.0, 2, 0); mat(2.25, -1.7, 4.2, 2.9, -3, 1); mat(-2.45, 1.75, 4.2, 2.9, -2, 3); mat(1.2, 1.9, 2.2, 2.7, 3, 2)
    def heap(x, y, R, h): prof = [(R, 0), (R * .86, h * .34), (R * .55, h * .74), (R * .2, h * .97), (0, h)]; t.lathe(prof, 11, 'chilli', RED, 'heap', nf=6, q=1.0, c=(x, y, .1))
    heap(-2.9, -1.6, .8, .52); heap(2.7, -1.9, .62, .42); heap(1.2, 1.7, .55, .4)
    for x, y, s in ((.02, .1, 1), (4.55, .35, .9), (-.15, -3.4, .8)): t.lathe([(.34 * s, 0), (.52 * s, .26 * s), (.55 * s, .36 * s), (.48 * s, .35 * s), (.42 * s, .27 * s), (0, .27 * s)], 11, 'jute', OLD, 'basket', nf=7, c=(x, y, 0)); t.lathe([(.46 * s, .28 * s), (.24 * s, .44 * s), (0, .5 * s)], 9, 'chilli', RED, 'inbasket', nf=5, c=(x, y, 0))
    for i, (x, y, z, a) in enumerate(((3.1, 1.95, 0, 8), (3.95, 1.85, 0, -12), (3.5, 1.9, .42, 4))):
        with t.at(x, y, z, a): t.sheet([(-.44, .02), (-.5, .2), (-.36, .4), (0, .46), (.36, .4), (.5, .2), (.44, .02)], -.36, .36, 'jute', OLD, 'sack', 'nf', q=1.2, far=[(-.44, .02), (-.46, .24), (0, .46), (.46, .24), (.44, .02)]); [t.poly([(s * .36, y_, z_) for y_, z_ in ((-.44, .02), (.44, .02), (.5, .2), (.36, .4), (0, .46), (-.36, .4), (-.5, .2))][::1 if s > 0 else -1], 'jute', OLD, 'sackend', 'nf', 1.2) for s in (-1, 1)]; t.box((.44, 0, .16), (.18, .16, .14), 'jute', OLD, 'ear', 'n', 'l')
    with t.at(.15, -1.0, .06, 62): t.round((0, 0, .1), (1.9, 0, .34), .022, .022, 5, W, WOOD, 'stick', 'n'); t.box((0, 0, 0), (.06, .62, .1), W, WOOD, 'rakehead', 'n', '', 1)
    return t


def banyan():
    """the foot of the banyan: a bundle of trunks, bent boughs, roots that hang down to the ground. Its leaves are plants (plants.py)"""
    t = Thing('banyan', (512, 1024), foot=1.2, streak=.25, moss=.8, wear=0, reach=1.4, boxes=[(0, 1.6, 0, 1.9, 3.2, 1.7)] + [(x, 1.6, z, .36, 3.2, .36) for x, z in ((2.9, .4), (-2.7, -1.0), (.6, 2.9), (-1.2, -2.8))]); r = random.Random(3); K = 'bark'
    for i in range(9):
        a = i * 40 + r.uniform(-9, 9); c, s = math.cos(math.radians(a)), math.sin(math.radians(a)); q = r.uniform(.42, .62); t.pipe([(c * 1.55, s * 1.4, -.1), (c * .98, s * .88, .34), (c * .66, s * .6, 1.2), (c * .55, s * .5, 2.5), (c * .5 + .1 * s, s * .46, 3.7)], .34, 7, K, OLD, 'trunk%d' % (i % 4), 'nf' if i % 2 == 0 else 'n', 4, q=1.0, r1=.26 * q / .5)
    t.lathe([(.98, 0), (.62, .6), (.5, 3.4), (.3, 4.4)], 8, K, OLD, 'core', nf=6)
    for i in range(7):
        a = i * 51.4 + r.uniform(-12, 12); c, s = math.cos(math.radians(a)), math.sin(math.radians(a)); L = r.uniform(3.4, 4.7); up = r.uniform(.6, 1.5); t.pipe([(c * .3, s * .3, 3.0 + .1 * i), (c * 1.1, s * 1.1, 3.95 + .08 * i), (c * L * .6, s * L * .6, 4.5 + up * .4), (c * L, s * L, 4.8 + up)], .3, 6, K, OLD, 'bough%d' % (i % 3), 'nf', 3, q=.9, r1=.1)
        for k in range(3): f = (.42, .62, .85)[k]; x, y, z = c * L * f + r.uniform(-.2, .2), s * L * f + r.uniform(-.2, .2), 4.2 + up * f * .55; b = r.choice((0, 0, .9, 1.7, 2.3)) if k else 0; t.pipe([(x, y, z), (x + r.uniform(-.1, .1), y + r.uniform(-.1, .1), z * .5), (x + r.uniform(-.12, .12), y + r.uniform(-.12, .12), b)], .045 if b else .09, 4, K, OLD, 'root%d' % (k % 2), 'n' if b else 'nf', 3, q=.8, r1=.03 if b else .13)
    for x, y in ((2.9, .4), (-2.7, -1.0), (.6, 2.9), (-1.2, -2.8)): t.pipe([(x, -y, -.1), (x * 1.0 + .05, -y, .5), (x * .98, -y + .08, 2.4), (x * .9, -y * .92, 4.6)], .24, 6, K, OLD, 'prop', 'nf', 4, r1=.15)
    return t


def crate():
    """a wooden box to hide behind, 1.2 m each way"""
    t = Thing('crate', (512, 512), foot=.35, streak=.4, moss=.35, reach=.6, boxes=[(0, .6, 0, 1.2, 1.2, 1.2)]); a = .6
    t.box((0, 0, 0), (1.15, 1.15, 1.185), 'planks', WOOD, 'side', 'nf', 'du', 1, q=1.0, share=False, proj=True); t.rect4((-.575, -.575, 1.185), (.575, -.575, 1.185), (.575, .575, 1.185), (-.575, .575, 1.185), 'planks', WOOD, 'top', 'nf', q=1.0, proj=True)
    for i in range(4):
        with t.at(rz=90 * i):
            t.box((-a + .065, -a + .065, 0), (.13, .13, 1.2), W, OLD, 'post', 'n', 'd', q=1.0)
            for z in (.0, 1.07): t.box((0, -a + .03, z), (.94, .06, .13), W, OLD, 'rail', 'n', 'blr', 1, q=1.0)
            bar(t, (-.42, -a + .035, .16), (.42, -a + .035, 1.04), .11, W, OLD, 'slant', 'n'); [t.box((s * .54, -a - .006, z), (.1, .02, .1), 'rust', OLD, 'iron', 'n', 'b') for s in (-1, 1) for z in (.03, 1.07)]
    for s in (-1, 1): t.box((s * .36, 0, 1.18), (.12, 1.1, .035), W, OLD, 'lath', 'n', 'd', q=1.0)
    return t


def sack(t, x, y, z, turn, key, w=.55, d=.275, h=.135):
    """a full sack lying flat: closed rings, narrow and thin at its two sewn ends"""
    with t.at(x, y, z, turn):
        for lod, cuts, n in (('n', ((-1, .74, 0), (-.9, .93, .66), (-.55, 1, 1), (.0, .97, 1.04), (.55, 1, 1), (.9, .93, .66), (1, .74, 0)), 10), ('f', ((-1, .8, 0), (-.7, 1, .92), (.7, 1, .92), (1, .8, 0)), 6)):
            def ring(c):
                q = [(math.cos(2 * math.pi * (k + .5) / n), math.sin(2 * math.pi * (k + .5) / n)) for k in range(n + 1)]
                return [((c[0] * w, d * c[1] * math.copysign(abs(a) ** .72, a), h + h * c[2] * math.copysign(abs(b) ** .8, b)), Vector((c[0] ** 5 * .9, a * .55, b)).normalized()) for a, b in q]
            k, new = t.part(key, 2 * w, 4 * (d + h) * .8, 1.0); L = 4 * (d + h) * .8
            for i, (a, b) in enumerate(zip(cuts, cuts[1:])):
                A, B = ring(a), ring(b)
                for j in range(n):
                    if lod == 'f' and A[j][1][2] < -.5 and A[j + 1][1][2] < -.5: continue                      # (nobody sees it from below from afar)
                    u0, u1, v0, v1 = (a[0] + 1) / 2, (b[0] + 1) / 2, j / n, (j + 1) / n; q = (A[j], A[j + 1], B[j + 1], B[j])
                    t.face(k, [e[0] for e in q], [(u0, v0), (u0, v1), (u1, v1), (u1, v0)], [(u0 * 2 * w, v0 * L), (u0 * 2 * w, v1 * L), (u1 * 2 * w, v1 * L), (u1 * 2 * w, v0 * L)], 'jute', OLD, lod, new, [e[1] for e in q])


def sacks():
    """seven full sacks laid crosswise, 1.1 m each way"""
    t = Thing('sacks', (512, 512), foot=.12, streak=0, moss=.04, wear=0, reach=.35, boxes=[(0, .55, 0, 1.15, 1.1, 1.1)])
    for i, (x, y, z, a) in enumerate(((.0, -.27, 0, 2), (.01, .28, 0, -3), (-.28, .0, .255, 88), (.27, .01, .255, 94), (.02, -.26, .51, -4), (-.01, .27, .51, 3), (.03, .02, .765, 34))): sack(t, x, y, z, a, 'sack%d' % (i // 2))
    return t


def water_pipe(name):
    """a length of the great pipes that climb over the wall at the pumps: rings, steel legs, and boards on top, for one can walk up.
    Its middle hangs LIFT above the feet of its legs, which stand at 0 as everything does"""
    t = Thing(name, (512, 512), foot=.01, streak=.8, moss=.45, reach=1.0); up = PIPES[name]; L = LENGTH
    with t.at(0, 0, LIFT[name]):
        with t.at(ry=-math.degrees(up)):
            t.round((-L / 2, 0, -.03), (L / 2, 0, -.03), .6, .6, 12, S, JADE, 'tube', 'nf', 6, 'ab', capskin='dark')
            for x in (-L / 2 + .1, L / 2 - .1):
                with t.at(x, 0, -.03, ry=90): t.lathe([(.59, -.1), (.75, -.09), (.75, .09), (.59, .1)], 12, S, SLATE, 'end', 'nf', 6, q=.8)
            for x in (-L / 6, L / 6): t.round((x - .06, 0, -.03), (x + .06, 0, -.03), .635, .635, 12, S, JADE, 'seam', 'n', q=.8)
            for k in range(4): t.box((0, -.42 + .28 * k, .59), (L - .04 * (k % 2), .26, .06), W, CLAY, 'deck%d' % k, 'n', 'lr')
            t.box((0, 0, .59), (L, 1.1, .06), W, CLAY, 'deckfar', 'f', 'lr', q=.3)
            for k in range(8): t.box((-L / 2 + .35 + k * .7, 0, .65), (.07, 1.0, .035), W, OLD, 'cleat', 'n', 'd', q=.8)
        for x in (-L / 4, L / 4):       # what carries it: a steel beam on two slim legs, long enough for the deepest place (the ground takes in what is too long)
            z = x * math.tan(up); t.box((x, 0, z - .74), (.26, 1.5, .16), S, SLATE, 'beam', 'nf', q=.7); t.box((x, 0, z - 1.75), (.07, 1.62, .09), S, SLATE, 'tie', 'n', 'lr', q=.6)
            for q in (-1, 1): t.round((x, q * .66, z - .7), (x, q * 1.0, -LIFT[name]), .075, .075, 5, S, SLATE, 'leg', 'nf', 4, q=.6)
    return t


def stone():
    """a stone of the river's edge, a metre long and half as high; no two sides are alike, so that a turn makes another stone"""
    t = Thing('stone', (128, 128), foot=.10, streak=0, moss=.75, wear=0, reach=.4)
    for lod, line, n in (('n', [(.46, -.1), (.5, .14), (.35, .37), (0, .46)], 7), ('f', [(.48, -.1), (.42, .28), (0, .46)], 5)): t.lathe(line, n, 'concrete', 0x696E62, 'stone', lod, n)
    for f in t.F:
        for v in f['p']: a = math.atan2(v.y, v.x); k = 1 + .15 * math.cos(2 * a + .7) + .10 * math.cos(3 * a + 2.0); v.x, v.y, v.z = v.x * k, v.y * k * .8, v.z * (1 + .35 * v.x - .2 * v.y)
    return t


MORE = dict(stone=(stone, (-28, .6, 1.4)), pipe_low=(lambda: water_pipe('pipe_low'), (-28, 1.0, 2.4)), pipe_high=(lambda: water_pipe('pipe_high'), (-28, 1.0, 2.4)), crate=(crate, (-28, .7, 1.6)), sacks=(sacks, (-28, .7, 1.6)), bus=(bus, (-24, 1.6, 4.5)), stand=(stand, (-22, 1.8, 5)), pump=(pump, (-22, 1.6, 4.5)), teashed=(teashed, (-22, 1.8, 5)), rack=(rack, (-26, 1.3, 2.6)), chilli=(chilli, (-24, .3, 3)), banyan=(banyan, (-24, 1.8, 4)))
