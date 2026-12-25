"""MONSOON BAY, the plants: coconut palms, banana, bamboo, a round tree, the crown of the banyan, rice, reeds, grass, meadow flowers, lotus leaves.
All of them share ONE picture with cut-out edges, painted here leaf by leaf. Near form at most 220 triangles, far form about 40.
Every corner also says how far the wind moves it (0 the foot, 1 the tips).
python3 plants.py <work folder> writes plants.png and things/<name>.npz; with `look` also a sheet to judge them"""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from kit import fill, look

N, K = 1024, 3
R = dict(frond=(0, 0, 1024, 192), dry=(0, 192, 256, 128), flowers=(256, 192, 256, 128), palmbark=(0, 322, 512, 60), banana=(512, 192, 512, 192), neem=(0, 384, 384, 384), fig=(384, 384, 384, 384), bamboo=(768, 384, 256, 384), grass=(0, 768, 256, 192), rice=(256, 768, 256, 192),
         bark=(0, 962, 512, 60), reeds=(512, 768, 192, 256), roots=(704, 768, 64, 256), pads=(768, 768, 160, 160), bud=(928, 768, 96, 160), stem=(768, 932, 256, 44), culm=(768, 980, 256, 40))


class Sheet:
    """one region of the picture, three times as large while it is painted"""
    def __init__(s, name): s.x, s.y, s.w, s.h = R[name]; s.im = Image.new('RGBA', (s.w * K, s.h * K), (0, 0, 0, 0)); s.d = ImageDraw.Draw(s.im); s.W, s.H = s.w * K, s.h * K
    def poly(s, p, c): s.d.polygon([(float(x), float(y)) for x, y in p], fill=tuple(int(np.clip(v, 0, 255)) for v in c) + (255,))
    def line(s, p, c, w): s.d.line([(float(x), float(y)) for x, y in p], fill=tuple(int(np.clip(v, 0, 255)) for v in c) + (255,), width=max(1, int(w)), joint='curve')
    def leaf(s, x, y, a, L, w, c, bend=0.0, rib=1.12, belly=.4):
        """a leaf from (x, y) in the direction a (0 right, 90 up), L long, w wide, its two halves a little different in light"""
        n = 7; mid = []; q = a
        for i in range(n): mid.append((x, y, q)); x += L / (n - 1) * math.cos(math.radians(q)); y -= L / (n - 1) * math.sin(math.radians(q)); q -= bend / (n - 1)
        k = [w / 2 * (math.sin(math.pi * min(1, (i / (n - 1)) ** (math.log(.5) / math.log(belly)))) ** .8 if 0 < i < n - 1 else 0) for i in range(n)]; up = [(p[0] + k[i] * math.sin(math.radians(p[2])), p[1] + k[i] * math.cos(math.radians(p[2]))) for i, p in enumerate(mid)]; dn = [(p[0] - k[i] * math.sin(math.radians(p[2])), p[1] - k[i] * math.cos(math.radians(p[2]))) for i, p in enumerate(mid)]; m = [(p[0], p[1]) for p in mid]
        c = np.array(c, float); s.poly(up + m[::-1], c * .90); s.poly(dn + m[::-1], c * rib)


def mix(r, *cs): i = r.integers(len(cs)); return np.array(cs[i], float) * r.uniform(.88, 1.12)


def paint():
    r = np.random.default_rng(11); out = {}
    s = out['frond'] = Sheet('frond'); m = s.H / 2
    for layer in range(2):
        for i in range(78):
            t = i / 77; x = s.W * (.055 + .905 * t); L = m * 1.08 * (math.sin(math.pi * (t * .80 + .13)) ** .62); a = 58 - 26 * t
            for k in (-1, 1):
                if r.random() < (.10 if layer else .02): continue
                c = mix(r, (92, 128, 54), (112, 148, 62), (78, 112, 48)) if layer else mix(r, (62, 92, 42), (72, 102, 46)); s.leaf(x + r.uniform(-6, 6), m, k * (a + r.uniform(-5, 5)), min(L * r.uniform(.86, 1.0), (m - 6) / math.sin(math.radians(a + 5))), 27 if layer else 34, c + (26 * t, 16 * t, 0), bend=k * r.uniform(6, 20))
    s.line([(0, m), (s.W * .975, m)], (150, 150, 84), 13); s.line([(0, m - 4), (s.W * .97, m - 4)], (184, 182, 112), 4)
    s = out['dry'] = Sheet('dry'); m = s.H / 2
    for i in range(46):
        t = i / 45
        for k in (-1, 1):
            if r.random() < .22: continue
            a = 40 - 14 * t + r.uniform(-9, 9); s.leaf(s.W * (.05 + .9 * t), m, k * a, min(m * 1.25 * math.sin(math.pi * (t * .8 + .13)) ** .6, (m - 5) / math.sin(math.radians(a))), 20, mix(r, (150, 118, 70), (128, 98, 60), (170, 140, 86)), bend=k * 14)
    s.line([(0, m), (s.W * .97, m)], (120, 92, 58), 10)
    s = out['banana'] = Sheet('banana'); m = s.H / 2; n = 60; prof = lambda t: (m - 8) * (math.sin(math.pi * min(1, .04 + t * .97)) ** .50)
    for k in (-1, 1):
        cut = sorted(r.uniform(.12, .97, 9)); cut = [0] + list(cut) + [1]
        for a, b in zip(cut, cut[1:]):
            c = mix(r, (104, 146, 58), (120, 160, 66), (90, 132, 54)); g = r.uniform(.004, .016); q = np.linspace(a + (g if a else 0), b - (g if b < 1 else 0), 12); lean = .055; edge = [(s.W * min(.998, .02 + .96 * t + lean * (prof(t) / m)), m + k * prof(t) * r.uniform(.96, 1.0)) for t in q]; root = [(s.W * (.02 + .96 * t), m) for t in q]; s.poly(root + edge[::-1], c)
            for j in range(1, 11): u, v = root[j], edge[j]; s.line([u, v], c * r.uniform(.82, 1.15), 3); s.line([((u[0] * .5 + v[0] * .5), (u[1] * .5 + v[1] * .5)), v], c * .93, 7)
            s.line(edge, (142, 122, 66) if r.random() < .55 else c * .8, 5)
    s.line([(0, m), (s.W * .985, m)], (166, 182, 98), 18); s.line([(0, m - 5), (s.W * .98, m - 5)], (206, 214, 140), 6)
    for name, cs, L, w, count in (('neem', ((60, 92, 42), (88, 126, 52), (126, 160, 68)), 118, 34, 620), ('fig', ((44, 76, 40), (66, 104, 48), (100, 138, 62)), 96, 52, 520)):
        s = out[name] = Sheet(name); c0 = s.W / 2; lob = [(r.uniform(0, 6.283), r.uniform(.06, .16), j) for j in (2, 3, 5)]
        for i in range(26): a = r.uniform(0, 360); s.line([(c0, c0), (c0 + 430 * math.cos(math.radians(a)), c0 - 430 * math.sin(math.radians(a)))], (92, 78, 54), 8)
        for i in range(count):
            f = i / count; a = r.uniform(0, 6.283); lim = 1 - sum(k * (1 + math.sin(j * a + p)) for p, k, j in lob) * .5; d = math.sqrt(r.uniform(.0, 1)) * (430 - 60 * f) * lim; x, y = c0 + d * math.cos(a), c0 - d * math.sin(a); c = np.array(cs[0]) * (1 - f) + np.array(cs[1]) * f if f < .72 else np.array(cs[1]) * (1 - (f - .72) / .28) + np.array(cs[2]) * ((f - .72) / .28); s.leaf(x, y, math.degrees(a) + r.uniform(-65, 65), L * r.uniform(.75, 1.1), w * r.uniform(.8, 1.1), c * r.uniform(.86, 1.14) * (1.08 - .22 * y / s.H), bend=r.uniform(-30, 30))
    s = out['bamboo'] = Sheet('bamboo')
    for i in range(26):
        a = 90 + r.uniform(-40, 40); x, y = s.W / 2, s.H * .96; L = r.uniform(.55, 1.02) * s.H * .86 * (1 - .30 * abs(a - 90) / 40); P = []; q = a
        for j in range(12): P.append((x, y, q)); x += L / 11 * math.cos(math.radians(q)); y -= L / 11 * math.sin(math.radians(q)); q += (a - 90) * .06
        s.line([p[:2] for p in P], (124, 128, 66), 6)
        for p in P[2:]:
            for k in range(5): x, y = p[0], p[1]; b = r.uniform(-150, -30); lx = 112 * r.uniform(.7, 1.1); c = mix(r, (112, 142, 60), (134, 162, 74), (92, 122, 52), (150, 170, 86)); s.leaf(x, y, b, lx, 21, c, bend=r.uniform(-20, 20)) if 90 < x < s.W - 90 and y < s.H - 130 else None
    for name in ('grass', 'rice'):
        s = out[name] = Sheet(name); q = name == 'rice'
        for i in range(150 if q else 120):
            f = i / 150; x = r.uniform(24, s.W - 24); h = s.H * r.uniform(.55, .93) * (1 if q else r.uniform(.6, 1.0)); b = r.uniform(-34, 34) + (x / s.W - .5) * -30; side = x / s.W - .5; s.leaf(x if q else s.W * (.5 + side * .62), s.H + 6 - (0 if q else (i * 7 % 5) * 5 + abs(side) * 60), 90 + b * .25 - (0 if q else side * 58), h, 17 if q else 22, (mix(r, (108, 146, 54), (130, 164, 66), (92, 128, 50)) if q else mix(r, (82, 116, 48), (104, 138, 56), (124, 148, 66))) * (.8 + .3 * f), bend=b * 1.6, belly=.35)
        if q:
            for i in range(24):
                x, y = r.uniform(50, s.W - 50), s.H * r.uniform(.10, .36); k = r.choice((-1, 1))
                for j in range(9): s.leaf(x + k * j * 7, y + j * j * 1.2, -70 + k * 20 + r.uniform(-20, 20), 24, 11, mix(r, (188, 168, 84), (170, 156, 74)))
    s = out['reeds'] = Sheet('reeds')
    for i in range(46): x = r.uniform(60, s.W - 60); b = r.uniform(-40, 40); s.leaf(s.W / 2 + (x - s.W / 2) * .75, s.H + 8, 90 - (x / s.W - .5) * 34, s.H * r.uniform(.55, .97), 22, mix(r, (98, 126, 58), (116, 144, 66), (134, 146, 76), (84, 110, 52)), bend=b, belly=.3)
    for i in range(6): x = r.uniform(120, s.W - 120); y = s.H * r.uniform(.07, .26); s.line([(x, s.H), (x + r.uniform(-14, 14), y + 90)], (128, 132, 74), 7); s.d.rounded_rectangle([x - 8, y, x + 8, y + 88], 8, fill=(116, 82, 52, 255)); s.line([(x, y - 26), (x, y)], (150, 130, 80), 5)
    s = out['roots'] = Sheet('roots')
    for i in range(9):
        x = r.uniform(22, s.W - 22); P = [(x + 12 * math.sin(j * .9 + i * 2) * (j / 12), j / 12 * s.H * (1 if i < 5 else .72)) for j in range(13)]; s.line(P, mix(r, (120, 100, 76), (98, 82, 62), (140, 120, 92)), r.integers(7, 14))
    s = out['pads'] = Sheet('pads')
    for x, y, q, a in ((.30, .30, .27, 40), (.73, .27, .23, 200), (.28, .77, .21, 300), (.70, .72, .26, 120)):
        c = mix(r, (88, 132, 74), (100, 142, 80), (78, 122, 72)); q *= s.W; x *= s.W; y *= s.H; p = [(x, y)] + [(x + q * math.cos(math.radians(a + k)), y + q * math.sin(math.radians(a + k))) for k in np.linspace(14, 346, 36)]; s.poly(p, c * 1.18); s.poly([(x + (u - x) * .94, y + (v - y) * .94) for u, v in p], c)
        for k in range(14): b = math.radians(a + 14 + 332 * (k + .5) / 14); s.line([(x, y), (x + q * .9 * math.cos(b), y + q * .9 * math.sin(b))], c * 1.16, 4)
    s = out['bud'] = Sheet('bud'); x = s.W / 2; s.line([(x, s.H), (x, s.H * .5)], (112, 134, 74), 12)
    for a, L, w, c in ((80, 176, 64, (206, 150, 164)), (100, 176, 64, (206, 150, 164)), (90, 196, 66, (232, 196, 204))): s.leaf(x, s.H * .54, a, L, w, c, rib=1.06)
    s = out['flowers'] = Sheet('flowers'); q = np.random.default_rng(23)          # (numbers of its own: the other pictures stay as they are)
    for i in range(120): x = q.uniform(-1, 1); h = s.H * q.uniform(.30, .74) * (1 - .35 * x * x); s.leaf(s.W * (.5 + .40 * x), s.H + 6, 90 - 38 * x + q.uniform(-26, 26), h, 30, mix(q, (74, 106, 48), (92, 126, 56), (110, 142, 64), (84, 116, 58)), bend=q.uniform(-34, 34), belly=.55)
    for i in range(17):
        x, y = s.W * q.uniform(.10, .90), s.H * q.uniform(.12, .60); c = ((238, 232, 214), (238, 232, 214), (240, 178, 62), (226, 138, 150))[q.integers(4)]; a = q.uniform(0, 72); w = q.uniform(22, 32)
        s.line([(x, y), (s.W * .5 + (x - s.W * .5) * .8, s.H)], (112, 136, 64), 5)
        for k in range(5): s.leaf(x, y, a + k * 72, w, w * .86, np.array(c) * q.uniform(.94, 1.04), rib=1.04, belly=.6)
        s.d.ellipse([x - 6, y - 6, x + 6, y + 6], fill=(214, 150, 46, 255))
    bark = {}
    for name in ('palmbark', 'bark', 'stem', 'culm'):
        x, y, w, h = R[name]; g = r.normal(size=(h, w)); f = lambda a, u, v: np.asarray(Image.fromarray(((a - a.min()) / (a.max() - a.min()) * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(1.0)).resize((max(2, w // u), max(2, h // v)), Image.BOX).resize((w, h), Image.BICUBIC)).astype(float) / 255 - .5
        X = np.arange(w)[None] + np.zeros((h, 1)); long_ = f(g, 14, 2); spot = f(r.normal(size=(h, w)), 9, 9)
        if name == 'palmbark': ring = ((X + 3 * np.sin(np.arange(h)[:, None] * .21)) % 13) / 13; k = 1 - .34 * np.exp(-(ring / .16) ** 2) + .10 * ring + .9 * spot; c = np.array((150, 134, 108))
        elif name == 'bark': k = 1 + 2.6 * long_ + .6 * spot; c = np.array((112, 94, 72))
        elif name == 'stem': k = 1 + 2.0 * long_ + .5 * spot; c = np.array((138, 140, 82))
        else: ring = (X % 42) / 42; k = 1 - .45 * np.exp(-(ring / .05) ** 2) + .22 * np.exp(-((ring - .10) / .06) ** 2) + .4 * long_; c = np.array((146, 152, 76))
        col = np.clip(k, .3, 1.5)[..., None] * c; green = np.clip(f(r.normal(size=(h, w)), 40, 12) * 4 - .1, 0, .55)[..., None]; bark[name] = col * (1 - green) + np.array((92, 108, 62)) * green
    pic = np.zeros((N, N, 4), np.float32); pic[..., :3] = -1
    for name, s in out.items():
        a = np.asarray(s.im).astype(np.float32); al = a[..., 3:] / 255; a = np.dstack([a[..., :3] * al, al]); a = a.reshape(s.h, K, s.w, K, 4).mean((1, 3)); q = a[..., 3] > .02; b = np.full((s.h, s.w, 4), 0, np.float32); b[..., :3] = -1; b[q, :3] = a[q, :3] / a[q, 3:]; b[..., 3] = np.clip((a[..., 3] - .06) * 1.12, 0, 1); f = b[..., :3].copy(); b[..., :3] = fill(f); edge = 2; b[:edge, :, 3] = 0; b[:, -edge:, 3] = 0
        if name not in ('frond', 'dry', 'banana', 'roots'): b[:, :edge, 3] = 0
        pic[s.y:s.y + s.h, s.x:s.x + s.w] = b
    for name, c in bark.items(): x, y, w, h = R[name]; pic[y - 1:y + h + 1, x:x + w, :3] = np.pad(c, ((1, 1), (0, 0), (0, 0)), 'edge'); pic[y - 1:y + h + 1, x:x + w, 3] = 1
    m = pic[..., 0] < 0; pic[m, :3] = (96, 124, 60); g = pic[..., :3] @ np.array((.3, .59, .11), np.float32); pic[..., :3] = g[..., None] + (pic[..., :3] - g[..., None]) * .88; pic[..., 3] *= 255; return Image.fromarray(np.clip(pic, 0, 255).astype('uint8'), 'RGBA')


class Plant:
    """corners in the app's room: x right, y up, z to the back"""
    def __init__(s): s.P, s.N, s.U, s.S, s.T = [], [], [], [], []
    def corner(s, p, n, u, w): s.P.append(p); n = np.array(n, float); s.N.append(n / max(np.linalg.norm(n), 1e-6)); s.U.append(u); s.S.append(w); return len(s.P) - 1
    def quad(s, a, b, c, d): s.T += [(a, b, c), (a, c, d)]
    def uv(s, name, u, v): x, y, w, h = R[name]; e = 1.5; return ((x + e + u * (w - 2 * e)) / N, 1 - (y + e + v * (h - 2 * e)) / N)
    def trunk(s, pts, rad, sides, name, sway=(0, .15), u=(0, 1)):
        pts = [np.array(p, float) for p in pts]; rows = []
        for i, (p, q) in enumerate(zip(pts, rad)):
            t = i / (len(pts) - 1); d = pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]; d /= np.linalg.norm(d); x = np.cross(d, (0, 0, 1.0)) if abs(d[2]) < .9 else np.cross(d, (1.0, 0, 0)); x /= np.linalg.norm(x); y = np.cross(x, d); rows.append([s.corner(p + (x * math.cos(k * 2 * math.pi / sides) + y * math.sin(k * 2 * math.pi / sides)) * q, x * math.cos(k * 2 * math.pi / sides) + y * math.sin(k * 2 * math.pi / sides), s.uv(name, u[0] + (u[1] - u[0]) * t, k / sides), sway[0] + (sway[1] - sway[0]) * t) for k in range(sides + 1)])
        for a, b in zip(rows, rows[1:]): [s.quad(a[k], b[k], b[k + 1], a[k + 1]) for k in range(sides)]
    def blade(s, base, yaw, up, L, w, bend, name, seg=3, fold=.0, sway=(.1, 1), nup=.8, u=(0, 1), thin=1.0):
        """a long leaf that bows under its weight: yaw round the plant, up = how steep it leaves it, bend = by how much it falls"""
        c, z = math.cos(math.radians(yaw)), math.sin(math.radians(yaw)); out = np.array((c, 0, z)); side = np.array((-z, 0, c)); p = np.array(base, float); rows = []; e = up
        for i in range(seg + 1):
            t = i / seg; r = math.radians(e); n = np.array((0, 1.0, 0)) * nup + out * (.55 - .9 * math.sin(r) * .5); k = sway[0] + (sway[1] - sway[0]) * t ** 1.4; uu = u[0] + (u[1] - u[0]) * t; q = w * (1 + (thin - 1) * t)
            if fold: dn = np.array((0, -1.0, 0)) * fold * q; rows.append([s.corner(p + side * q * .5 * .94 + dn, n + side * .5, s.uv(name, uu, 0), k), s.corner(p, n, s.uv(name, uu, .5), k), s.corner(p - side * q * .5 * .94 + dn, n - side * .5, s.uv(name, uu, 1), k)])
            else: rows.append([s.corner(p + side * q * .5, n, s.uv(name, uu, 0), k), s.corner(p - side * q * .5, n, s.uv(name, uu, 1), k)])
            p = p + (out * math.cos(r) + np.array((0, 1.0, 0)) * math.sin(r)) * (L / seg); e -= bend / seg
        for a, b in zip(rows, rows[1:]): [s.quad(a[k], b[k], b[k + 1], a[k + 1]) for k in range(len(a) - 1)]
    def card(s, mid, face, w, h, name, sway, spin=0, mids=None, u=(0, 1), v=(0, 1)):
        """a flat picture at `mid` that looks to `face`; its light comes from the way it lies from `mids`, the middle of the crown"""
        f = np.array(face, float); f /= np.linalg.norm(f); x = np.cross((0, 1.0, 0), f) if abs(f[1]) < .98 else np.array((1.0, 0, 0)); x /= np.linalg.norm(x); y = np.cross(f, x); a = math.radians(spin); x, y = x * math.cos(a) + y * math.sin(a), y * math.cos(a) - x * math.sin(a); mid = np.array(mid, float); q = []
        for i, j in ((0, 1), (0, 0), (1, 0), (1, 1)): p = mid + x * (i - .5) * w + y * (.5 - j) * h; n = (p - np.array(mids)) if mids is not None else np.array((0, 1.0, 0)) + f * .3; k = sway if np.isscalar(sway) else sway[0] + (sway[1] - sway[0]) * (1 - j); q.append(s.corner(p, n + np.array((0, .25 * np.linalg.norm(n), 0)), s.uv(name, u[0] + (u[1] - u[0]) * i, v[0] + (v[1] - v[0]) * j), k))
        s.quad(*q)
    def save(s): p = np.array(s.P); return p, np.array(s.N), np.array(s.U), np.array(s.T, np.int32), np.array(s.S)


def palm(h, lean, seed, far):
    r = np.random.default_rng(seed); s = Plant(); m = 2 if far else 4; top = np.array((lean, h * .93, lean * .25)); pts = [(lean * (i / m) ** 1.9, h * .93 * i / m, lean * .25 * (i / m) ** 2) for i in range(m + 1)]; s.trunk(pts, [.21 - .07 * (i / m) ** .6 for i in range(m + 1)] if not far else (.20, .15, .13), 3 if far else 6, 'palmbark', (0, .10)); n = 9 if far else 11; L = 2.85 + .1 * h
    for i in range(n): a = i * 360 / n * 2 % 360 + i * 7 + r.uniform(-10, 10); lift = (58, 34, 8)[i * 3 // n] + r.uniform(-6, 6); s.blade(top, a, lift, L * r.uniform(.9, 1.06), 1.42, (84, 92, 74)[i * 3 // n] + r.uniform(-8, 8), 'frond', 2 if far else 3, 0 if far else .20, (.12, .62), (.95, .7, .35)[i * 3 // n])
    if not far:
        for a in (40, 215): s.blade(top - (0, .12, 0), a + r.uniform(-20, 20), -38, 1.9, .62, 44, 'dry', 2, 0, (.1, .4), .3)
        for a in (0, 130, 250): c, z = math.cos(math.radians(a)), math.sin(math.radians(a)); p = top + np.array((c * .24, -.20, z * .24)); q = [s.corner(p + np.array(d) * .15, d, s.uv('palmbark', .3 + .1 * i, .5), .1) for i, d in enumerate(((0, 1, 0), (1, 0, 0), (0, 0, 1), (-1, 0, 0), (0, 0, -1), (0, -1, 0)))]; s.T += [(q[0], q[1], q[2]), (q[0], q[2], q[3]), (q[0], q[3], q[4]), (q[0], q[4], q[1])]
    return s


def banana(seed, far):
    r = np.random.default_rng(seed); s = Plant()
    for x, z, h, n in ((0, 0, 1.5, 8), (.55, .3, .75, 4)):
        s.trunk([(x, 0, z), (x + .04, h, z)], (.13 * h ** .4, .07), 3 if far else 5, 'stem', (0, .1))
        for i in range(n if not far else (n + 1) // 2): a = i * 360 / n * (1 if not far else 2) + r.uniform(-14, 14); q = i % 2; s.blade((x + .04, h * .98, z), a, (74, 48)[q] + r.uniform(-6, 6), (1.75 if h > 1 else 1.15) * r.uniform(.9, 1.08), .56 if h > 1 else .4, (78, 96)[q], 'banana', 2 if far or h < 1 else 3, 0 if far or h < 1 else .14, (.1, .7), .85)
    return s


def bamboo(seed, far):
    r = np.random.default_rng(seed); s = Plant(); n = 4 if far else 9
    for i in range(n):
        a = math.radians(i * 360 / n + r.uniform(-15, 15)); c, z = math.cos(a), math.sin(a); h = r.uniform(4.6, 6.2); q = r.uniform(.12, .4); b = r.uniform(.5, 1.5); P = [(c * q, 0, z * q), (c * (q + b * .28), h * .55, z * (q + b * .28)), (c * (q + b), h * .97, z * (q + b))]; s.trunk(P, (.05, .042, .02) if not far else (.07, .05, .03), 3, 'culm', (0, .5)) if not far else s.trunk([P[0], P[2]], (.07, .03), 3, 'culm', (0, .5))
        for k in range(1 if far else 2): f = (.80, .50)[k] if not far else .72; p = np.array(P[1]) * (1 - f) + np.array(P[2]) * f if f > .55 else np.array(P[1]) * .9 + np.array(P[2]) * .1; w = 2.3 if far else 1.75; s.card(p + np.array((c * .3, .25, z * .3)), (c + r.uniform(-.7, .7), .15, z + r.uniform(-.7, .7)), w, w * 1.45, 'bamboo', (.35, .8), r.uniform(-18, 18), (0, 2.6, 0))
    for i in range(3 if far else 7): a = math.radians(i * 51 + 20); w = 2.4 if far else 1.7; s.card((.5 * math.cos(a), 4.7 + .25 * i * (0 if far else 1) * .5, .5 * math.sin(a)), (math.cos(a), .3, math.sin(a)), w, w * 1.45, 'bamboo', (.45, .9), r.uniform(-25, 25), (0, 2.6, 0))
    return s


def crown(s, r, mid, rx, ry, n, w, name, sway=.35, low=-.45):
    g = 2.39996
    for i in range(n): y = 1 - (i + .5) / n * (1 - low); q = math.sqrt(max(0, 1 - y * y)); a = i * g + r.uniform(-.2, .2); d = np.array((math.cos(a) * q, y, math.sin(a) * q)); k = r.uniform(.70, .92); s.card(np.array(mid) + d * (rx, ry, rx) * k, d + np.array((r.uniform(-.5, .5), r.uniform(-.1, .4), r.uniform(-.5, .5))), w * r.uniform(.85, 1.12), w * r.uniform(.8, 1.0), name, sway, r.uniform(0, 360), np.array(mid) - (0, ry * .6, 0))


HEADS = ((1.55, 4.05, .45, 1.32), (-.35, 4.35, 1.60, 1.22), (-1.70, 3.95, -.30, 1.30), (.30, 4.45, -1.60, 1.25), (.10, 5.25, .10, 1.42), (1.35, 4.95, -1.00, .85), (-1.05, 5.10, .75, .90))          # x, y, z, how wide


def tree(seed, far):
    """five leafy heads and two small ones on four branches, with sky between them: seen against the sky it is a tree and no ball"""
    r = np.random.default_rng(seed); s = Plant(); s.trunk([(0, 0, 0), (.08, 1.5, .03), (.02, 3.0, 0)] if not far else [(0, 0, 0), (.05, 4.3, 0)], (.27, .20, .15) if not far else (.25, .10), 3 if far else 6, 'bark', (0, .05))
    if not far:
        for i in range(4): x, y, z, w = HEADS[i]; s.trunk([(.03, 2.3 + .12 * i, 0), (x * .85, y - .1, z * .85)], (.12, .04), 4, 'bark', (0, .2), (.3, .7))
    g = 2.39996; light = np.array((0, 3.3, 0))
    for i, (x, y, z, w) in enumerate(HEADS):
        n = 8 if w > 1 else 4; mid = np.array((x, y, z))
        if far:
            for k in range(2 if w > 1 else 1): q = math.radians(i * 47 + k * 90); s.card(mid, (math.sin(q), .12, math.cos(q)), w * 2.35, w * 2.1, 'neem', .35, i * 70, light)          # (two pictures across each other: one always looks at you)
            continue
        for k in range(n):
            h = 1 - (k + .5) / n * 1.55; q = math.sqrt(max(0, 1 - h * h)); a = k * g + i * 1.3 + r.uniform(-.2, .2); d = np.array((math.cos(a) * q, h, math.sin(a) * q)); rim = k % 3 == 2          # (every third leaf picture stands across: it makes the ragged edge)
            face = d + r.uniform(-.45, .45, 3) if not rim else np.cross(d, (r.uniform(-1, 1), r.uniform(.2, 1), r.uniform(-1, 1))); c = w * 1.30 * r.uniform(.88, 1.12); s.card(mid + d * w * .58 * (1, .85, 1), face, c, c * r.uniform(.85, 1.0), 'neem', .35, r.uniform(0, 360), light)
    return s


def figtop(seed, far):
    r = np.random.default_rng(seed); s = Plant(); crown(s, r, (0, 6.0, 0), 5.3, 2.25, 22 if far else 72, 4.2 if far else 2.9, 'fig', .28, -.30)
    for i in range(3 if far else 9): a = i * 2.4; q = 1.8 + .33 * i; L = r.uniform(2.0, 3.4); s.card((q * math.cos(a), 5.2 - L / 2, q * math.sin(a)), (math.sin(a), 0, -math.cos(a)), 1.0, L, 'roots', (.5, 0))
    return s


def tufts(name, w, h, spots, wind):
    s = Plant()
    for x, z, a, k in spots: s.card((x, h * k / 2, z), (math.sin(math.radians(a)), 0, math.cos(math.radians(a))), w * k, h * k, name, (0, wind))
    return s


def lotus():
    s = Plant(); k = .30
    for x, z, a, y in ((0, 0, 20, .03), (.95, .5, 110, .045)): s.card((x, y, z), (0, 1, 0), 1.5, 1.5, 'pads', .02, a)
    for a in (0, 90): s.card((.15, .27, .35), (math.sin(math.radians(a)), 0, math.cos(math.radians(a))), .32, .54, 'bud', (0, .1))
    return s


def all_plants():
    P = dict(palm=[palm(7.2, .75, 3, f) for f in (0, 1)], palm_tall=[palm(9.8, 1.35, 8, f) for f in (0, 1)], banana_plant=[banana(4, f) for f in (0, 1)], bamboo=[bamboo(6, f) for f in (0, 1)], tree=[tree(9, f) for f in (0, 1)], banyan_top=[figtop(12, f) for f in (0, 1)])
    rice = [(0, z, r_, 1) for z, r_ in ((-1.0, 3), (-.35, -4), (.35, 2), (1.0, -3))] + [(-.7, 0, 88, .95), (.7, 0, 92, 1.0)]; P['rice'] = [tufts('rice', 2.7, .95, rice, .5)] * 2; P['reeds'] = [tufts('reeds', 1.5, 2.0, c, .55) for c in (((-.55, .08, 12, .92), (.58, -.1, -9, 1.0), (.02, .5, 78, .86), (-.12, -.48, 101, .8), (.1, .02, 45, .74)), ((-.5, .1, 12, .95), (.55, -.1, -9, 1.0), (.0, .1, 85, .9)))]; P['grass'] = [tufts('grass', 1.35, .85, ((0, 0, 10, 1), (0, .05, 72, .9), (.05, 0, 131, .95)), .5)] * 2; P['lotus'] = [lotus()] * 2; P['flowers'] = [tufts('flowers', 1.25, .62, ((0, 0, 15, 1), (0, .06, 80, .92), (.05, 0, 140, .96)), .45)] * 2; return P


def main(work, *rest):
    im = paint(); im.save(os.path.join(work, 'plants.png')); os.makedirs(os.path.join(work, 'things'), exist_ok=True)
    for n, (a, b) in all_plants().items(): d = {}; [d.update({k + '_' + q: v for q, v in zip('pnuts', f.save())}) for k, f in (('near', a), ('far', b))]; np.savez_compressed(os.path.join(work, 'things', n + '.npz'), boxes=np.zeros((0, 6), np.float32), **d); print('PLANT %-12s near %3d far %3d triangles, %.1f m' % (n, len(d['near_t']), len(d['far_t']), d['near_p'][:, 1].max())); [look(os.path.join(work, 'things'), n, os.path.join(work, 'look_' + n), views=((-32, 6), (38, 25), (160, 6)), pic=os.path.join(work, 'plants.png'), px=(420, 420)) for w in rest if w == n or w == 'look']


if __name__ == '__main__': main(*sys.argv[1:])
