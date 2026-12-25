#!/usr/bin/env python3
"""The eight frames a player's picture gets with his level (Core.Rules/LevelFrames.cs), on one sheet of 512 x 256: drawn here from
nothing but arithmetic (numpy, Pillow), no photo and no other picture goes in. The same every time (its random numbers are seeded),
so the sheet can be made again and checked.

  python3 Tools/art/level_frames.py                 make Resources/Art/Look/level_frames.png
  python3 Tools/art/level_frames.py --out <file>    make it there instead (to look at)
  python3 Tools/art/level_frames.py --check         say whether the game's file is what this script makes (exit 1: not)

A frame is 128 x 128, its opening the 96 x 96 in the middle (the picture lies under it). Row by row from the top left:
  rope   two strands of jute, tied at the corners     tin      a folded strip of tin with rivets
  brass  a turned brass moulding, a screw a corner    tide     plaster, wet up to the line the water left
  copper beaten copper with its green bloom           monsoon  slate in the rain, drops along it
  lamp   dark wood with a lamp at each corner         river    gold, the river's waves cut into it"""
import argparse
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
FILE = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Art", "Look", "level_frames.png"))
CELL, FINE = 128, 4                 # a frame, and how much finer it is drawn
N = CELL * FINE
Y, X = np.mgrid[0:N, 0:N]
X, Y = (X + 0.5) / FINE - 64.0, (Y + 0.5) / FINE - 64.0          # pixels of the frame from its middle, down is +
OPEN, OUT = 48.0, 62.5              # half of the opening, half of the frame
WIDE = OUT - OPEN


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def box(half, r):
    """The distance to a square of half side `half` with corners of radius `r` (below 0 inside it)."""
    qx, qy = np.abs(X) - half + r, np.abs(Y) - half + r
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r


def noise(seed, size, stretch=(1.0, 1.0)):
    """Soft noise 0..1 with spots of about `size` pixels."""
    rng = np.random.default_rng(seed)
    n = 64
    grid = rng.random((n, n))
    gx, gy = (X + 64.0) / (size * stretch[0]) % n, (Y + 64.0) / (size * stretch[1]) % n
    x0, y0 = np.floor(gx).astype(int), np.floor(gy).astype(int)
    fx, fy = smooth(0, 1, gx - x0), smooth(0, 1, gy - y0)
    x1, y1 = (x0 + 1) % n, (y0 + 1) % n
    x0, y0 = x0 % n, y0 % n
    return (grid[y0, x0] * (1 - fx) + grid[y0, x1] * fx) * (1 - fy) + (grid[y1, x0] * (1 - fx) + grid[y1, x1] * fx) * fy


def rough(seed, size, stretch=(1.0, 1.0)):
    return 0.55 * noise(seed, size, stretch) + 0.3 * noise(seed + 1, size / 2, stretch) + 0.15 * noise(seed + 2, size / 4, stretch)


def rgb(h):
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)])


def mix(a, b, t):
    return a + (b - a) * np.asarray(t)[..., None]


def flat(col):
    return np.ones((N, N, 3)) * col


def ring(r_in=3.0, r_out=6.0):
    """How much of the frame is there, and how far across it a point lies (0 at the opening, 1 at the outer edge)."""
    inner, outer = box(OPEN, r_in), box(OUT, r_out)
    a = smooth(0.35, -0.35, outer) * smooth(-0.35, 0.35, inner)
    v = np.clip(inner / (inner - outer + 1e-6), 0.0, 1.0)
    return a, v


def along():
    """The way round the frame in pixels, corner to corner."""
    top = np.abs(Y) >= np.abs(X)
    s = np.where(top, np.where(Y < 0, X, -X), np.where(X > 0, Y, -Y))
    side = np.where(top, np.where(Y < 0, 0, 2), np.where(X > 0, 1, 3))
    return s + 64.0, side


def lit():
    """Light from the upper left on the slope that falls from the frame's middle line: -1 .. 1."""
    top = np.abs(Y) >= np.abs(X)
    return np.where(top, np.where(Y < 0, 1.0, -1.0), np.where(X > 0, -1.0, 1.0))


def dome(v):
    """The light on a round moulding: `v` across it."""
    n = v * 2.0 - 1.0
    return n * lit()


def spot(cx, cy, r):
    return np.hypot(X - cx, Y - cy) - r


def over(col, a, c, k):
    """`c` painted on `col` where `k` says."""
    k = np.asarray(k)
    return mix(col, c if np.ndim(c) == 3 else flat(c), k), np.maximum(a, k)


def rivet(col, a, cx, cy, r, base, dark, bright):
    d = spot(cx, cy, r)
    k = smooth(0.4, -0.4, d)
    light = np.clip(0.5 + ((cx - X) + (cy - Y)) / (2.6 * r), 0, 1)
    col, a = over(col, a, dark, smooth(1.4, 0.0, spot(cx + 0.5, cy + 0.6, r)) * 0.7)
    return over(col, a, mix(flat(dark), flat(bright), light) * 0.45 + flat(base) * 0.55, k)


CORNERS = [(-1, -1), (1, -1), (1, 1), (-1, 1)]


def rope():
    a, v = ring(4.0, 9.0)
    s, _ = along()
    n = v * 2.0 - 1.0
    turn = (s / 9.0 + n * 0.42) % 1.0
    strand = np.sin(turn * np.pi)
    thread = 0.5 + 0.5 * np.sin((s / 9.0 + n * 0.42) * np.pi * 2.0 * 5.0)
    shade = 0.35 + 0.65 * strand ** 0.6 * np.sqrt(np.clip(1 - n * n * 0.8, 0, 1))
    col = mix(flat(rgb("5A3E22")), flat(rgb("E2BE84")), shade * (0.86 + 0.14 * thread))
    col = col * (0.92 + 0.16 * rough(3, 5.0))[..., None]
    a = a * smooth(0.02, 0.14, np.minimum(v, 1 - v) + 0.10 * strand)
    for cx, cy in CORNERS:
        x, y = cx * 55.0, cy * 55.0
        d = spot(x, y, 9.0)
        k = smooth(0.5, -0.5, d)
        t = ((X - x) * cx - (Y - y) * cy) / 5.0
        wrap = np.abs(np.sin(t * np.pi * 0.5)) ** 0.7
        c = mix(flat(rgb("4A321A")), flat(rgb("EFD09A")), wrap * np.clip(1.0 - np.hypot(X - x + 3, Y - y + 3) / 17.0, 0.25, 1))
        col, a = over(col, a, rgb("2A1C10"), smooth(1.6, 0.0, spot(x + 0.6, y + 0.8, 9.0)) * 0.6)
        col, a = over(col, a, c, k)
    return col, a


def tin():
    a, v = ring(2.0, 3.0)
    brush = rough(11, 3.0, (9.0, 0.7)) * 0.5 + rough(17, 3.0, (0.7, 9.0)) * 0.5
    dent = rough(23, 17.0)
    col = mix(flat(rgb("66757C")), flat(rgb("D6E0E2")), np.clip(0.25 + 0.5 * dent + 0.35 * (brush - 0.5) + 0.13 * lit(), 0, 1))
    fold = smooth(0.70, 0.76, v)
    col = mix(col, flat(rgb("EEF5F5")), np.exp(-((v - 0.72) / 0.035) ** 2) * (0.55 + 0.35 * lit()))
    col = mix(col, flat(rgb("39454B")), np.exp(-((v - 0.80) / 0.04) ** 2) * 0.6)
    col = mix(col, flat(rgb("39454B")), smooth(0.12, 0.0, v) * 0.6)
    col = col * (1 - 0.10 * fold)[..., None]
    rust = smooth(0.66, 0.80, rough(31, 9.0)) * 0.45
    col = mix(col, flat(rgb("8A5A3A")), rust)
    for x, y in [(cx * 54.4, cy * 54.4) for cx, cy in CORNERS] + [(0, -54.4), (0, 54.4), (-54.4, 0), (54.4, 0)]:
        col, a = rivet(col, a, x, y, 3.3, rgb("A9B8BC"), rgb("2C363B"), rgb("FFFFFF"))
    return col, a


def brass():
    a, v = ring(2.0, 5.0)
    prof = np.where(v < 0.34, np.sin(v / 0.34 * np.pi) * 0.9, np.where(v < 0.42, -0.7, np.sin((v - 0.42) / 0.58 * np.pi)))
    slope = np.where(v < 0.34, np.cos(v / 0.34 * np.pi), np.where(v < 0.42, 0.0, np.cos((v - 0.42) / 0.58 * np.pi)))
    light = 0.40 + 0.30 * prof - 0.26 * slope * lit() + 0.10 * (rough(41, 4.0, (6.0, 1.0)) - 0.5)
    col = mix(flat(rgb("4A2F0C")), flat(rgb("D79A35")), np.clip(light * 1.6, 0, 1))
    shine = np.exp(-((X + Y + 34) / 15.0) ** 2) + 0.7 * np.exp(-((X + Y - 58) / 9.0) ** 2)
    col = mix(col, flat(rgb("FFF1C0")), np.clip(light, 0, 1) * (0.42 * shine + 0.45 * smooth(0.55, 0.95, light)))
    for i, (cx, cy) in enumerate(CORNERS):
        x, y = cx * 55.4, cy * 55.4
        col, a = rivet(col, a, x, y, 5.2, rgb("C68B2D"), rgb("3A2408"), rgb("FFEDB4"))
        t = 0.5 + i * 0.9
        slot = np.abs((X - x) * np.sin(t) - (Y - y) * np.cos(t))
        col = mix(col, flat(rgb("2E1C06")), smooth(1.1, 0.5, slot) * smooth(4.3, 3.7, np.hypot(X - x, Y - y)))
    return col, a


def tide():
    a, v = ring(2.0, 3.0)
    grain = rough(51, 3.0)
    wall = mix(flat(rgb("B9A888")), flat(rgb("E9DDC2")), np.clip(0.35 + 0.8 * (rough(53, 15.0) - 0.35) + 0.25 * (grain - 0.5), 0, 1))
    line = 12.0 + 2.6 * np.sin(X / 9.0) + 1.6 * np.sin(X / 3.7 + 1.0) + 3.0 * (noise(57, 7.0) - 0.5)
    deep = Y - line
    wet = mix(flat(rgb("4E6E62")), flat(rgb("20443F")), smooth(0, 46, deep) * 0.8 + 0.25 * (rough(59, 6.0) - 0.4))
    col = mix(wall, wet, smooth(-0.8, 0.8, deep))
    col = mix(col, flat(rgb("8E7A55")), np.exp(-((deep + 3.4) / 2.6) ** 2) * 0.75)       # the brown line it left higher up
    col = mix(col, flat(rgb("F6F0DE")), np.exp(-((deep - 0.4) / 1.0) ** 2) * 0.9)
    for k, w in ((9.0, 0.28), (19.0, 0.2)):
        col = mix(col, flat(rgb("7FB7A4")), np.exp(-((deep - k - 1.5 * np.sin(X / 6.0 + k)) / 0.8) ** 2) * w)
    crack = np.abs(X + 30 - 5 * np.sin(Y / 5.0) - 0.4 * Y)
    col = mix(col, flat(rgb("5E5138")), smooth(0.9, 0.3, crack) * (Y < line - 8) * 0.7)
    col = col * (0.90 + 0.12 * lit() * (smooth(0.8, 1.0, v) - smooth(0.2, 0.0, v)))[..., None]
    return mix(col, flat(rgb("2A2A22")), smooth(0.10, 0.0, v) * 0.55 + smooth(0.93, 1.0, v) * 0.45), a


def copper():
    a, v = ring(3.0, 6.0)
    rng = np.random.default_rng(61)
    blow = np.zeros((N, N))
    for _ in range(340):                # the hammer's marks
        x, y = rng.uniform(-64, 64, 2)
        if max(abs(x), abs(y)) < 46:
            continue
        r = rng.uniform(2.6, 4.4)
        d = np.hypot(X - x, Y - y) / r
        blow = np.where(d < 1, 0.6 * (((X - x) + (Y - y)) / r) * -0.5 + 0.4 * (1 - d), blow)
    light = np.clip(0.48 + 0.34 * blow - 0.16 * dome(v) * -1.0 + 0.14 * (rough(63, 6.0) - 0.5), 0, 1)
    col = mix(flat(rgb("5A2414")), flat(rgb("E08A58")), light)
    col = mix(col, flat(rgb("FFD9B8")), smooth(0.72, 0.95, light) * 0.8)
    bloom = smooth(0.50, 0.66, rough(67, 13.0) + 0.16 * smooth(0.30, 0.0, v) + 0.12 * smooth(0.75, 1.0, v))
    green = mix(flat(rgb("2F7F70")), flat(rgb("8AD0B8")), rough(71, 3.0))
    col = mix(col, green, bloom * 0.88)
    edge = np.exp(-((v - 0.94) / 0.05) ** 2) + np.exp(-((v - 0.06) / 0.05) ** 2)
    return mix(col, flat(rgb("3A170C")), edge * 0.65), a


def monsoon():
    a, v = ring(2.0, 4.0)
    col = mix(flat(rgb("16242C")), flat(rgb("4C6670")), np.clip(0.30 + 0.9 * (rough(73, 12.0) - 0.35) - 0.16 * dome(v) * -1.0, 0, 1))
    rng = np.random.default_rng(79)
    for _ in range(170):                # rain, falling to the left
        x, y = rng.uniform(-70, 74, 2)
        ln, w = rng.uniform(6, 17), rng.uniform(0.30, 0.62)
        ux, uy = -0.30, 0.954
        t = np.clip(((X - x) * ux + (Y - y) * uy) / ln, 0, 1)
        d = np.hypot(X - x - ux * ln * t, Y - y - uy * ln * t)
        col = mix(col, flat(rgb("BFE6E8")), smooth(w + 0.35, w - 0.2, d) * rng.uniform(0.25, 0.65) * (0.35 + 0.65 * t))
    col = mix(col, flat(rgb("3FE0C5")), np.exp(-((v - 0.90) / 0.055) ** 2) * 0.85)
    col = mix(col, flat(rgb("0A1418")), smooth(0.14, 0.0, v) * 0.75)
    for x, y, r in [(-40, -55, 3.4), (-12, -56, 2.4), (22, -54, 3.8), (47, -57, 2.2), (55, -22, 3.2), (56, 18, 4.0), (54, 44, 2.4),
                    (-55, -28, 2.6), (-56, 8, 3.6), (-54, 38, 2.6), (-26, 55, 3.2), (12, 56, 2.4), (38, 54, 3.4)]:
        body = smooth(0.4, -0.4, np.hypot(X - x, (Y - y) * 0.86) - r)
        inside = np.clip(0.25 + ((X - x) + (Y - y)) / (3.2 * r), 0, 1)
        col = mix(col, mix(flat(rgb("35565E")), flat(rgb("C9F4F0")), inside), body * 0.92)
        col = mix(col, flat(rgb("FFFFFF")), smooth(0.5, -0.2, spot(x - r * 0.35, y - r * 0.4, r * 0.24)))
    return col, a


def lamp():
    a, v = ring(2.0, 4.0)
    s, side = along()
    grain = rough(83, 3.0, (16.0, 0.8))
    grain2 = rough(89, 3.0, (0.8, 16.0))
    top = np.abs(Y) >= np.abs(X)
    g = np.where(top, grain, grain2)
    col = mix(flat(rgb("20120A")), flat(rgb("7A4A28")), np.clip(0.15 + 0.85 * g - 0.10 * dome(v) * -1.0, 0, 1))
    near = np.full((N, N), 1e9)
    for cx, cy in CORNERS:
        near = np.minimum(near, np.hypot(X - cx * 54.5, Y - cy * 54.5))
    col = mix(col, flat(rgb("F0A21C")), np.exp(-(near / 21.0) ** 2) * 0.80)
    col = mix(col, flat(rgb("FFD98A")), np.exp(-(near / 11.0) ** 2) * 0.70)
    col = mix(col, flat(rgb("120A05")), smooth(0.12, 0.0, v) * 0.7 + smooth(0.92, 1.0, v) * 0.6)
    groove = np.exp(-((v - 0.5) / 0.045) ** 2) * smooth(15, 22, near)
    col = mix(col, flat(rgb("170D07")), groove * 0.75)
    for i in range(3):                  # small ones on the way between two corners
        for x, y in [(-27.0 + 27.0 * i, -55.2), (-27.0 + 27.0 * i, 55.2), (-55.2, -27.0 + 27.0 * i), (55.2, -27.0 + 27.0 * i)]:
            d = np.hypot(X - x, Y - y)
            col = mix(col, flat(rgb("F0A21C")), np.exp(-(d / 5.2) ** 2) * 0.75)
            col = mix(col, flat(rgb("FFF3CE")), smooth(2.2, 1.4, d))
    for cx, cy in CORNERS:
        d = np.hypot(X - cx * 54.5, Y - cy * 54.5)
        col, a = over(col, a, rgb("3A2210"), smooth(8.4, 7.6, d))
        col = mix(col, flat(rgb("F7B53A")), smooth(6.6, 5.6, d))
        col = mix(col, flat(rgb("FFFBE8")), smooth(5.0, 1.0, d))
    return col, a


def river():
    a, v = ring(2.0, 5.0)
    s, side = along()
    prof = np.sin(np.clip((v - 0.10) / 0.80, 0, 1) * np.pi)
    light = 0.46 + 0.22 * prof + 0.30 * dome(v) * smooth(0.5, 0.0, np.minimum(v, 1 - v)) * 1.0
    wave = v - 0.5 - 0.20 * np.sin((s - 64.0) / 128.0 * 2 * np.pi * 7)
    cut = np.exp(-(wave / 0.055) ** 2)
    cut2 = np.exp(-((wave - 0.17) / 0.04) ** 2) * 0.7 + np.exp(-((wave + 0.17) / 0.04) ** 2) * 0.7
    light = light - 0.42 * (cut + cut2) + 0.32 * (np.exp(-((wave - 0.07) / 0.03) ** 2) + np.exp(-((wave + 0.10) / 0.03) ** 2))
    col = mix(flat(rgb("6A3C05")), flat(rgb("F8C23C")), np.clip(light * 1.45, 0, 1))
    shine = np.exp(-((X + Y + 40) / 16.0) ** 2) + 0.8 * np.exp(-((X + Y - 50) / 12.0) ** 2)
    col = mix(col, flat(rgb("FFFBE0")), np.clip(light, 0, 1) * (0.55 * shine + 0.30 * smooth(0.7, 1.0, light)))
    edge = np.exp(-((v - 0.955) / 0.035) ** 2) + np.exp(-((v - 0.045) / 0.035) ** 2)
    col = mix(col, flat(rgb("4A2703")), edge * 0.8)
    for cx, cy in CORNERS:              # a drop of the river at each corner
        x, y = cx * 54.6, cy * 54.6
        d = np.hypot(X - x, Y - y)
        col, a = over(col, a, rgb("5A3204"), smooth(8.3, 7.5, d))
        col = mix(col, flat(rgb("FFD968")), smooth(7.4, 6.7, d))
        gem = mix(flat(rgb("0B5E58")), flat(rgb("5FF0DA")), np.clip(0.42 + ((X - x) + (Y - y)) / 14.0, 0, 1))
        k = smooth(5.6, 4.9, d)[..., None]
        col = col * (1 - k) + gem * k
        col = mix(col, flat(rgb("FFFFFF")), smooth(1.7, 0.8, np.hypot(X - x + 1.8, Y - y + 2.0)))
    return col, a


FRAMES = [rope, tin, brass, tide, copper, monsoon, lamp, river]


def small(col, a):
    """The frame at its own size, its colour not darkened by what is not there."""
    a = np.clip(a, 0, 1)
    p = (np.clip(col, 0, 1) * a[..., None]).reshape(CELL, FINE, CELL, FINE, 3).mean((1, 3))
    q = a.reshape(CELL, FINE, CELL, FINE).mean((1, 3))
    out = np.where(q[..., None] > 1e-4, p / np.maximum(q, 1e-4)[..., None], 0.0)
    return np.round(np.dstack([out, q]) * 255.0).astype(np.uint8)


def sheet():
    img = np.zeros((CELL * 2, CELL * 4, 4), np.uint8)
    for i, f in enumerate(FRAMES):
        r, c = divmod(i, 4)
        img[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] = small(*f())
    return Image.fromarray(img, "RGBA")


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--out", default=FILE)
    ap.add_argument("--check", action="store_true")
    o = ap.parse_args()
    img = sheet()
    if o.check:
        same = os.path.exists(FILE) and np.array_equal(np.asarray(Image.open(FILE).convert("RGBA")), np.asarray(img))
        print("level_frames.png " + ("is what this script makes" if same else "is NOT what this script makes"))
        return 0 if same else 1
    img.save(o.out, optimize=True)
    print("%s: %d x %d, %d bytes" % (os.path.basename(o.out), img.width, img.height, os.path.getsize(o.out)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
