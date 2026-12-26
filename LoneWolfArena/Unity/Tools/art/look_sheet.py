#!/usr/bin/env python3
"""The small flat pictures that fly round an outfit in the lobby (Game/World/LookFx.cs), sixteen on one sheet of 512 x 512:
drawn here from nothing but arithmetic (numpy, Pillow), no photo and no other picture goes in. The same every time (its random
numbers are seeded), so the sheet can be made again and checked.

  python3 Tools/art/look_sheet.py                 make Resources/Art/Aura/look_sheet.png
  python3 Tools/art/look_sheet.py --out <file>    make it there instead (to look at)
  python3 Tools/art/look_sheet.py --check         say whether the game's file is what this script makes (exit 1: not)

A cell is 128 x 128, its colour a brightness (the game gives each piece its colour), its alpha how much of the piece is there.
Row by row from the top left, with the names LookPicture has for them:
  fly       a lamp fly: a hot point in a soft light      flake     a crumb of light, four soft points
  spark     a short spark, its head up                   tail      a long thin one that dies away
  drop      a drop of water, falling                     ring      the ring a drop leaves on the wet floor
  rain      a line of rain (its middle is also the edge of the big rings the game draws as strips)
  puff      a puff of chalk                              feather   a kite's feather, tip up
  leaf      a leaf, tip up                               petal, petal2  two petals of a marigold
  paper     a torn bit of paper                          fork      a fork of light, from the top to the bottom
  smoke     a soft ball of smoke                         kite      the shadow of a kite (the bird), head up"""
import argparse
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
FILE = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Art", "Aura", "look_sheet.png"))
CELL, FINE = 128, 4                 # a cell, and how much finer it is drawn
N = CELL * FINE
Y, X = np.mgrid[0:N, 0:N]
X, Y = (X + 0.5) / N * 2.0 - 1.0, 1.0 - (Y + 0.5) / N * 2.0      # -1 .. 1, up is +
R = np.hypot(X, Y)


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def noise(rng, first=3, octaves=4, fall=0.55):
    """Soft noise over the cell, 0 .. 1."""
    out, amount, total = np.zeros((N, N)), 1.0, 0.0
    for o in range(octaves):
        k = first * 2 ** o + 1
        small = Image.fromarray((rng.random((k, k)) * 255).astype(np.uint8))
        out += np.asarray(small.resize((N, N), Image.BICUBIC), float) / 255.0 * amount
        total += amount
        amount *= fall
    return out / total


def shape(points, soft=0.0, holes=()):
    """How much of each point lies in a polygon (corners -1 .. 1), its edge `soft` wide."""
    im = Image.new("L", (N, N), 0)
    d = ImageDraw.Draw(im)
    at = lambda p: [((x + 1.0) * 0.5 * N, (1.0 - y) * 0.5 * N) for x, y in p]
    d.polygon(at(points), fill=255)
    for h in holes:
        d.polygon(at(h), fill=0)
    if soft > 0.0:
        im = im.filter(ImageFilter.GaussianBlur(soft * N * 0.5))
    return np.asarray(im, float) / 255.0


def curve(points, steps=24):
    """A closed soft line through the points (Catmull-Rom)."""
    p, out = [np.array(q, float) for q in points], []
    for i in range(len(p)):
        a, b, c, d = p[i - 1], p[i], p[(i + 1) % len(p)], p[(i + 2) % len(p)]
        for t in np.linspace(0.0, 1.0, steps, endpoint=False):
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out


def fly():
    core, light = np.exp(-(R / 0.10) ** 2), np.exp(-(R / 0.34) ** 2) * 0.55 + np.exp(-(R / 0.6) ** 2) * 0.16
    return np.ones_like(R), np.clip(core + light, 0, 1) * smooth(0.95, 0.6, R)


def flake():
    star = np.exp(-np.abs(X) / 0.05 - np.abs(Y) / 0.30) + np.exp(-np.abs(Y) / 0.05 - np.abs(X) / 0.22)
    return np.ones_like(R), np.clip(star * 0.9 + np.exp(-(R / 0.13) ** 2), 0, 1) * smooth(0.95, 0.5, R)


def spark():
    y = np.clip((Y + 0.8) / 1.5, 0.0, 1.0)                       # 0 at its end, 1 at its head
    wide = 0.015 + 0.075 * y ** 1.6
    a = np.exp(-(X / wide) ** 2) * smooth(-0.85, 0.35, Y) * smooth(0.86, 0.62, Y)
    a += np.exp(-((X / 0.16) ** 2 + ((Y - 0.58) / 0.2) ** 2)) * 0.45
    return np.ones_like(R), np.clip(a, 0, 1) * smooth(0.97, 0.8, R)


def tail():
    a = np.exp(-(X / (0.012 + 0.026 * smooth(-0.9, 0.7, Y))) ** 2) * smooth(-0.92, 0.5, Y) ** 1.5 * smooth(0.93, 0.78, Y)
    return np.ones_like(R), np.clip(a, 0, 1)


def drop():
    y = Y + 0.18
    wide = np.where(y < 0, np.sqrt(np.clip(0.34 ** 2 - y ** 2, 0, None)), 0.34 * np.clip(1 - y / 0.95, 0, 1) ** 1.35)
    a = smooth(0.0, 0.03, wide - np.abs(X)) * (np.abs(Y) < 0.95)
    edge = smooth(0.16, 0.0, wide - np.abs(X))
    shine = np.exp(-(((X + 0.12) / 0.07) ** 2 + ((y + 0.02) / 0.13) ** 2))
    return np.clip(0.55 + 0.35 * edge + 0.6 * shine, 0, 1), a * np.clip(0.45 + 0.5 * edge + 0.6 * shine, 0, 1)


def ring():
    a = np.exp(-((R - 0.74) / 0.055) ** 2) + 0.35 * np.exp(-((R - 0.46) / 0.05) ** 2)
    turn = np.arctan2(Y, X)
    return np.ones_like(R), np.clip(a, 0, 1) * (0.85 + 0.15 * np.cos(turn * 2.0 - 0.6)) * smooth(0.97, 0.9, R)


def rain():
    return np.ones_like(R), np.exp(-(X / 0.05) ** 2) * smooth(-0.96, -0.2, Y) * smooth(0.96, 0.3, Y)


def cloud(seed, grain, edge):
    rng = np.random.default_rng(seed)
    n = noise(rng, 3, 4)
    a = smooth(edge, edge - 0.62, R + (n - 0.5) * 0.9)
    return np.clip(0.72 + 0.28 * (Y * 0.6 + n - 0.2) + (rng.random((N, N)) - 0.5) * grain, 0, 1), a * (0.75 + 0.25 * n) * smooth(0.96, 0.62, R)


def feather():
    """A long wing feather: the quill bends, the front half of the vane is the narrow one, three splits in its edge."""
    bend = lambda y: 0.30 * (np.clip((y + 0.92) / 1.84, 0, 1)) ** 2 - 0.14
    s = np.clip((Y + 0.92) / 1.84, 0.0, 1.0)                     # 0 at the quill's end, 1 at the tip
    side = X - bend(Y)
    whole = smooth(0.12, 0.34, s) * np.sqrt(np.clip(1.0 - np.clip((s - 0.62) / 0.38, 0, 1) ** 2.4, 0, 1))
    left, right = 0.19 * whole * (1.0 - 0.45 * s), 0.38 * whole * (1.0 - 0.30 * s)
    wide = np.where(side < 0, left, right)
    barb = s - np.abs(side) * 0.95                               # the barbs run up and out: the same number along each
    splits = np.zeros_like(X)
    for at, deep, sgn in ((0.30, 0.30, 1), (0.47, 0.15, 1), (0.20, 0.35, 1), (0.42, 0.4, -1)):
        splits += (np.sign(side) == sgn) * smooth(0.022, 0.006, np.abs(barb - at)) * smooth(deep, deep + 0.35, np.abs(side) / np.maximum(wide, 1e-3))
    rng = np.random.default_rng(3)
    lines = 0.5 + 0.5 * np.sin(barb * 210.0 + 1.5 * noise(rng, 2, 2))
    ragged = 0.018 * noise(rng, 30, 1)
    a = smooth(0.0, 0.016, wide - ragged * whole - np.abs(side)) * (1.0 - np.clip(splits, 0, 1)) * (whole > 0.01)
    quill = smooth(0.022, 0.010, np.abs(side) * (1.0 + 0.8 * s)) * smooth(0.0, 0.03, s) * smooth(0.97, 0.85, s)
    bars = 0.0
    for at in (0.60, 0.74, 0.88):
        bars = bars + smooth(0.035, 0.0, np.abs(barb - at)) * 0.22
    light = 0.86 + 0.10 * lines - bars * (side > -0.02) - 0.10 * smooth(0.0, -0.1, side)
    down = np.exp(-((side / 0.17) ** 2 + ((s - 0.19) / 0.075) ** 2)) * smooth(0.25, 0.75, noise(rng, 22, 2)) * 0.9
    a = np.clip(np.maximum(np.maximum(a, quill), down), 0, 1)
    return np.clip(np.where(quill > 0.3, 0.97, light), 0, 1), a


def leaf():
    s = np.clip((Y + 0.72) / 1.56, 0.0, 1.0)
    side = X - 0.10 * np.sin(s * 2.6)
    wide = 0.31 * np.sin(np.pi * s ** 0.8) ** 1.1
    a = smooth(0.0, 0.02, wide - np.abs(side)) * (Y > -0.74)
    stalk = smooth(0.03, 0.012, np.abs(X - 0.10 * np.sin(np.clip((Y + 0.72) / 1.56, -0.2, 1) * 2.6))) * (Y > -0.94) * (Y < -0.6)
    rib = smooth(0.028, 0.0, np.abs(side)) * smooth(1.0, 0.8, s)
    veins = smooth(0.12, 0.0, np.abs(((s - np.abs(side) * 0.8) * 8.0) % 1.0 - 0.5)) * 0.16
    return np.clip(0.62 + 0.14 * (side < 0) + 0.3 * rib + veins, 0, 1), np.clip(np.maximum(a, stalk), 0, 1)


def petal(seed, wide, notch):
    rng = np.random.default_rng(seed)
    s = np.clip((Y + 0.8) / 1.5, 0.0, 1.0)
    w = wide * np.sin(np.clip(s, 0, 1) * np.pi * 0.62) ** 0.8
    top = 0.62 + 0.10 * np.cos(X * 9.0 + seed) - notch * np.exp(-(X / 0.09) ** 2)
    a = smooth(0.0, 0.03, w - np.abs(X + 0.05 * np.sin(Y * 3.0 + seed))) * smooth(0.0, 0.05, top - Y) * smooth(-0.82, -0.74, Y)
    folds = 0.5 + 0.5 * np.cos(X / np.maximum(w, 0.05) * 7.0 + noise(rng, 3, 2) * 2.0)
    return np.clip(0.62 + 0.30 * s + 0.12 * folds - 0.18 * (1 - s), 0, 1), a


def paper():
    rng = np.random.default_rng(9)
    box = [(-0.62, -0.44), (-0.2, -0.52), (0.55, -0.40), (0.66, 0.05), (0.52, 0.50), (0.02, 0.43), (-0.55, 0.55), (-0.68, 0.1)]
    line = []
    for i, (p, q) in enumerate(zip(box, box[1:] + box[:1])):
        for t in np.linspace(0, 1, 9, endpoint=False):
            line.append((p[0] + (q[0] - p[0]) * t + rng.normal(0, 0.012), p[1] + (q[1] - p[1]) * t + rng.normal(0, 0.012)))
    fold = X * 0.8 + Y * 0.55
    light = 0.86 - 0.26 * smooth(-0.02, 0.04, fold) + 0.12 * smooth(0.05, 0.6, fold)
    print_ = ((np.abs((Y + X * 0.03) % 0.17 - 0.085) < 0.024) & (np.abs(X) < 0.44) & (np.abs(Y) < 0.30)) * 0.22
    return np.clip(light - print_, 0, 1), shape(line, 0.012)


def fork():
    """A fork of light: one jagged way from the top to the bottom, two that leave it."""
    ways = [([(-0.10, 0.95), (0.10, 0.60), (-0.12, 0.34), (0.16, 0.02), (-0.04, -0.22), (0.12, -0.55), (0.02, -0.95)], 1.0),
            ([(0.16, 0.02), (0.38, -0.16), (0.34, -0.36), (0.55, -0.60)], 0.6), ([(-0.12, 0.34), (-0.36, 0.14), (-0.33, -0.05), (-0.52, -0.26)], 0.5)]
    near = np.full_like(X, 9.0)
    for points, thick in ways:
        for k, ((x0, y0), (x1, y1)) in enumerate(zip(points, points[1:])):
            dx, dy = x1 - x0, y1 - y0
            t = np.clip(((X - x0) * dx + (Y - y0) * dy) / (dx * dx + dy * dy), 0, 1)
            thin = thick * (1.0 - 0.35 * (k + t) / len(points))
            near = np.minimum(near, np.hypot(X - x0 - dx * t, Y - y0 - dy * t) / thin)
    a = smooth(0.034, 0.012, near) + 0.45 * np.exp(-(near / 0.09) ** 2)
    return np.ones_like(R), np.clip(a, 0, 1) * smooth(1.0, 0.9, np.abs(Y)) * smooth(1.0, 0.85, np.abs(X))


def kite():
    """A kite from below: long bent wings, five fingers each, a tail with a notch."""
    wing = [(0.0, 0.33), (0.10, 0.30), (0.26, 0.37), (0.44, 0.43), (0.60, 0.40), (0.76, 0.27),
            (0.965, 0.06), (0.79, 0.125), (0.925, -0.075), (0.735, 0.04), (0.835, -0.17), (0.665, -0.035), (0.72, -0.22), (0.58, -0.085),
            (0.585, -0.235), (0.47, -0.10), (0.34, -0.11), (0.20, -0.13), (0.115, -0.20),
            (0.10, -0.42), (0.225, -0.77), (0.115, -0.72), (0.0, -0.655)]
    head = [(0.0, 0.57), (0.05, 0.53), (0.085, 0.44), (0.10, 0.30)]
    half = head + wing[2:]
    both = half + [(-x, y) for x, y in reversed(half)]
    return np.zeros_like(R), shape(both, 0.022)


def cells():
    return [fly(), flake(), spark(), tail(), drop(), ring(), rain(), cloud(21, 0.14, 0.86), feather(), leaf(), petal(1, 0.42, 0.10),
            petal(5, 0.34, 0.0), paper(), fork(), cloud(34, 0.0, 0.92), kite()]


def sheet():
    out = np.zeros((CELL * 4, CELL * 4, 4))
    for i, (light, a) in enumerate(cells()):
        a = np.clip(a, 0, 1) * (np.maximum(np.abs(X), np.abs(Y)) < 0.97)       # (a rim of nothing round each: no neighbour bleeds in)
        block = lambda v: v.reshape(CELL, FINE, CELL, FINE).mean((1, 3))
        cover = block(a)
        bright = np.where(cover > 1e-4, block(light * a) / np.maximum(cover, 1e-4), block(np.clip(light, 0, 1)))
        y, x = i // 4 * CELL, i % 4 * CELL
        out[y:y + CELL, x:x + CELL, :3], out[y:y + CELL, x:x + CELL, 3] = bright[..., None], cover
    return Image.fromarray((np.clip(out, 0, 1) * 255.0 + 0.5).astype(np.uint8), "RGBA")


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=FILE)
    p.add_argument("--check", action="store_true")
    a = p.parse_args()
    made = sheet()
    if a.check:
        same = os.path.exists(FILE) and np.array_equal(np.asarray(Image.open(FILE)), np.asarray(made))
        print("look_sheet.png: " + ("as this script makes it" if same else "NOT as this script makes it"))
        return 0 if same else 1
    made.save(a.out, optimize=True)
    print(a.out, made.size, os.path.getsize(a.out), "bytes")
    return 0


if __name__ == "__main__":
    sys.exit(main())
