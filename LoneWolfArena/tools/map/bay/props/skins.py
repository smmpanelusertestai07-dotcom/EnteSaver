"""MONSOON BAY, the things: the skins (old plaster, brick, planks, tin, steel ...) their pictures are baked from. All made here
from noise and drawn strokes: no photo, no font, no borrowed picture.
Each skin is a square that tiles, SIZE metres wide: colour (0 to 1, as seen) and how much of it is paint (alpha: 1 = takes the
colour of the part it lies on, 0 = keeps its own). python3 skins.py <folder> writes them as PNG for a look."""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw

N = 1024
SIZE = dict(plaster=4.0, brick=2.4, planks=1.92, wood=2.0, tin=2.0, trough=2.0, tile=2.4, steel=2.0, rust=2.0, stone=3.2, concrete=3.0, jute=1.0,
            cloth=2.0, bark=1.6, glass=1.6, rubber=1.0, chilli=1.5, thatch=1.6, soil=2.0, plain=2.0)
_f = {}


def noise(beta, seed, fmin=1.0, fmax=None, along=1.0, down=1.0):
    """soft noise that tiles, mean 0, spread 1; along / down > 1 stretch it that way"""
    k = (beta, seed, fmin, fmax, along, down)
    if k not in _f:
        r = np.random.default_rng(seed); q = np.fft.fftfreq(N, 1.0 / N); fx, fy = np.meshgrid(q, q); f = np.hypot(fx * along, fy * down)
        with np.errstate(divide='ignore'): amp = np.where(f > 0, f ** -beta, 0.0)
        amp[f < fmin] = 0
        if fmax: amp *= np.exp(-(f / fmax) ** 2)
        a = np.fft.ifft2(np.fft.fft2(r.standard_normal((N, N))) * amp).real; _f[k] = ((a - a.mean()) / a.std()).astype(np.float32)
    return _f[k]


def step(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def blur(a, s): q = np.fft.fftfreq(N); fx, fy = np.meshgrid(q, q); return np.fft.ifft2(np.fft.fft2(a) * np.exp(-2 * (math.pi * s) ** 2 * (fx ** 2 + fy ** 2))).real
def lay(c, col, k): k = np.clip(k, 0, 1)[..., None]; return c * (1 - k) + np.asarray(col, float) * k
def tone(c, k): return c * np.asarray(k)[..., None]
def full(col): return np.ones((N, N, 3)) * np.asarray(col, float)
def relief(h, k=1.0): return 1 + k * (np.roll(h, -1, 0) - np.roll(h, 1, 0)) + 0.35 * k * (np.roll(h, -1, 1) - np.roll(h, 1, 1))     # lit from above
def cavity(h, s, k): return 1 + k * np.minimum(h - blur(h, s), 0)
Y, X = np.mgrid[0:N, 0:N].astype(np.float32)


def flakes(seed, share, big=8, fine=90):
    """where old paint has come off, 0 to 1: ragged, lying together"""
    n = noise(1.25, seed, big, fine) + 0.35 * noise(0.8, seed + 1, 40, 200) + 0.55 * noise(1.4, seed + 2, 2, 8); lim = np.quantile(n, 1 - share); return step(lim - 0.02, lim + 0.10, n)


def coat(c, under, gone, thick=0.55):
    """paint on `under`; `gone` = where it has come off. The edge of the paint is a small step: a light lip, a dark line"""
    r = relief(-blur(gone, 0.8), thick); c = tone(c, np.where(gone < 0.5, r, 1)); d = np.clip(blur(gone, 2.4) - gone, 0, 1) * (gone < 0.4); c = lay(c, c * 0.72 if False else (0.55, 0.49, 0.42), d * 0.35)
    g = gone[..., None]; return c * (1 - g) + tone(under, 1 - 0.22 * np.clip(1 - blur(gone, 5), 0, 1)) * g, 1 - gone


def bricks(cols, rows, seed, wild=1.0, tones=((0.60, 0.33, 0.25), (0.66, 0.40, 0.30), (0.52, 0.29, 0.23), (0.70, 0.47, 0.35))):
    r = np.random.default_rng(seed); w, h = N / cols, N / rows; wob = 1.6 * noise(1.2, seed + 1, 20, 160) * wild; y = (Y + wob) % N; row = (y // h).astype(int) % rows
    x = (X + 1.6 * noise(1.2, seed + 2, 20, 160) * wild + (row % 2) * w / 2 + r.uniform(-.06, .06, rows)[row] * w) % N; col = (x // w).astype(int) % cols; j = max(1.6, 0.085 * h)
    dx, dy = np.minimum(x % w, w - x % w), np.minimum(y % h, h - y % h); e = np.minimum(dx, dy); body = step(j * 0.55, j * 1.7, e + 0.6 * noise(0.9, seed + 3, 30, 300))
    k = r.integers(0, len(tones), (rows, cols))[row, col]; c = np.asarray(tones)[k] * (0.86 + 0.28 * r.random((rows, cols))[row, col])[..., None]; burnt = r.random((rows, cols))[row, col] > 0.93; c = np.where(burnt[..., None], c * 0.62, c)
    high = r.random((rows, cols))[row, col] * 0.35 + 0.8; hgt = body * high + 0.10 * noise(0.9, seed + 4, 20, 260); c = tone(c, 1 + 0.07 * noise(1.0, seed + 5, 8, 200)); c = lay(full((0.64, 0.59, 0.51)) * (1 + 0.06 * noise(1, seed + 6, 10, 240))[..., None], (0, 0, 0), body * 0) * (1 - body[..., None]) + c * body[..., None]
    c = tone(c, np.clip(relief(hgt, 0.42) * cavity(hgt, 3, 0.35), 0.35, 1.5)); return lay(c, (0.80, 0.77, 0.70), step(1.4, 2.6, noise(1.3, seed + 7, 5, 70)) * 0.35), hgt


def boards(n, seed, own=((0.52, 0.42, 0.32), (0.46, 0.38, 0.30), (0.58, 0.48, 0.37), (0.42, 0.36, 0.30)), gap=2.6):
    """n boards side by side, the grain along v; -> colour, height, the number of each pixel's board"""
    r = np.random.default_rng(seed); w = N / n; b = (X // w).astype(int) % n; dx = np.minimum(X % w, w - X % w); g = noise(1.0, seed, 4, 260, along=1.0, down=11.0); g2 = noise(1.4, seed + 1, 2, 60, down=5.0); shift = r.integers(0, N, n)[b]
    g, g2 = g[(Y.astype(int) + shift) % N, X.astype(int)], g2[(Y.astype(int) + shift) % N, X.astype(int)]; c = np.asarray(own)[r.integers(0, len(own), n)[b]] * (0.88 + 0.24 * r.random(n)[b] + 0.11 * g + 0.06 * g2)[..., None]
    crack = step(1.7, 2.7, g); c = tone(c, 1 - 0.5 * crack); hgt = step(gap * 0.4, gap * 1.6, dx) * (1 + 0.10 * r.random(n)[b]) - 0.2 * crack + 0.05 * g
    c = tone(c, (1 - 0.68 * step(gap * 1.5, gap * 0.3, dx)) * np.clip(relief(hgt, 0.12), 0.7, 1.3) * (1 + 0.14 * np.exp(-((dx - gap * 2.0) / 1.6) ** 2)))
    for _ in range(n):
        kx, ky = (r.integers(0, n) + r.uniform(.3, .7)) * w, r.uniform(0, N); d = np.hypot((X - kx) * 1.6, ((Y - ky + N / 2) % N - N / 2) * 0.7); c = tone(c, 1 - 0.42 * step(8, 2, d) - 0.10 * np.exp(-((d - 11) / 2.5) ** 2))
    return c, hgt, b


def nails(c, xs, ys, r=2.4):
    for x in xs:
        for y in ys: d = np.hypot((X - x + N / 2) % N - N / 2, (Y - y + N / 2) % N - N / 2); run = np.exp(-(((X - x) / 3.0) ** 2)) * step(46, 0, (Y - y) % N); c = lay(c, (0.36, 0.22, 0.14), run * 0.30); c = lay(c, (0.24, 0.20, 0.18), step(r + 1, r - 1, d) * 0.9); c = tone(c, 1 + 0.25 * np.exp(-((np.hypot(X - x, Y - y + 2) - r - 1) / 1.2) ** 2))
    return c


def rusty(seed, dark=1.0):
    n, m = noise(1.3, seed, 3, 120), noise(0.8, seed + 1, 20, 300); c = full((0.42, 0.26, 0.17)) * dark; c = lay(c, np.array((0.56, 0.33, 0.18)) * dark, step(-0.2, 1.4, n)); c = lay(c, np.array((0.28, 0.19, 0.15)) * dark, step(0.5, 1.8, -n + 0.4 * m)); return tone(c, 1 + 0.10 * m)


def make(name):
    """-> (colour N x N x 3, paint N x N), rows from the top"""
    one = np.ones((N, N))
    if name == 'brick': c, _ = bricks(10, 30, 11); return lay(c, (0.33, 0.36, 0.24), step(1.0, 2.6, noise(1.5, 17, 2, 40)) * 0.35), one * 0
    if name == 'plaster':
        c = tone(full(0.93), 1 + 0.050 * noise(1.7, 21, 1, 40) + 0.022 * noise(0.9, 22, 20, 260)); hair = np.abs(noise(1.5, 23, 3, 60)); c = tone(c, 1 - 0.42 * step(0.030, 0.006, hair) * step(0.4, 1.3, noise(1.5, 24, 2, 8))); c = lay(c, (0.80, 0.78, 0.66), step(0.5, 2.2, noise(1.6, 25, 2, 30)) * 0.4)
        b, _ = bricks(17, 50, 26); raw = tone(full((0.66, 0.59, 0.49)), 1 + 0.09 * noise(1.0, 27, 8, 260)); deep = flakes(28, 0.022, 5, 60); wide = np.maximum(flakes(28, 0.046, 5, 60), flakes(33, 0.003, 14, 120)); c, a = coat(c, raw, wide, 0.9); c, a2 = coat(c, tone(b, 0.95), deep, 1.2); return c, a * a2
    if name == 'planks':
        c, h, b = boards(12, 41); c = nails(c, [(i + s) * N / 12 for i in range(12) for s in (.28, .72)], (60, 572)); p = tone(full(0.90), (1 + 0.05 * noise(1.0, 43, 6, 200, down=5.0)) * (1 - 0.6 * step(3.6, 0.8, np.minimum(X % (N / 12), N / 12 - X % (N / 12)))) * np.clip(relief(h, 0.10), .8, 1.2) * (0.95 + 0.10 * np.random.default_rng(5).random(12)[b]))
        n = noise(1.1, 44, 4, 160, down=4.5) + 0.5 * noise(1.5, 45, 2, 10); gone = step(np.quantile(n, 0.76), np.quantile(n, 0.80), n); return coat(p, c, gone, 0.5)
    if name == 'wood': c, h, b = boards(6, 51, gap=2.0); return nails(c, [(i + .5) * N / 6 for i in range(6)], (40, 552), 3.0), one * 0
    if name in ('tin', 'trough'):          # (a large roof has wide waves: they are still seen from the ground)
        k = 20 if name == 'tin' else 10; w = np.cos(X / N * 2 * math.pi * k); s = np.sin(X / N * 2 * math.pi * k); lit = 0.80 + 0.12 * w + 0.14 * s; c = tone(full((0.90, 0.92, 0.92)), lit * (1 + 0.05 * noise(1.4, 61, 2, 40) + 0.03 * noise(0.8, 62, 20, 200, down=8)))
        lap = np.minimum(Y % 512, 512 - Y % 512); c = tone(c, 1 - 0.45 * np.exp(-(((Y % 512) - 5) / 4.0) ** 2) + 0.14 * np.exp(-(((Y % 512) - 508) / 4.0) ** 2)); n = noise(1.2, 63, 3, 120, down=2.2) + 1.1 * step(60, 0, lap) + 0.35 * w; gone = step(np.quantile(n, 0.80), np.quantile(n, 0.90), n); return coat(c, tone(rusty(64), 0.62 + 0.5 * lit), gone, 0.25)
    if name == 'tile':
        r = np.random.default_rng(71); cols, rows = 10, 8; w, h = N / cols, N / rows; row = (Y // h).astype(int); x = (X + (row % 2) * w / 2) % N; q = (x % w) / w * 2 - 1; t = (Y % h) / h; col = (x // w).astype(int); base = np.asarray(((0.58, 0.31, 0.22), (0.64, 0.37, 0.26), (0.50, 0.28, 0.22), (0.55, 0.36, 0.28)))[r.integers(0, 4, (rows, cols))[row, col]] * (0.86 + 0.26 * r.random((rows, cols))[row, col])[..., None]
        lip = step(0.93 - 0.10 * q * q, 0.97 - 0.10 * q * q, t); c = tone(base, (0.72 + 0.42 * t) * (1 - 0.30 * q ** 4) * (1 - 0.62 * lip) * (1 + 0.10 * np.cos(q * math.pi) + 0.16 * np.exp(-((t - 0.88 + 0.1 * q * q) / 0.035) ** 2))); c = tone(c, 1 + 0.07 * noise(1.0, 72, 6, 220)); c = lay(c, (0.30, 0.34, 0.22), step(0.6, 2.2, noise(1.3, 73, 3, 80)) * 0.55); return lay(c, (0.62, 0.60, 0.52), step(1.4, 2.4, noise(1.2, 74, 8, 120)) * 0.4), one * 0
    if name == 'steel':
        c = tone(full(0.90), 1 + 0.045 * noise(1.6, 81, 1, 30) + 0.02 * noise(0.8, 82, 20, 200, down=6)); n = noise(1.15, 83, 6, 170) + 0.6 * noise(1.5, 84, 2, 9); gone = step(np.quantile(n, 0.950), np.quantile(n, 0.968), n); run = step(1.3, 2.8, noise(0.9, 85, 6, 120, down=13)); c = lay(c, (0.60, 0.38, 0.22), run * 0.42); c, a = coat(c, rusty(86), gone, 0.7); halo = np.clip(blur(gone, 6) * 2.2, 0, 1) * (1 - gone); return lay(c, (0.62, 0.40, 0.24), halo * 0.35), a * (1 - 0.5 * halo)
    if name == 'rust': return rusty(91), one * 0
    if name == 'stone':
        c, h = bricks(6, 9, 101, 2.2, ((0.62, 0.60, 0.53), (0.56, 0.55, 0.50), (0.67, 0.63, 0.55), (0.52, 0.53, 0.47))); c = tone(c, 1 + 0.10 * noise(1.1, 102, 6, 200)); return lay(c, (0.34, 0.39, 0.25), step(0.5, 2.0, noise(1.3, 103, 2, 60)) * 0.5), one * 0.25
    if name == 'concrete':
        c = tone(full((0.72, 0.71, 0.67)), 1 + 0.06 * noise(1.6, 111, 1, 40) + 0.05 * noise(0.7, 112, 30, 300)); pit = step(2.3, 2.9, noise(0.6, 113, 40, 240)); c = tone(c, 1 - 0.35 * pit); hair = np.abs(noise(1.6, 114, 3, 40)); c = tone(c, 1 - 0.38 * step(0.022, 0.005, hair) * step(0.6, 1.4, noise(1.5, 115, 2, 7))); return lay(c, (0.44, 0.47, 0.36), step(0.9, 2.2, noise(1.5, 116, 2, 30)) * 0.35), one * 0.35
    if name in ('jute', 'cloth'):
        k = 64 if name == 'jute' else 128; u, v = np.sin(X / N * math.pi * 2 * k), np.sin(Y / N * math.pi * 2 * k); weave = np.where((np.floor(X * k * 2 / N) + np.floor(Y * k * 2 / N)) % 2 > 0, np.abs(u), np.abs(v)); f = noise(1.6, 121, 2, 14, down=2.4); base = (0.70, 0.60, 0.43) if name == 'jute' else (0.92, 0.91, 0.87); c = tone(full(base), (0.80 + 0.22 * weave if name == 'jute' else 0.95 + 0.05 * weave) * (1 + 0.05 * f + 0.05 * noise(1.0, 122, 8, 200)) * np.clip(relief(f, 1.4 if name == 'cloth' else 0.9), .75, 1.25)); return lay(c, (0.42, 0.37, 0.28), step(0.9, 2.3, noise(1.4, 123, 2, 40)) * 0.30), one * (0.0 if name == 'jute' else 0.95)
    if name == 'bark': n = noise(1.0, 131, 5, 140, down=5.0); return tone(full((0.43, 0.36, 0.29)), np.clip(1 + 0.22 * n, .35, 1.6) * np.clip(relief(n, 0.35), .7, 1.4)), one * 0
    if name == 'glass': c = full((0.32, 0.40, 0.42)); c = lay(c, (0.62, 0.70, 0.70), step(0.45, 0.9, ((X + Y * 0.6) / N * 2) % 1) * 0.28); return lay(c, (0.52, 0.50, 0.42), step(0.2, 2.0, noise(1.5, 141, 2, 60)) * 0.42), one * 0
    if name == 'rubber': return tone(full((0.16, 0.16, 0.16)), 1 + 0.18 * noise(1.2, 151, 4, 160)), one * 0
    if name == 'soil': return tone(full((0.45, 0.38, 0.28)), 1 + 0.12 * noise(1.3, 161, 3, 200)), one * 0
    if name == 'thatch':
        im = Image.new('RGB', (N, N), (70, 58, 40)); d = ImageDraw.Draw(im); r = np.random.default_rng(171)
        for i in range(9000): x, y, l, s = r.uniform(0, N), i / 9000 * N, r.uniform(50, 130), r.uniform(-14, 14); t = r.uniform(0.55, 1.1); col = tuple(int(v * t) for v in ((168, 140, 92), (150, 128, 88), (186, 160, 110))[r.integers(0, 3)]); [d.line((x + ox, y + oy, x + s + ox, y + l + oy), fill=col, width=int(r.integers(2, 4))) for ox in (0, -N) for oy in (0, -N)]
        return np.asarray(im) / 255.0, one * 0
    if name == 'chilli':
        im = Image.new('RGB', (N, N), (96, 30, 24)); d = ImageDraw.Draw(im); r = np.random.default_rng(181)
        for i in range(5200):
            x, y, a, l = r.uniform(0, N), r.uniform(0, N), r.uniform(0, 6.28), r.uniform(34, 60); b, t = a + r.uniform(-.5, .5), r.uniform(0.62, 1.12); col = np.array(((176, 44, 32), (196, 62, 38), (150, 34, 30), (204, 86, 44))[r.choice(4, p=(.42, .3, .2, .08))]) * t
            for ox in (0, N, -N):
                for oy in (0, N, -N):
                    p = [(x + ox, y + oy), (x + ox + math.cos(a) * l * .5, y + oy + math.sin(a) * l * .5), (x + ox + math.cos(a) * l * .5 + math.cos(b) * l * .5, y + oy + math.sin(a) * l * .5 + math.sin(b) * l * .5)]
                    if min(q[0] for q in p) > N or max(q[0] for q in p) < 0 or min(q[1] for q in p) > N or max(q[1] for q in p) < 0: continue
                    d.line([(u + 3, v + 4) for u, v in p], fill=(66, 20, 18), width=11, joint='curve'); d.line(p, fill=tuple(int(v) for v in col), width=10, joint='curve'); d.line([(u - 1, v - 2) for u, v in p[:2]], fill=tuple(int(min(255, v * 1.35 + 14)) for v in col), width=3); d.line([p[0], (p[0][0] - math.cos(a) * 9, p[0][1] - math.sin(a) * 9)], fill=(120, 116, 62), width=4)
        return np.asarray(im) / 255.0, one * 0
    return tone(full(0.92), 1 + 0.04 * noise(1.5, 191, 1, 40)), one


def write(folder, names=None):
    os.makedirs(folder, exist_ok=True)
    for n in names or SIZE:
        p = os.path.join(folder, n + '.png')
        if not os.path.exists(p): c, a = make(n); Image.fromarray((np.clip(np.dstack([c, a]), 0, 1) * 255).astype('uint8')).save(p)


if __name__ == '__main__': write(sys.argv[1], sys.argv[2:] or None)
