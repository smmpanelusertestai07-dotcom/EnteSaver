"""MONSOON BAY, the things: a small kit to build them from parts, near and far in one go, and to paint their one picture.
A thing is made of parts (boxes, rounds, sheets, pipes) in metres, x to the right, y to the back, z up, its front looks to -y.
Every part has a KEY: parts with one key share one place in the picture. LOD 'n' is in the near form, 'f' in the far one, 'nf' in both.
python3 heroes.py <work folder> <name ...>; the work folder holds skins/ (skins.py) and boards/ (boards.py)."""
import math, os, sys
from zlib import crc32
from contextlib import contextmanager
import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from skins import SIZE, noise
from vec import Matrix, Vector, along

INK, CREAM, TEAL, MARIGOLD, VERMILION = 0x0E2329, 0xF3EBD8, 0x0FA69B, 0xF0A21C, 0xE8452C
CLAY, RIVER, OLD, SLATE, BRICK, BOTTLE, WHITE, JADE, RED, GOLD, WOOD, DARK, GREY = 0x8F8069, 0x6B7F70, 0xCFC4AB, 0x6E787C, 0x96685A, 0x55695C, 0xE2DCCB, 0x3E8C86, 0xA5493A, 0xD29A3C, 0x8A6E50, 0x4B4038, 0x8C8F8B
SUN, UP, SIDE, DOWN = Vector((-.5856, .4575, .669)), np.array((.80, .85, .88)), np.array((.50, .53, .54)), np.array((.30, .28, .24))
SUNC = np.array((.62, .52, .38))


def lin(h): c = np.array([(h >> 16 & 255), (h >> 8 & 255), h & 255]) / 255.0; return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
def srgb(c): c = np.clip(c, 0, None); return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)


class Thing:
    def __init__(s, name, px, boxes=(), foot=.5, streak=.4, moss=.35, wear=.5, reach=1.5, soot=None, grade=1.0):
        s.name, s.px, s.boxes, s.foot, s.streak, s.moss, s.wear, s.reach, s.soot, s.grade = name, px, list(boxes), foot, streak, moss, wear, reach, soot, grade
        s.F, s.rect, s.occ, s.M, s.n = [], {}, {}, [Matrix()], 0

    @contextmanager
    def at(s, x=0, y=0, z=0, rz=0, rx=0, ry=0, k=1.0):
        s.M.append(s.M[-1] @ Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(rz), 4, 'Z') @ Matrix.Rotation(math.radians(rx), 4, 'X') @ Matrix.Rotation(math.radians(ry), 4, 'Y') @ Matrix.Scale(k, 4))
        try: yield
        finally: s.M.pop()

    def part(s, key, w, h, q=1.0):
        """a place in the picture w x h metres; -> its key and whether it is used for the first time"""
        if key is None: s.n += 1; key = '#%d' % s.n
        new = key not in s.rect
        if new: s.rect[key] = (max(w, .02), max(h, .02), q)
        s.occ[key] = s.occ.get(key, -1) + 1; return key, new

    def face(s, key, pts, uv, m, skin, tint, lod, new, ns=None, proj=False):
        M = s.M[-1]; p = [M @ Vector(v) for v in pts]; n = None if ns is None else [(M.to_3x3() @ Vector(v)).normalized() for v in ns]
        s.F.append(dict(key=key, p=p, uv=uv, m=m, skin=skin, tint=tint, lod=lod, new=new, n=n, proj=proj))

    def rect4(s, a, b, c, d, skin, tint, key=None, lod='nf', turn=0, q=1.0, proj=False, off=None):
        """four corners against the clock seen from outside, a lower left; the skin's v runs from a to d (turn 1: from a to b)"""
        a, b, c, d = map(Vector, (a, b, c, d)); w, h = max((b - a).length, (c - d).length), max((d - a).length, (c - b).length); key, new = s.part(key, w, h, q); o = off if off is not None else ((crc32(key.encode()) % 97) / 9.7 if skin != 'brick' else 0, 0)
        r = SIZE.get(skin); m = [(0, 0), (w, 0), (w, h), (0, h)] if not turn else [(0, 0), (0, w), (h, w), (h, 0)]; m = [(u + o[0], v + o[1]) for u, v in m] if r else [(0, 0), (1, 0), (1, 1), (0, 1)]
        s.face(key, (a, b, c, d), [(0, 0), (1, 0), (1, 1), (0, 1)], m, skin, tint, lod, new, None, proj)

    def box(s, c, d, skin, tint=OLD, key=None, lod='nf', skip='', turn=0, q=1.0, share=True, proj=False, tilt=None):
        """middle of the foot c, size d (x, y, z); skip: faces left out, of l r f b u d; turn 1: the grain along x or y"""
        x, y, z = c; w, e, h = d[0] / 2, d[1] / 2, d[2]; s.n += 1; k = key or '#%d' % s.n
        P = lambda i, j, v: (x + i * w, y + j * e, z + v * h)
        for n, q4, g in (('f', ((-1, -1, 0), (1, -1, 0), (1, -1, 1), (-1, -1, 1)), 'y'), ('b', ((1, 1, 0), (-1, 1, 0), (-1, 1, 1), (1, 1, 1)), 'y'), ('l', ((-1, 1, 0), (-1, -1, 0), (-1, -1, 1), (-1, 1, 1)), 'x'), ('r', ((1, -1, 0), (1, 1, 0), (1, 1, 1), (1, -1, 1)), 'x'),
                         ('u', ((-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)), 'z'), ('d', ((-1, 1, 0), (1, 1, 0), (1, -1, 0), (-1, -1, 0)), 'z')):
            if n in skip: continue
            t = turn if n in 'fblr' else (1 if (d[0] > d[1]) == (skin in ('wood', 'planks')) and skin in ('wood', 'planks') else 0)
            s.rect4(*[P(*v) for v in q4], skin, tint, k + (g if share else n), lod, t, q * (.5 if n == 'd' else 1), proj)

    def round(s, a, b, r0, r1, n, skin, tint=OLD, key=None, lod='nf', nf=None, caps='', q=1.0, part=(0, 360), capskin=None, wraps=1):
        """a pipe, post, cone or tank from a to b; caps: a, b; nf: corners of the far form; wraps 2: the picture goes round twice"""
        a, b = Vector(a), Vector(b); L = (b - a).length; ax = (b - a).normalized(); u = ax.cross(Vector((0, 1, 0)) if abs(ax.y) < .9 else Vector((1, 0, 0))).normalized(); v = ax.cross(u); R = max(r0, r1); span = math.radians(part[1] - part[0]); W = R * span / wraps; key, new = s.part(key, W, L, q)
        nf = nf or max(4, n // 2)
        for form, m in (('n', n), ('f', nf)):
            if form not in lod: continue
            fat = 1 if form == 'n' else 1 + .35 * (1 / math.cos(span / m / 2) - 1); steps = m // wraps if wraps > 1 else m
            for i in range(m):
                f, g = math.radians(part[0]) + span * i / m, math.radians(part[0]) + span * (i + 1) / m; d, e = u * math.cos(f) + v * math.sin(f), u * math.cos(g) + v * math.sin(g); sl = (r0 - r1) / max(L, 1e-6); t0, t1 = (i % steps) / steps, (i % steps + 1) / steps
                pts = (a + d * r0 * fat, a + e * r0 * fat, b + e * r1 * fat, b + d * r1 * fat); s.face(key, pts, [(t0, 0), (t1, 0), (t1, 1), (t0, 1)], [(t0 * W, 0), (t1 * W, 0), (t1 * W, L), (t0 * W, L)] if skin in SIZE else [(t0, 0), (t1, 0), (t1, 1), (t0, 1)], skin, tint, form, new and i < steps, [(d + ax * sl), (e + ax * sl), (e + ax * sl), (d + ax * sl)])
        for e in caps:
            o, r = (a, r0) if e == 'a' else (b, r1); ck, cn = s.part(key + '|' + e, 2 * r, 2 * r, q)
            for form, m in (('n', n), ('f', nf)):
                if form in lod:
                    an = [math.radians(part[0]) + span * i / m for i in range(m)]; an = an if e == 'b' else an[::-1]; s.face(ck, [o + (u * math.cos(f) + v * math.sin(f)) * r for f in an], [(.5 + .5 * math.cos(f), .5 + .5 * math.sin(f)) for f in an], [(r + r * math.cos(f), r + r * math.sin(f)) for f in an] if (capskin or skin) in SIZE else [(.5 + .5 * math.cos(f), .5 + .5 * math.sin(f)) for f in an], capskin or skin, tint, form, cn)

    def lathe(s, prof, n, skin, tint=OLD, key=None, lod='nf', nf=None, q=1.0, c=(0, 0, 0)):
        """a round body from (radius, height) points, low to high"""
        L = [0]
        for (r0, z0), (r1, z1) in zip(prof, prof[1:]): L.append(L[-1] + math.hypot(r1 - r0, z1 - z0))
        R = max(r for r, z in prof); W = 2 * math.pi * R; key, new = s.part(key, W, L[-1], q)
        for form, m in (('n', n), ('f', nf or max(5, n // 2))):
            if form not in lod: continue
            for j in range(len(prof) - 1):
                (r0, z0), (r1, z1) = prof[j], prof[j + 1]; nr, nz = z1 - z0, r0 - r1
                for i in range(m):
                    f, g = 2 * math.pi * i / m, 2 * math.pi * (i + 1) / m; d, e = Vector((math.cos(f), math.sin(f), 0)), Vector((math.cos(g), math.sin(g), 0)); C = Vector(c); up = Vector((0, 0, 1)); P = [C + d * r0 + up * z0, C + e * r0 + up * z0, C + e * r1 + up * z1, C + d * r1 + up * z1]; U = [(i / m, L[j] / L[-1]), ((i + 1) / m, L[j] / L[-1]), ((i + 1) / m, L[j + 1] / L[-1]), (i / m, L[j + 1] / L[-1])]; N_ = [d * nr + up * nz, e * nr + up * nz, e * nr + up * nz, d * nr + up * nz]
                    keep = [k for k in range(4) if not ((k == 1 and r0 < 1e-4) or (k == 2 and r1 < 1e-4))]; s.face(key, [P[k] for k in keep], [U[k] for k in keep], [(U[k][0] * W, U[k][1] * L[-1]) for k in keep], skin, tint, form, new, [N_[k] for k in keep])

    def pipe(s, pts, r, n, skin, tint=OLD, key=None, lod='nf', nf=None, q=1.0, r1=None, caps=''):
        """a bent pipe through points"""
        pts = [Vector(p) for p in pts]; L = [0]
        for a, b in zip(pts, pts[1:]): L.append(L[-1] + (b - a).length)
        W = 2 * math.pi * r; key, new = s.part(key, W, L[-1], q); rr = [r + ((r1 if r1 is not None else r) - r) * l / L[-1] for l in L]; fr, last = [], None
        for i in range(len(pts)):
            t = ((pts[i] - pts[i - 1]).normalized() if i else Vector()) + ((pts[i + 1] - pts[i]).normalized() if i + 1 < len(pts) else Vector()); t.normalize(); u = (last if last else (Vector((0, 0, 1)) if abs(t.z) < .8 else Vector((1, 0, 0)))); u = (u - t * u.dot(t)).normalized(); last = u; fr.append((u, t.cross(u)))
        for form, m in (('n', n), ('f', nf or max(3, n // 2))):
            if form not in lod: continue
            for j in range(len(pts) - 1):
                for i in range(m):
                    P, N_ = [], []
                    for k, l in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)): f = 2 * math.pi * k / m; d = fr[l][0] * math.cos(f) + fr[l][1] * math.sin(f); P.append(pts[l] + d * rr[l]); N_.append(d)
                    U = [(i / m, L[j] / L[-1]), ((i + 1) / m, L[j] / L[-1]), ((i + 1) / m, L[j + 1] / L[-1]), (i / m, L[j + 1] / L[-1])]; s.face(key, P, U, [(u * W, v * L[-1]) for u, v in U], skin, tint, form, new, N_)

    def sheet(s, prof, x0, x1, skin, tint=OLD, key=None, lod='nf', both=False, q=1.0, turn=0, far=None, smooth=True):
        """a bent sheet: the line prof (y, z) from the front to the back, drawn from x0 to x1; both: also seen from below"""
        for side in ((1, -1) if both else (1,)):
            for form, pr in (('n', prof), ('f', far or prof)):
                if form not in lod: continue
                L = [0]
                for a, b in zip(pr, pr[1:]): L.append(L[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
                k, new = s.part((key or '~%d' % len(s.F)) + ('' if side > 0 else 'under'), x1 - x0, L[-1], q * (1 if side > 0 else .6)); nn = [Vector((0, -(b[1] - a[1]), b[0] - a[0])).normalized() * side for a, b in zip(pr, pr[1:])]
                key = key or k
                for j in range(len(pr) - 1):
                    a, b = pr[j], pr[j + 1]; na, nb = (nn[j] + nn[max(j - 1, 0)], nn[j] + nn[min(j + 1, len(nn) - 1)]) if smooth else (nn[j], nn[j]); P = [(x0, *a), (x1, *a), (x1, *b), (x0, *b)]; U = [(0, L[j] / L[-1]), (1, L[j] / L[-1]), (1, L[j + 1] / L[-1]), (0, L[j + 1] / L[-1])]; N_ = [na, na, nb, nb]; W = x1 - x0; m = [(u * W, v * L[-1]) if not turn else (v * L[-1], u * W) for u, v in U] if skin in SIZE else U
                    if side < 0: P, U, N_, m = P[::-1], U[::-1], N_[::-1], m[::-1]
                    s.face(k, P, U, m, skin, tint, form, new, N_)

    def poly(s, pts, skin, tint=OLD, key=None, lod='nf', q=1.0, both=False, proj=False):
        """a flat piece with any outline, against the clock seen from outside"""
        p = [Vector(v) for v in pts]; n = sum(((p[i] - p[0]).cross(p[i + 1] - p[0]) for i in range(1, len(p) - 1)), Vector()).normalized(); u = Vector((0, 0, 1)).cross(n); u = u.normalized() if u.length > .05 else Vector((1, 0, 0)); v = n.cross(u)
        a, b = [q_.dot(u) for q_ in p], [q_.dot(v) for q_ in p]; w, h = max(a) - min(a), max(b) - min(b); key, new = s.part(key, w, h, q); U = [((x - min(a)) / w, (y - min(b)) / h) for x, y in zip(a, b)]; m = [(x, y) for x, y in zip(a, b)] if skin in SIZE else U
        s.face(key, p, U, m, skin, tint, lod, new, None, proj)
        if both: s.face(key, p[::-1], U[::-1], m[::-1], skin, tint, lod, False)

    def prism(s, line, z0, z1, skin, tint=OLD, top=None, ttint=None, key=None, lod='nf', bottom=False, q=1.0, far=None, proj=False):
        """an outline (x, y), against the clock from above, drawn up from z0 to z1"""
        s.n += 1; key = key or '#%d' % s.n
        for form, ln in (('n', line), ('f', far or line)):
            if form not in lod: continue
            m = len(ln); L = [0]
            for i in range(m): L.append(L[-1] + math.dist(ln[i], ln[(i + 1) % m]))
            k, new = s.part(key, L[-1], z1 - z0, q)
            for i in range(m): a, b = ln[i], ln[(i + 1) % m]; u, v = L[i], L[i + 1]; s.face(k, [(*a, z0), (*b, z0), (*b, z1), (*a, z1)], [(u / L[-1], 0), (v / L[-1], 0), (v / L[-1], 1), (u / L[-1], 1)], [(u, 0), (v, 0), (v, z1 - z0), (u, z1 - z0)] if skin in SIZE else [(u / L[-1], 0), (v / L[-1], 0), (v / L[-1], 1), (u / L[-1], 1)], skin, tint, form, new, None, proj)
            if top: s.poly([(*a, z1) for a in ln], top, ttint if ttint is not None else tint, key + 'top', form, q)
            if bottom: s.poly([(*a, z0) for a in ln[::-1]], top or skin, ttint if ttint is not None else tint, key + 'low', form, q * .5)

    # ---------------------------------------------------------------- the picture: packing, baking
    def pack(s):
        W, H = s.px; items = sorted(s.rect.items(), key=lambda k: -min(k[1][:2]) * k[1][2] - .001 * max(k[1][:2]))
        def fit(f):
            pad = 6; line = [(0, 0, W)]; out = {}
            for key, (w, h, q) in sorted(items, key=lambda k: -max(k[1][0], k[1][1]) * k[1][2]):
                best = None
                for t in (0, 1):
                    a, b = max(5, math.ceil((h if t else w) * q * f)) + pad, max(5, math.ceil((w if t else h) * q * f)) + pad
                    for i in range(len(line)):
                        x = line[i][0]
                        if x + a > W: continue
                        y = 0; k = i
                        while k < len(line) and line[k][0] < x + a: y = max(y, line[k][1]); k += 1
                        if y + b <= H and (best is None or (y + b, x) < best[0]): best = ((y + b, x), x, y, a, b, t)
                if best is None: return None
                _, x, y, a, b, t = best; out[key] = (x + pad / 2, y + pad / 2, a - pad, b - pad, t); new = []
                for (lx, ly, lw) in line:
                    if lx + lw <= x or lx >= x + a: new.append((lx, ly, lw)); continue
                    if lx < x: new.append((lx, ly, x - lx))
                    if lx + lw > x + a: new.append((x + a, ly, lx + lw - x - a))
                line = sorted(new + [(x, y + b, a)])
            return out
        lo, hi = 1.0, 2000.0
        for _ in range(18):
            mid = (lo + hi) / 2
            if fit(mid): lo = mid
            else: hi = mid
        s.place = fit(lo); s.density = lo; return s.place

    def uv_of(s, f):
        x, y, w, h, t = s.place[f['key']]; W, H = s.px; return [((x + (v if t else u) * w) / W, (y + ((1 - u) if t else v) * h) / H) for u, v in f['uv']]

    def bake(s, fast=False):
        """the picture: every place takes its skin, the weather by where it lies, and the soft shade the thing throws on itself"""
        s.pack(); W, H = s.px; near = [f for f in s.F if 'n' in f['lod']]; far = [f for f in s.F if 'f' in f['lod']]; keys = {f['key'] for f in near}; first = [f for f in near if f['new']] + [f for f in far if f['new'] and f['key'] not in keys]
        G = dict(pos=np.zeros((H, W, 3), np.float32), nor=np.zeros((H, W, 3), np.float32), m=np.zeros((H, W, 2), np.float32), tint=np.zeros((H, W, 3), np.float32), edge=np.full((H, W), 9.0, np.float32), skin=np.full((H, W), -1, np.int16), dens=np.ones((H, W), np.float32)); skins = sorted({f['skin'] for f in first})
        for f in first:
            uv = np.array(s.uv_of(f)) * (W, H); p = np.array([tuple(q) for q in f['p']]); fn = np.cross(p[1] - p[0], p[2] - p[0]); fn /= max(np.linalg.norm(fn), 1e-9); n = np.array([tuple(q) for q in f['n']]) if f['n'] else np.tile(fn, (len(p), 1)); m = np.array(f['m'], float); r = SIZE.get(f['skin'], 1.0); q = s.rect[f['key']][2] * s.density; t = lin(f['tint']); wide = float(np.linalg.norm(np.linalg.lstsq((m - m[0]) / r, uv - uv[0], rcond=None)[0][0]))
            for y, x, b, tri in raster(uv, W, H):
                G['pos'][y, x], G['nor'][y, x], G['m'][y, x] = b @ p[tri], b @ n[tri], b @ (m[tri] / r); G['tint'][y, x], G['skin'][y, x], G['dens'][y, x] = t, skins.index(f['skin']), wide or q * r
            if not f['n']:
                for y, x, b, tri in raster(uv, W, H): c = np.stack([x + .5, y + .5], 1); G['edge'][y, x] = np.min([abs((c - uv[i]) @ np.array((-(uv[(i + 1) % len(uv)] - uv[i])[1], (uv[(i + 1) % len(uv)] - uv[i])[0]))) / max(np.linalg.norm(uv[(i + 1) % len(uv)] - uv[i]), 1e-6) for i in range(len(uv))], 0) / q
        hit = G['skin'] >= 0; pos, nor = G['pos'][hit], G['nor'][hit]; nor /= np.maximum(np.linalg.norm(nor, axis=1), 1e-6)[:, None]; col, tint = np.zeros((len(pos), 3)), G['tint'][hit]; sk, muv, dens = G['skin'][hit], G['m'][hit], G['dens'][hit]
        for i, k in enumerate(skins):
            q = sk == i
            if not q.any(): continue
            c, al = sample(k, muv[q], float(np.median(dens[q]))); c = np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4); col[q] = c * (1 - al) + c * tint[q] * 1.22 * al if k in SIZE else c
        ao1, ao2 = (q[hit] for q in s.shade(G['pos'], G['nor'], hit, near, 10 if fast else 28)); lone = np.array([f['key'] not in keys for f in first]).any()
        flat = np.array([k not in SIZE for k in skins])[sk]; soft_ = np.array([k in ('glass', 'chilli', 'jute', 'cloth', 'rubber', 'thatch', 'bark', 'dark') or k not in SIZE for k in skins])[sk]; x, y, z = pos.T; up = np.abs(nor[:, 2]); side_ = x * .8 + y * .7
        n_ = lambda beta, seed, a, b, **kw: field(noise(beta, seed, **kw), a, b); mul = lambda k, c_: 1 - k[:, None] * (1 - np.array(c_))
        big = n_(1.6, 301, (side_ + .3 * z) * .11, z * .11, fmin=2, fmax=60); col *= (1 + .13 * np.clip(big, -2, 2))[:, None] * np.array((1, .995, .985))
        run = ramp(n_(1.0, 302, side_ * .22, z * .22, fmin=6, fmax=160, down=12.0), .5, 1.9) * ramp(up, .7, .2) * s.streak; col *= mul(run, (.44, .39, .31)); mist = n_(1.2, 303, side_ * .35, z * .35 + y * .2, fmin=2, fmax=200)
        if s.foot: low = ramp(z / s.foot + .30 * mist, 1.25, .15) * .66; col = col * (1 - low[:, None]) + np.array((.085, .072, .045)) * low[:, None]
        dirt = ramp(ao1 + .05 * mist, .80, .30); col *= mul(dirt * .85, (.36, .31, .24))
        if s.wear: e = ramp(G['edge'][hit] - .006 * mist, .030, .004) * ramp(n_(1.0, 304, side_ * .5, z * .5 + x * .3, fmin=5, fmax=200), -.3, 1.2) * s.wear * ~soft_; col = col * (1 - e[:, None]) + (col * 1.5 * .5 + np.array((.44, .40, .33)) * .5) * e[:, None]
        if s.moss: g = ramp(nor[:, 2], .35, .8) * ramp(n_(1.4, 305, x * .22, y * .22 + z * .1, fmin=2, fmax=150), .0, 1.5) * s.moss * ~flat; col = col * (1 - g[:, None]) + np.array((.115, .135, .05)) * g[:, None]
        if s.soot: g = ramp(z + mist * .3 * (s.soot[1] - s.soot[0]), *s.soot) * .84; col = col * (1 - g[:, None]) + np.array((.028, .026, .026)) * g[:, None]
        col *= np.array((.27, .26, .275)) + np.array((.73, .74, .725)) * (np.clip(ao2, 0, 1)[:, None] ** 1.1); c8 = srgb(col); l = c8 @ np.array((.3, .59, .11)); c8 = l[:, None] + (c8 - l[:, None]) * .86; img = np.full((H, W, 3), -1.0, np.float32); img[hit] = np.clip(c8 * s.grade, 0, 1)
        whole = fill(img.copy())
        for f in far:
            if f['proj'] and f['new']: s.lay_on(f, near, whole, img)
        s.paint = fill(img)[::-1]; return s

    def lay_on(s, f, near, whole, img):
        """the far form of a wall wears a picture of the small things that stand on it in the near form"""
        W, H = s.px; p = np.array([tuple(q) for q in f['p']]); uv = np.array(s.uv_of(f)) * (W, H); n = np.cross(p[1] - p[0], p[2] - p[0]); n /= np.linalg.norm(n); A = np.linalg.lstsq(np.c_[p - p[0], np.zeros(len(p))][:, :3], uv - uv[0], rcond=None)[0]; lo, hi = uv.min(0), uv.max(0); depth = np.full((H, W), -1.0, np.float32)
        for g in near:
            if g['key'] == f['key']: continue
            q = np.array([tuple(v) for v in g['p']]); d = (q - p[0]) @ n; m = np.cross(q[1] - q[0], q[2] - q[0]); L = np.linalg.norm(m)
            if L < 1e-9 or d.min() < -.03 or d.max() > .50 or (m / L) @ n < .45: continue
            t = (q - p[0]) @ A + uv[0]; gu = np.array(s.uv_of(g)) * (W, H)
            if (t.max(0) < lo).any() or (t.min(0) > hi).any(): continue
            for y, x, b, tri in raster(t, W, H, .5):
                k = (x + .5 >= lo[0]) & (x + .5 <= hi[0]) & (y + .5 >= lo[1]) & (y + .5 <= hi[1]); y, x, b = y[k], x[k], b[k]; z = b @ d[tri]; k = z > depth[y, x]; y, x, b = y[k], x[k], b[k]; depth[y, x] = z[k]; w = b @ gu[tri]; img[y, x] = whole[np.clip(w[:, 1].astype(int), 0, H - 1), np.clip(w[:, 0].astype(int), 0, W - 1)]

    def shade(s, pos, nor, hit, near, rays, step=2):
        """how much of the sky each place of the picture sees, 0 to 1: within 0.30 m and within s.reach metres. The near form becomes a
        room of small cubes and rays walk through it; the ground is the floor of that room"""
        P = [np.array([tuple(p) for p in f['p']]) for f in near]; lo = np.min([p.min(0) for p in P], 0) - .3; hi = np.max([p.max(0) for p in P], 0) + .3; c = max(.045, float(np.prod(hi - lo) / 9e6) ** (1 / 3)); n = np.ceil((hi - lo) / c).astype(int) + 1; full = np.zeros(n, bool)
        for p in P:
            for i in range(1, len(p) - 1):
                a, b, d = p[0], p[i], p[i + 1]; k = int(min(400, max(np.linalg.norm(b - a), np.linalg.norm(d - a), np.linalg.norm(d - b)) / c * 1.7)) + 2; u, v = np.meshgrid(np.linspace(0, 1, k), np.linspace(0, 1, k)); q = u + v <= 1.0001; g = ((a + np.outer(u[q], b - a) + np.outer(v[q], d - a) - lo) / c).astype(int); full[g[:, 0], g[:, 1], g[:, 2]] = True
        H, W = hit.shape; h2 = hit[step // 2::step, step // 2::step]; q = pos[step // 2::step, step // 2::step][h2]; m = nor[step // 2::step, step // 2::step][h2].astype(np.float64); m /= np.maximum(np.linalg.norm(m, axis=1), 1e-6)[:, None]; r = np.random.default_rng(5); t = np.where(np.abs(m[:, :1]) < .8, (1.0, 0, 0), (0, 1.0, 0)); t = np.cross(m, t); t /= np.linalg.norm(t, axis=1)[:, None]; b = np.cross(m, t); near_, wide = np.zeros(len(q)), np.zeros(len(q)); phi = r.uniform(0, 2 * np.pi, len(q)); dist = [c * 1.8 * 1.32 ** k for k in range(40) if c * 1.8 * 1.32 ** k < s.reach]
        for i in range(rays):
            z = 1 - (i + .5) / rays * .96; z = math.sqrt(z); w = math.sqrt(1 - z * z); an = phi + i * 2.39996; d = m * z + (t * np.cos(an)[:, None] + b * np.sin(an)[:, None]) * w; first = np.full(len(q), 9.0); live = np.arange(len(q)); o = q + m * c * .9
            for e in dist:
                p = o[live] + d[live] * e; g = ((p - lo) / c).astype(int); ok = ((g >= 0) & (g < n)).all(1); f = np.zeros(len(live), bool); f[ok] = full[g[ok, 0], g[ok, 1], g[ok, 2]]; f |= p[:, 2] < 0; first[live[f]] = e; live = live[~f]
                if not len(live): break
            near_ += np.clip(1.25 - first / .30, 0, 1); wide += np.clip(1.0 - (first / s.reach) ** 1.5, 0, 1)
        out = []
        for v in (near_, wide):
            a = np.full(h2.shape + (1,), -1.0, np.float32); a[h2] = (1 - v / rays)[:, None]; a = fill(a)[..., 0]
            for _ in range(2): a = (4 * a + 2 * (np.roll(a, 1, 0) + np.roll(a, -1, 0) + np.roll(a, 1, 1) + np.roll(a, -1, 1)) + np.roll(a, (1, 1), (0, 1)) + np.roll(a, (-1, 1), (0, 1)) + np.roll(a, (1, -1), (0, 1)) + np.roll(a, (-1, -1), (0, 1))) / 16
            out.append(np.asarray(Image.fromarray(a).resize((W, H), Image.BILINEAR)))
        return out

    def forms(s):
        """-> {'near': (positions, normals, uvs, triangles), 'far': ...} as the app wants them: x right, y up, z to the back"""
        out = {}
        for form in 'nf':
            V, idx, T = {}, [], []
            for f in s.F:
                if form not in f['lod']: continue
                p = f['p']; fn = sum(((p[i] - p[0]).cross(p[i + 1] - p[0]) for i in range(1, len(p) - 1)), Vector())
                if fn.length < 1e-9: continue
                fn.normalize(); uv = s.uv_of(f); ids = []
                for i in range(len(p)): n = f['n'][i] if f['n'] else fn; k = (round(p[i].x, 4), round(p[i].z, 4), round(p[i].y, 4), round(n.x, 2), round(n.z, 2), round(n.y, 2), round(uv[i][0], 5), round(uv[i][1], 5)); ids.append(V.setdefault(k, len(V)))
                for i in range(1, len(ids) - 1):                          # (looking along +z in the app's left-handed room: with the clock)
                    q = (ids[0], ids[i + 1], ids[i])
                    if len(set(q)) == 3 and (p[i] - p[0]).cross(p[i + 1] - p[0]).length > 1e-7: T.append(q)
            a = np.array(list(V), np.float64); out['near' if form == 'n' else 'far'] = (a[:, :3], a[:, 3:6], a[:, 6:8], np.array(T, np.int32))
        return out

    def save(s, folder):
        os.makedirs(folder, exist_ok=True); f = s.forms(); Image.fromarray((np.clip(s.paint, 0, 1) * 255 + .5).astype('uint8')).save(os.path.join(folder, s.name + '.png'))
        np.savez_compressed(os.path.join(folder, s.name + '.npz'), boxes=np.array(s.boxes, np.float32).reshape(-1, 6), **{k + '_' + n: v for k, q in f.items() for n, v in zip('pnut', q)})
        lo, hi = f['near'][0].min(0), f['near'][0].max(0); print('THING %s near %d far %d triangles, %.0f px a metre, box %s to %s' % (s.name, len(f['near'][3]), len(f['far'][3]), s.density, lo.round(2), hi.round(2))); return f


def fill(b):
    """what no part covers takes the colour of its neighbours, so that the small copies of the picture stay clean"""
    for _ in range(10):
        m = b[..., 0] < 0
        if not m.any(): return b
        s, n = np.zeros_like(b), np.zeros(m.shape, np.float32)
        for d in ((0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (-1, -1), (1, -1), (-1, 1)): q = np.roll(b, d, (0, 1)); k = q[..., 0] >= 0; s += q * k[..., None]; n += k
        g = m & (n > 0); b[g] = s[g] / n[g][:, None]
    m = b[..., 0] < 0; b[m] = b[~m].mean(0) if (~m).any() else .5; return b


WORK, _pics = [''], {}


def ramp(v, a, b): t = np.clip((v - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def field(a, u, v): N = a.shape[0]; return a[(v * N).astype(np.int64) % N, (u * N).astype(np.int64) % N]


def raster(uv, W, H, fat=.75):
    """the pixels of a flat piece: rows, columns, their weights on the three corners `tri` of each part of the fan"""
    for i in range(1, len(uv) - 1):
        tri = [0, i, i + 1]; a, b, c = uv[tri]; det = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
        if abs(det) < 1e-9: continue
        x0, x1, y0, y1 = max(0, int(min(a[0], b[0], c[0]) - 1)), min(W, int(max(a[0], b[0], c[0]) + 2)), max(0, int(min(a[1], b[1], c[1]) - 1)), min(H, int(max(a[1], b[1], c[1]) + 2)); y, x = np.mgrid[y0:y1, x0:x1]; px, py = x + .5 - a[0], y + .5 - a[1]
        v = (px * (c[1] - a[1]) - py * (c[0] - a[0])) / det; w = (py * (b[0] - a[0]) - px * (b[1] - a[1])) / det; u = 1 - v - w; e = [fat * np.linalg.norm(p - q) / abs(det) for p, q in ((b, c), (a, c), (a, b))]; k = (u >= -e[0]) & (v >= -e[1]) & (w >= -e[2])
        if k.any(): g = np.clip(np.stack([u[k], v[k], w[k]], 1), 0, 1); yield y[k], x[k], g / g.sum(1, keepdims=True), tri


def sample(skin, uv, dens):
    """a skin or a painted board at places uv (0 to 1), `dens` pixels of our picture to its whole width"""
    if skin not in _pics: _pics[skin] = [np.asarray(Image.open(os.path.join(WORK[0], 'skins' if skin in SIZE else 'boards', skin + '.png')).convert('RGBA')).astype(np.float32)[::-1] / 255]
    lv = _pics[skin]
    while lv[-1].shape[1] > dens * 1.5 and min(lv[-1].shape[:2]) > 3: a = lv[-1]; h, w = a.shape[0] // 2 * 2, a.shape[1] // 2 * 2; a = a[:h, :w]; lv.append((a[::2, ::2] + a[1::2, ::2] + a[::2, 1::2] + a[1::2, 1::2]) / 4)
    a = next(q for q in lv if q.shape[1] <= dens * 1.5 or q is lv[-1]); h, w = a.shape[:2]; wrap = skin in SIZE; x, y = uv[:, 0] * w - .5, uv[:, 1] * h - .5; x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int); fx, fy = (x - x0)[:, None], (y - y0)[:, None]
    g = lambda i, j: a[j % h, i % w] if wrap else a[np.clip(j, 0, h - 1), np.clip(i, 0, w - 1)]
    c = (g(x0, y0) * (1 - fx) + g(x0 + 1, y0) * fx) * (1 - fy) + (g(x0, y0 + 1) * (1 - fx) + g(x0 + 1, y0 + 1) * fx) * fy; return c[:, :3], c[:, 3:]


def look(folder, name, out, views=((-32, 12), (38, 12), (160, 16)), close=None, px=(620, 520), pic=None):
    """a sheet to judge a thing: near form from the front left, front right and behind, near by at eye height, the far form, the picture.
    Pink is a piece seen from its empty side; the figure is 1.80 m"""
    d = np.load(os.path.join(folder, name + '.npz')); im = Image.open(pic or os.path.join(folder, name + '.png')).convert('RGBA'); leafy = pic is not None; pic = [np.asarray(im).astype(np.float32) / 255]
    while min(pic[-1].shape[:2]) > 8: a = pic[-1]; pic.append((a[::2, ::2] + a[1::2, ::2] + a[::2, 1::2] + a[1::2, 1::2]) / 4)
    form = {k: tuple(d[k + '_' + q] for q in 'pnut') for k in ('near', 'far')}; p = form['near'][0]; lo, hi = p.min(0), p.max(0); R = max(hi - lo) * .5 + .6; mid = np.array(((lo[0] + hi[0]) / 2, hi[1] * .47, (lo[2] + hi[2]) / 2)); tiles = []; W, H = px
    man = np.array([(x, y, z) for x in (-.22, .22) for y in (0, 1.8) for z in (-.14, .14)]) + (hi[0] + .7, 0, lo[2] - .3); mt = np.array([(0, 1, 3), (0, 3, 2), (4, 7, 5), (4, 6, 7), (0, 6, 4), (0, 2, 6), (1, 5, 7), (1, 7, 3), (2, 3, 7), (2, 7, 6)])
    sun = np.array((SUN[0], SUN[2], SUN[1])); sun = sun / np.linalg.norm(sun)
    for i, v in enumerate(list(views) + ['near', views[0]]):
        kind = 'far' if i == len(views) + 1 else 'near'
        if v == 'near': yaw, eye, dist = close or (-24, 1.6, 4.5); a, b = math.radians(yaw), math.radians(4); m = np.array((0, eye, lo[2] * .5)); dist += (hi[2] - lo[2]) / 2
        else: a, b = map(math.radians, v); m = mid; dist = R * 3.1
        at = m + np.array((math.sin(a) * math.cos(b), math.sin(b), -math.cos(a) * math.cos(b))) * dist; at[1] = max(at[1], 1.2); f = (m - at) / np.linalg.norm(m - at); r = np.cross((0, 1.0, 0), f); r /= np.linalg.norm(r); u = np.cross(f, r); F = H / 2 / math.tan(math.radians(20)); rgb = np.zeros((H, W, 3), np.float32); Z = np.full((H, W), 1e9, np.float32)
        yy, xx = np.mgrid[0:H, 0:W]; ray = f + ((xx + .5 - W / 2) / F)[..., None] * r - ((yy + .5 - H / 2) / F)[..., None] * u; g = ray[..., 1] < -1e-3; rgb[:] = (.56, .62, .64); rgb[g] = (.42, .38, .30); Z[g] = (-at[1] / ray[..., 1][g])
        for P, N, U, T, own in ((*form[kind], True), (man, None, None, mt, False)):
            c = (P - at) @ np.stack([r, u, f], 1); s_ = np.stack([W / 2 + c[:, 0] / np.maximum(c[:, 2], .05) * F, H / 2 - c[:, 1] / np.maximum(c[:, 2], .05) * F], 1)
            for t in T:
                if (c[t, 2] < .1).any(): continue
                q = s_[t]; back = (q[1, 0] - q[0, 0]) * (q[2, 1] - q[0, 1]) - (q[2, 0] - q[0, 0]) * (q[1, 1] - q[0, 1]) < 0
                if q[:, 0].max() < 0 or q[:, 0].min() > W or q[:, 1].max() < 0 or q[:, 1].min() > H: continue
                for y, x, w, tri in raster(q, W, H, 0.02):
                    iz = 1 / c[t, 2]; z = 1 / (w @ iz) * (1.0015 if back else 1); k = z < Z[y, x]
                    if not k.any(): continue
                    y, x, w, z = y[k], x[k], w[k], z[k]; wp = w * iz * z[:, None]
                    if not (own and leafy): Z[y, x] = z
                    if not own: rgb[y, x] = (.35, .45, .55); continue
                    if back and not leafy: rgb[y, x] = (1, 0, 1); continue
                    uv, nn = wp @ U[t], wp @ N[t]; nn /= np.maximum(np.linalg.norm(nn, axis=1), 1e-6)[:, None]; A = np.linalg.norm(np.cross(P[t[1]] - P[t[0]], P[t[2]] - P[t[0]])); e1, e2 = U[t[1]] - U[t[0]], U[t[2]] - U[t[0]]; dens = math.sqrt(abs(e1[0] * e2[1] - e1[1] * e2[0]) * im.size[0] * im.size[1] / max(A, 1e-9)); lv = int(np.clip(round(math.log2(max(1, dens * float(np.median(z)) / F))), 0, len(pic) - 1)); a_ = pic[lv]; hh, ww = a_.shape[:2]
                    tx, ty = np.clip(uv[:, 0] * ww - .5, 0, ww - 1.001), np.clip((1 - uv[:, 1]) * hh - .5, 0, hh - 1.001); x0, y0 = tx.astype(int), ty.astype(int); fx, fy = (tx - x0)[:, None], (ty - y0)[:, None]; x1, y1 = np.minimum(x0 + 1, ww - 1), np.minimum(y0 + 1, hh - 1); col = (a_[y0, x0] * (1 - fx) + a_[y0, x1] * fx) * (1 - fy) + (a_[y1, x0] * (1 - fx) + a_[y1, x1] * fx) * fy
                    if leafy: k = col[:, 3] > .5; y, x, z, col, nn = y[k], x[k], z[k], col[k], nn[k]; Z[y, x] = z
                    col = col[:, :3]; up = nn[:, 1:2]; light = SIDE + (UP - SIDE) * np.maximum(up, 0) + (DOWN - SIDE) * np.maximum(-up, 0) + SUNC * np.maximum(nn @ sun, 0)[:, None]; col = np.where(col <= .04045, col / 12.92, ((col + .055) / 1.055) ** 2.4) * light; rgb[y, x] = srgb(col)
        tiles.append(np.clip(rgb, 0, 1))
    k = max(im.size[0] / W, im.size[1] / H); q = im.resize((int(im.size[0] / k), int(im.size[1] / k)), Image.LANCZOS); a = np.zeros((H, W, 3), np.float32); a[:q.size[1], :q.size[0]] = np.asarray(q.convert('RGB')) / 255; tiles.append(a); Image.fromarray((np.vstack([np.hstack(tiles[:3]), np.hstack(tiles[3:6])]) * 255).astype('uint8')).save(out + '.jpg', quality=88)
