"""COACH SHED: its two pictures, both made here from noise and drawn strokes (no photo, no font, no borrowed picture).

shed_atlas.png  1024, opaque: the bands of shedlib.BANDS. Nearly neutral and calm: soft patches, a few chips, no fine noise
                (it would flicker on a small screen). The colour of a thing is its corner colour.
shed_marks.png  1024 with alpha: painted numbers and letters, chalk, the line the flood left, rust, leaks, puddles, soft
                shade. White marks take the corner colour.
usage: python3 make_textures.py [out_dir]
"""
import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw

import shedlib as kit

N = 1024


def noise(h, w, beta, seed, fmin=1.0, fmax=None, along=1.0, down=1.0):
    """Soft noise that tiles; along / down > 1 stretch it that way. Mean 0, spread 1."""
    r = np.random.default_rng(seed)
    fx, fy = np.meshgrid(np.fft.fftfreq(w, 1.0 / w), np.fft.fftfreq(h, 1.0 / w))
    f = np.hypot(fx * along, fy * down)
    with np.errstate(divide="ignore"):
        amp = np.where(f > 0, f ** -beta, 0.0)
    amp[f < fmin] = 0
    if fmax:
        amp *= np.exp(-(f / fmax) ** 2)
    a = np.fft.ifft2(amp * (r.standard_normal((h, w)) + 1j * r.standard_normal((h, w)))).real
    return (a - a.mean()) / (a.std() + 1e-12)


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def soft(a, s):
    """A gentle blur (it wraps round)."""
    fx, fy = np.meshgrid(np.fft.fftfreq(a.shape[1]), np.fft.fftfreq(a.shape[0]))
    return np.fft.ifft2(np.fft.fft2(a) * np.exp(-2 * (math.pi * s) ** 2 * (fx ** 2 + fy ** 2))).real


def lay(base, colour, k):
    k = np.clip(k, 0, 1)[..., None]
    return base * (1 - k) + np.asarray(colour, float) * k


def grey(v):
    return np.repeat(np.asarray(v, float)[..., None], 3, -1)


def flaked(h, seed, share, near=0.0):
    """Where old paint has come off: a few ragged flakes that lie together, large calm fields between them; more where near is 1."""
    n = 0.92 * noise(h, N, 1.2, seed, 9, 60) + 0.40 * noise(h, N, 0.8, seed + 1, 30, 130)
    here = step(0.0, 1.3, noise(h, N, 1.2, seed + 2, 3, 12))
    lim = share + 1.0 * (1 - here) - 1.05 * near
    return step(lim, lim + 0.16, n)


# ------------------------------------------------------------------ the atlas' bands

def paint(h):
    v = np.linspace(0, 1, h)[:, None]
    a = 0.915 + 0.026 * noise(h, N, 1.6, 1, 2) + 0.015 * noise(h, N, 0.8, 2, 6, 60, down=9.0)
    edge = np.minimum(v, 1 - v)
    a = a * (1 - 0.10 * step(0.022, 0.0, edge))
    c = grey(a)
    chips = flaked(h, 3, 2.75, step(0.13, 0.0, edge))
    rim = soft(chips, 1.6) * (1 - chips)
    c = lay(c, (0.99, 0.985, 0.97), rim * 0.8)
    c = lay(c, (0.52, 0.43, 0.37), chips * 0.65)
    run = step(1.5, 3.0, noise(h, N, 0.8, 4, 10, 90, down=14.0)) * step(1.0, 0.3, v)
    return lay(c, (0.70, 0.62, 0.54), run * 0.40)


def plaster(h):
    a = 0.925 + 0.030 * noise(h, N, 1.7, 11, 2) + 0.012 * noise(h, N, 1.0, 12, 10, 70)
    c = grey(a)
    damp = step(0.7, 1.9, noise(h, N, 1.8, 13, 2))
    c = lay(c, (0.80, 0.79, 0.74), damp * 0.45)
    return lay(c, (0.76, 0.73, 0.67), flaked(h, 14, 2.15) * 0.7)


def planks(h):
    r = np.random.default_rng(21)
    out = np.zeros((h, N, 3))
    n = 4
    b = h // n
    for i in range(n):
        g = noise(b, N, 1.0, 30 + i, 2, 160, along=9.0, down=1.0)
        g2 = noise(b, N, 1.5, 40 + i, 1)
        a = 0.86 + 0.045 * g + 0.030 * g2 + r.uniform(-0.05, 0.05)
        x = np.arange(N)
        for k in range(2):                                 # a joint: two boards end to end, two nails on each side
            j = int(r.uniform(0.1, 0.9) * N / 2 + k * N / 2)
            side = (x > j) if k == 0 else (x <= j)
            a = a + np.where(side, 0.02, -0.02)[None] * r.choice([-1, 1])
            a *= 1 - 0.55 * np.exp(-((x - j) / 1.6) ** 2)[None]
            for dx in (-9, 9):
                for yy in (0.24, 0.76):
                    d = np.hypot(x[None] - j - dx, np.arange(b)[:, None] - yy * b)
                    a *= 1 - 0.5 * step(2.6, 1.2, d)
        for _ in range(3):
            kx, ky = r.uniform(0, N), r.uniform(0.25, 0.75) * b
            dx = (x[None] - kx + N / 2) % N - N / 2
            d = np.hypot(dx / 2.2, np.arange(b)[:, None] - ky)
            a *= (1 - 0.30 * step(4.5, 1.0, d)) * (1 - 0.07 * np.exp(-((d - 6.5) / 1.6) ** 2))
        y = np.arange(b)[:, None]
        gap = np.minimum(y, b - 1 - y)
        a = a * (1 - 0.62 * step(2.2, 0.4, gap)) + 0.05 * np.exp(-((gap - 3.2) / 1.0) ** 2)
        out[i * b:(i + 1) * b] = a[..., None] * np.array([1.0, 0.985, 0.955])
    return out


def timber(h):
    a = 0.84 + 0.06 * noise(h, N, 1.0, 51, 2, 140, along=7.0) + 0.04 * noise(h, N, 1.6, 52, 1)
    crack = step(1.7, 2.6, noise(h, N, 0.9, 53, 6, 120, along=10.0))
    y = np.arange(h)[:, None]
    e = np.minimum(y, h - 1 - y)
    a = a * (1 - 0.45 * crack) * (1 - 0.35 * step(4, 0, e))
    return a[..., None] * np.array([1.0, 0.975, 0.935])


def endgrain(h):
    r = np.random.default_rng(61)
    out = np.zeros((h, N, 3))
    c = N // 16
    yy, xx = np.mgrid[0:h, 0:c].astype(float)
    wob = noise(h, N, 1.2, 62, 4, 60)
    for i in range(16):
        ox, oy = r.uniform(-0.6, 1.6) * c, r.uniform(0.9, 1.8) * h
        d = np.hypot(xx - ox, (yy - oy) * 1.1) + 1.4 * wob[:, i * c:(i + 1) * c]
        a = 0.84 + r.uniform(-0.06, 0.06) + 0.055 * np.sin(d * 0.95)
        t = np.arctan2(yy - h * 0.55, xx - c * 0.5)
        rr = np.hypot(xx - c * 0.5, yy - h * 0.55)
        for _ in range(3):
            q = r.uniform(-math.pi, math.pi)
            ln = r.uniform(12, 26)
            a *= 1 - 0.5 * np.exp(-(((t - q + math.pi) % (2 * math.pi) - math.pi) * rr / 1.1) ** 2) * step(ln, ln * 0.3, rr)
        e = np.minimum(np.minimum(xx, c - 1 - xx), np.minimum(yy, h - 1 - yy))
        a *= 1 - 0.55 * step(3.5, 0.3, e)
        out[:, i * c:(i + 1) * c] = a[..., None] * np.array([1.0, 0.97, 0.92])
    return out


def steel(h):
    a = 0.88 + 0.035 * noise(h, N, 1.5, 71, 2) + 0.020 * noise(h, N, 0.8, 72, 8, 150, along=8.0)
    grease = step(0.9, 2.0, noise(h, N, 1.6, 73, 3))
    c = lay(grey(a), (0.60, 0.58, 0.55), grease * 0.45)
    spots = step(2.1, 2.5, noise(h, N, 0.9, 74, 16, 120))
    return lay(c, (0.66, 0.52, 0.44), spots * 0.6)


def rust(h):
    k = np.clip(0.5 + 0.30 * noise(h, N, 1.2, 81, 3) + 0.12 * noise(h, N, 0.6, 82, 30, 160), 0, 1)
    c = grey(np.zeros((h, N))) + np.array([0.56, 0.44, 0.37]) * (1 - k)[..., None] + np.array([0.43, 0.34, 0.29]) * k[..., None]
    return lay(c, (0.70, 0.53, 0.38), step(1.6, 2.4, noise(h, N, 1.0, 83, 8)) * 0.6)


def tin(h):
    x = np.arange(N) / (N / 16.0)
    p = x - np.floor(x)
    prof = step(0.0, 0.18, p) - step(0.5, 0.68, p)                    # flat valley, sloping side, flat crown
    slope = np.gradient(soft(np.tile(prof, (4, 1)), 1.5)[0])
    a = 0.87 + 0.05 * (prof - 0.5) + 1.7 * slope
    a = np.repeat(a[None], h, 0) + 0.022 * noise(h, N, 1.6, 91, 2)
    c = grey(a)
    return lay(c, (0.72, 0.58, 0.47), step(1.0, 2.3, noise(h, N, 1.7, 92, 2)) * 0.40)


def concrete(h):
    a = 0.89 + 0.026 * noise(h, N, 1.5, 101, 2) + 0.016 * noise(h, N, 0.5, 102, 40, 200)
    pits = step(2.3, 2.6, noise(h, N, 0.7, 103, 20, 160))
    return lay(grey(a), (0.62, 0.60, 0.56), pits * 0.6)


def kerb(h):
    c = concrete(h)
    y, x = np.mgrid[0:h, 0:N].astype(float)
    dx = (x + 0.5) % 64 - 32                                             # a stud every quarter of a metre
    d = np.hypot(dx / 12.5, (y - h * 0.50) / 6.4)
    c = lay(c, (0.55, 0.53, 0.49), step(1.42, 1.05, d) * 0.75)
    c = lay(c, (1.0, 0.99, 0.96), step(1.0, 0.80, d))
    c = lay(c, (0.84, 0.82, 0.78), step(0.72, 0.60, d) * 0.55)
    return lay(c, (0.72, 0.69, 0.63), step(0.7, 1.8, noise(h, N, 1.4, 105, 3)) * 0.35)


def edge(h):
    n = noise(h, N, 1.0, 111, 5, 120, along=1.0, down=0.4)
    c = grey(0.97 + 0.02 * noise(h, N, 1.2, 112, 3))
    c = lay(c, (0.68, 0.63, 0.57), step(0.55, 1.05, n) * 0.70)
    return lay(c, (1.0, 1.0, 1.0), step(-0.9, -1.6, n))


def jute(h):
    y, x = np.mgrid[0:h, 0:N].astype(float)
    a = 0.86 + 0.045 * np.sin(x * math.pi / 4) * np.sign(np.sin(y * math.pi / 4)) + 0.03 * noise(h, N, 1.3, 121, 3)
    return a[..., None] * np.array([1.0, 0.98, 0.93])


def glass(h):
    r = np.random.default_rng(131)
    out = np.zeros((h, N, 3))
    w = N // 8
    yy, xx = np.mgrid[0:h, 0:w].astype(float)
    n = noise(h, N, 1.6, 132, 2)
    for i in range(8):
        a = 0.95 - 0.10 * step(0.55, 1.0, yy / h) + r.uniform(-0.05, 0.03) + 0.018 * n[:, i * w:(i + 1) * w]
        c = a[..., None] * np.array([0.98, 1.0, 0.985])
        if i in (2, 7):
            c = c * np.array([0.86, 0.93, 0.92])                      # a newer, greener pane
        e = np.minimum(xx, w - 1 - xx)
        c = lay(c, (0.42, 0.44, 0.43), step(3.6, 2.2, e))
        out[:, i * w:(i + 1) * w] = c
    return out


BANDS = dict(paint=paint, plaster=plaster, planks=planks, timber=timber, endgrain=endgrain, steel=steel, rust=rust, tin=tin,
             concrete=concrete, kerb=kerb, edge=edge, jute=jute, glass=glass, flat=lambda h: np.ones((h, N, 3)))


def atlas():
    img = np.zeros((N, N, 3))
    for name, (y, h, _, _) in kit.BANDS.items():
        img[y:y + h] = np.clip(BANDS[name](h), 0, 1)
    return img


# ------------------------------------------------------------------ the marks

# Letters as a sign painter's strokes on a field 6 wide and 10 high (from the top left). An arc: ("o", x, y, rx, ry, from, to).
STROKES = {
    "A": [[(0.9, 9.2), (3, 0.9), (5.1, 9.2)], [(1.7, 6.3), (4.3, 6.3)]],
    "B": [[(1, 0.9), (1, 9.1)], ("p", 1, 0.9, 4.6, 4.8), ("p", 1, 4.8, 5.1, 9.1)],
    "C": [("o", 3.1, 5, 2.2, 4.1, 45, 315)],
    "D": [[(1, 0.9), (1, 9.1)], ("p", 1, 0.9, 5.1, 9.1)],
    "E": [[(5, 0.9), (1, 0.9), (1, 9.1), (5, 9.1)], [(1, 4.9), (4.3, 4.9)]],
    "F": [[(5, 0.9), (1, 0.9), (1, 9.2)], [(1, 5.0), (4.3, 5.0)]],
    "G": [("o", 3.1, 5, 2.2, 4.1, 45, 330), [(3.4, 5.6), (5.1, 5.6), (5.1, 8.4)]],
    "H": [[(1, 0.9), (1, 9.1)], [(5, 0.9), (5, 9.1)], [(1, 5), (5, 5)]],
    "I": [[(3, 0.9), (3, 9.1)]],
    "K": [[(1, 0.9), (1, 9.1)], [(5, 0.9), (1.2, 5.4)], [(2.5, 4.2), (5.1, 9.1)]],
    "L": [[(1.1, 0.9), (1.1, 9.1), (5, 9.1)]],
    "M": [[(0.5, 9.1), (0.5, 0.9), (3, 5.8), (5.5, 0.9), (5.5, 9.1)]],
    "N": [[(1, 9.1), (1, 0.9), (5, 9.1), (5, 0.9)]],
    "O": [("o", 3, 5, 2.1, 4.1, 0, 360)],
    "P": [[(1, 0.9), (1, 9.2)], ("p", 1, 0.9, 5.0, 5.4)],
    "R": [[(1, 0.9), (1, 9.1)], ("p", 1, 0.9, 5.0, 5.2), [(2.6, 5.2), (5.1, 9.1)]],
    "S": [("o", 3, 2.95, 1.95, 2.05, 330, 90), ("o", 3, 7.05, 2.05, 2.05, 270, 510)],
    "T": [[(0.7, 0.9), (5.3, 0.9)], [(3, 0.9), (3, 9.1)]],
    "U": [[(1, 0.9), (1, 6.6)], [(5, 0.9), (5, 6.6)], ("o", 3, 6.6, 2.0, 2.5, 0, 180)],
    "V": [[(0.9, 0.9), (3, 9.1), (5.1, 0.9)]],
    "W": [[(0.3, 0.9), (1.55, 9.1), (3, 3.2), (4.45, 9.1), (5.7, 0.9)]],
    "Y": [[(0.9, 0.9), (3, 4.9), (5.1, 0.9)], [(3, 4.9), (3, 9.1)]],
    "0": [("o", 3, 5, 2.1, 4.1, 0, 360)],
    "1": [[(1.6, 2.6), (3.3, 0.9), (3.3, 9.1)], [(1.6, 9.1), (5.0, 9.1)]],
    "2": [("o", 3, 3.1, 2.05, 2.2, 165, 395), [(4.68, 4.5), (1.0, 9.1), (5.2, 9.1)]],
    "3": [("o", 2.8, 2.95, 1.95, 2.05, 212, 450), ("o", 2.8, 7.05, 2.15, 2.05, 270, 510)],
    "4": [[(4.1, 9.1), (4.1, 0.9), (0.8, 6.6), (5.3, 6.6)]],
    "5": [[(4.9, 0.9), (1.4, 0.9), (1.2, 4.6)], ("o", 2.9, 6.5, 2.15, 2.6, 215, 510)],
    "6": [("o", 3, 6.7, 2.05, 2.4, 0, 360), [(1.0, 6.4), (1.5, 3.2), (4.2, 0.9)]],
    "7": [[(0.9, 0.9), (5.1, 0.9), (2.4, 9.1)]],
    "8": [("o", 3, 2.9, 1.75, 2.0, 0, 360), ("o", 3, 7.0, 2.1, 2.15, 0, 360)],
    "9": [("o", 3, 3.3, 2.05, 2.4, 0, 360), [(5.0, 3.6), (4.5, 6.8), (1.8, 9.1)]],
}


def strokes(d, glyph, x, y, w, h, thick, fill):
    """Draws a letter into the field x, y, w, h with a round brush."""
    sx, sy = w / 6.0, h / 10.0
    for s in STROKES[glyph]:
        if isinstance(s, tuple) and s[0] == "o":
            _, cx, cy, rx, ry, a, b = s
            pts = [(cx + rx * math.cos(math.radians(t)), cy + ry * math.sin(math.radians(t))) for t in np.linspace(a, b, 40)]
        elif isinstance(s, tuple):                     # a bowl: out, round, back
            _, x0, y0, x1, y1 = s
            ry = (y1 - y0) / 2
            rx = min(x1 - x0 - 0.6, 2.6)
            pts = [(x0, y0), (x1 - rx, y0)] + [(x1 - rx + rx * math.sin(t), y0 + ry - ry * math.cos(t)) for t in np.linspace(0, math.pi, 24)] + [(x0, y1)]
        else:
            pts = s
        pts = [(x + p * sx, y + q * sy) for p, q in pts]
        d.line(pts, fill=fill, width=int(round(thick)), joint="curve")
        for p, q in pts if len(pts) < 8 else (pts[0], pts[-1]):
            r = thick / 2 - 0.5
            d.ellipse((p - r, q - r, p + r, q + r), fill=fill)


def drawn(w, h, fn, ss=4):
    im = Image.new("L", (w * ss, h * ss), 0)
    fn(ImageDraw.Draw(im), ss)
    return np.asarray(im.resize((w, h), Image.LANCZOS)).astype(float) / 255.0


def brushed(a, seed, wear=0.5, ragged=1.0):
    """An even drawn shape gets the edge and the worn spots of old paint."""
    h, w = a.shape
    n = noise(h, w, 0.9, seed, 6, 90)
    m = noise(h, w, 1.3, seed + 1, 3)
    b = step(0.36, 0.64, soft(np.pad(a, 8), 1.2)[8:-8, 8:-8] + 0.07 * ragged * n)
    return b * (1 - wear * step(1.5, 1.9, 0.45 * n + 0.95 * m)) * (0.95 + 0.05 * np.clip(m, -1, 1))


def marks():
    rgb = np.ones((N, N, 3)) * 0.5
    al = np.zeros((N, N))

    def put(cell, alpha, colour):
        x, y, w, h = kit.MARK_CELLS[cell] if isinstance(cell, str) else cell
        rgb[y:y + h, x:x + w] = colour
        al[y:y + h, x:x + w] = np.clip(alpha, 0, 1)

    # the two big numbers: light strokes with a darker painted shade to the lower left
    for name, g, seed in (("one", "1", 200), ("two", "2", 210)):
        _, _, w, h = kit.MARK_CELLS[name]
        body = drawn(w, h, lambda d, s, g=g: strokes(d, g, 26 * s, 12 * s, (w - 40) * s, (h - 34) * s, 60 * s, 255))
        shade = drawn(w, h, lambda d, s, g=g: [strokes(d, g, (26 - k) * s, (12 + k) * s, (w - 40) * s, (h - 34) * s, 60 * s, 255) for k in range(0, 15, 2)])
        body, shade = brushed(body, seed, 0.45), brushed(shade, seed + 5, 0.35)
        c = np.ones((h, w, 3)) * 0.30
        c = lay(c, (1, 1, 1), body)
        put(name, np.maximum(body, shade), c)
    for i, g in enumerate(kit.GLYPHS):
        cell = ((i % 16) * 64, kit.GLYPH_ROW + (i // 16) * 96, 64, 96)
        a = drawn(64, 96, lambda d, s, g=g: strokes(d, g, 9 * s, 8 * s, 46 * s, 80 * s, (10.5 if g in "MW" else 13.5) * s, 255))
        put(cell, brushed(a, 300 + i, 0.35, 0.8), (1, 1, 1))

    # puddles: the floor is dark where it is wet; on the water long soft streaks of the roof's light
    for name, seed in (("puddle_a", 400), ("puddle_b", 410)):
        _, _, w, h = kit.MARK_CELLS[name]
        y, x = np.mgrid[0:h, 0:w]
        d = np.hypot((x - w / 2) / (w / 2), (y - h / 2) / (h / 2))
        f = 1.0 - d + 0.15 * noise(h, w, 2.2, seed, 1.5, 6)
        lim = step(0.98, 0.70, np.maximum(np.abs(x - w / 2) / (w / 2), np.abs(y - h / 2) / (h / 2)))
        wet, water = step(0.09, 0.27, f) * lim, step(0.25, 0.28, f) * lim
        rim = water * step(0.36, 0.29, f)
        c = np.ones((h, w, 3)) * np.array([0.25, 0.27, 0.26])
        c = lay(c, (0.33, 0.39, 0.39), water)
        c = lay(c, (0.74, 0.79, 0.77), water * step(0.25, 1.5, noise(h, w, 1.8, seed + 1, 1.2, along=5.0)) * 0.75)
        c = lay(c, (0.62, 0.66, 0.64), rim * 0.5)
        put(name, 0.40 * wet * (1 - water) + 0.66 * water, c)

    def blob(size, inner):
        y, x = np.mgrid[0:size, 0:size]
        d = np.hypot(x - (size - 1) / 2, y - (size - 1) / 2) / (size / 2)
        return step(1.0, inner, d)

    s = 128
    y, x = np.mgrid[0:s, 0:s]
    q = np.hypot(np.maximum(np.abs(x - 63.5) - 12, 0), np.maximum(np.abs(y - 63.5) - 12, 0)) / 50.0
    put("shade", 0.80 * np.clip(1 - q, 0, 1) ** 1.7, (0.10, 0.13, 0.14))
    put("glowspot", blob(s, 0.0) ** 1.2, (1, 1, 1))
    put("oil", step(0.0, 0.35, blob(s, 0.2) - 0.42 + 0.14 * noise(s, s, 1.5, 420, 2)) * 0.62 * step(1.0, 0.8, np.hypot(x - 63.5, y - 63.5) / 64), (0.15, 0.14, 0.13))
    r = np.hypot(*(np.mgrid[0:64, 0:64] - 31.5))
    put("stud", step(27, 25, r), grey(0.86 + 0.14 * step(20, 16, r) - 0.30 * step(20, 21.5, r) * step(25, 22, r)))
    put("ring", step(30, 28, r) * step(20, 22, r), (1, 1, 1))
    put("arrow", brushed(drawn(128, 64, lambda d, s: [d.line([(12 * s, 32 * s), (92 * s, 32 * s)], fill=255, width=15 * s),
                                                      d.polygon([(76 * s, 8 * s), (120 * s, 32 * s), (76 * s, 56 * s)], fill=255)]), 430, 0.4), (1, 1, 1))

    def chalk(name, seed, fn):
        a = drawn(128, 64, fn)
        n = noise(64, 128, 0.4, seed, 8, 60)
        put(name, step(0.2, 0.7, a) * np.clip(0.62 + 0.30 * n, 0.05, 1), (1, 1, 1))

    def pen(d, s, pts, w=3.2):
        d.line([(p * s, q * s) for p, q in pts], fill=255, width=int(w * s), joint="curve")

    chalk("chalk_a", 440, lambda d, s: [pen(d, s, [(14 + 13 * i, 12), (11 + 13 * i, 52)]) for i in range(4)] + [pen(d, s, [(6, 46), (62, 16)])]
          + [pen(d, s, [(82 + 13 * i, 13), (80 + 13 * i, 51)]) for i in range(3)])
    chalk("chalk_b", 441, lambda d, s: [pen(d, s, [(10, 34), (24, 50), (52, 12)], 4)] + [pen(d, s, [(70, 14), (112, 50)]), pen(d, s, [(112, 14), (70, 50)])])
    chalk("chalk_c", 442, lambda d, s: [pen(d, s, [(34 + 22 * math.cos(t), 32 + 22 * math.sin(t)) for t in np.linspace(0, 6.5, 40)]),
                                        pen(d, s, [(20, 32), (120, 32), (106, 22)]), pen(d, s, [(120, 32), (106, 43)])])
    chalk("chalk_d", 443, lambda d, s: [pen(d, s, [(8, 54), (118, 54)]), pen(d, s, [(8, 44), (8, 62)]), pen(d, s, [(118, 44), (118, 62)]),
                                        strokes(d, "2", 34 * s, 8 * s, 22 * s, 36 * s, 3.4 * s, 255), strokes(d, "4", 64 * s, 8 * s, 22 * s, 36 * s, 3.4 * s, 255)])

    # the line the flood left: stained below, two sharp edges on top
    h = 128
    v = np.arange(h)[:, None] / (h - 1.0)
    w1 = 0.10 + 0.035 * noise(1, N, 1.5, 450, 1, 30)[0]
    w2 = 0.30 + 0.05 * noise(1, N, 1.6, 451, 1, 24)[0]
    m = noise(h, N, 1.5, 452, 2)
    below = step(0.0, 0.02, v - w1) * (0.34 - 0.24 * v) + step(0.0, 0.02, v - w2) * 0.10
    line = np.exp(-((v - w1 - 0.012) / 0.016) ** 2) * 0.55 + np.exp(-((v - w2 - 0.01) / 0.014) ** 2) * 0.30
    put("tide", (below * (1 + 0.35 * m) + line * (0.8 + 0.25 * m)) * step(1.0, 0.72, v), (0.40, 0.36, 0.29))
    h = 64
    v = np.arange(h)[:, None] / (h - 1.0)
    f = v - 0.52 - 0.17 * noise(h, N, 1.0, 460, 4, 90)
    put("rust", step(0.0, 0.10, f) * 0.92, lay(grey(np.ones((h, N))) * np.array([0.46, 0.30, 0.23]), (0.62, 0.42, 0.29), step(0.2, 1.4, noise(h, N, 1.0, 461, 5))))
    h = 128
    v = np.arange(h)[:, None] / (h - 1.0)
    k = noise(1, N, 0.75, 470, 5, 130)[0]
    ln = 0.25 + 0.75 * np.clip(0.5 + 0.35 * noise(1, N, 1.0, 471, 5, 60)[0], 0, 1)
    put("leak", step(0.55, 1.7, k)[None] * step(1.0, 0.05, v / ln[None]) * 0.62, (0.33, 0.28, 0.23))
    # the lower wall's own face: joints between its boards every metre, each with a light edge on its left, a worn cream strip
    # at the height of a belt, and the damp and the mud that came up from the floor
    h = kit.MARK_CELLS["panel"][3]
    y = kit.PANEL_TOP * (1 - (np.arange(h)[:, None] + 0.5) / h)
    px = kit.PANEL / N
    d = ((np.arange(N) + 0.5) * px + 0.5) % 1.0 - 0.5                                          # metres from the next joint
    c, a = np.ones((h, N, 3)) * 0.2, np.zeros((h, N))

    def over(colour, k):
        nonlocal c, a
        k = np.clip(np.broadcast_to(k, (h, N)), 0, 1)
        t = k + a * (1 - k)
        c = np.where(t[..., None] > 1e-4, (np.asarray(colour, float) * k[..., None] + c * (a * (1 - k))[..., None]) / np.maximum(t, 1e-4)[..., None], colour)
        a = t

    m = noise(h, N, 1.3, 480, 2, 90)
    over(kit.WALL_BLUE * 0.45, 0.40 * step(0.62, 0.16, y) * (1 + 0.12 * m))                      # damp
    over((0.37, 0.34, 0.27), np.clip(0.42 - y + 0.13 * noise(h, N, 1.2, 481, 3, 80), 0, 1) ** 1.4 * 1.1)      # mud
    over(kit.WALL_CREAM, 0.80 * step(0.062, 0.046, np.abs(y - 1.15)) * step(-1.5, -0.7, noise(h, N, 1.0, 482, 4, 120) + 0.5 * m))
    over(kit.WALL_BLUE * 1.22, 0.85 * np.clip((0.006 + px / 2 - np.abs(d + 0.0185)) / px, 0, 1)[None])
    over(kit.WALL_BLUE * 0.62, 0.95 * np.clip((0.0125 + px / 2 - np.abs(d)) / px, 0, 1)[None])
    put("panel", a, c)
    return np.dstack([np.clip(rgb, 0, 1), al])


def save(a, path):
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype("u1")).save(path, optimize=True)
    print("made", os.path.basename(path), os.path.getsize(path) // 1024, "KB")


if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else kit.OUT
    os.makedirs(out, exist_ok=True)
    save(atlas(), os.path.join(out, "shed_atlas.png"))
    save(marks(), os.path.join(out, "shed_marks.png"))
