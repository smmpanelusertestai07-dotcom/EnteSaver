#!/usr/bin/env python3
"""The pictures of the game's own look, made from nothing but arithmetic (numpy, Pillow): ours, no photo and no other
picture goes in. Each is the same every time (its random numbers are seeded), so a picture can be made again and checked.

  python3 Tools/art/make_pictures.py                 make every picture where the game loads it (Resources/Art/Textures)
  python3 Tools/art/make_pictures.py --out <folder>  make them there instead (to look at)
  python3 Tools/art/make_pictures.py --check         say whether the game's files are what this script makes (exit 1: not)
  ... <name> <name>                                  only those

The names and what they are:
  sandbags      512 x 512    the shield wall's jute bags in running bond, 2 bags x 4 rows a tile (1.24 m x 0.96 m); it repeats
                             both ways, its light from above is painted in, one bag in three has the faded green stripe jute
                             sacks are woven with

The colours are the style's: clay 8F8069, river green 6B7F70, old cream CFC4AB, slate 6E787C, brick 96685A, bottle green
55695C; loud are only flood teal 0FA69B and vermilion E8452C."""
import argparse
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
TEXTURES = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Art", "Textures"))

CLAY, RIVER, CREAM, SLATE = (143, 128, 105), (107, 127, 112), (207, 196, 171), (110, 120, 124)
BRICK, BOTTLE = (150, 104, 90), (85, 105, 92)
TEAL, VERMILION, INK = (15, 166, 155), (232, 69, 44), (14, 35, 41)


# ---------------------------------------------------------------- helpers (every one of them repeats over the picture)

def rgb(c):
    return np.array(c, float) / 255.0


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def noise(h, w, beta, rng, low=1.0, high=None, stretch=(1.0, 1.0)):
    """Noise that repeats: its waves' strength falls with their number to the power beta. Mean 0, spread 1.
    stretch (x, y): over 1 along x makes its spots long along y."""
    fx, fy = np.meshgrid(np.fft.fftfreq(w, 1.0 / w), np.fft.fftfreq(h, 1.0 / h))
    f = np.hypot(fx * stretch[0], fy * stretch[1])
    amount = np.zeros_like(f)
    amount[f > 0] = f[f > 0] ** -beta
    amount[f < low] = 0.0
    if high is not None:
        amount *= np.exp(-(f / high) ** 2)
    waves = amount * (rng.standard_normal((h, w)) + 1j * rng.standard_normal((h, w)))
    n = np.fft.ifft2(waves).real
    n -= n.mean()
    return n / n.std()


def picture(a):
    return Image.fromarray((np.clip(a, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8))


# ---------------------------------------------------------------- the shield wall's bags

def sandbags(size=512, rows=4, per_row=2, seed=27):
    """Filled jute bags, lying: each a flat cushion with round corners, sunk a little into the one below, its weave, a sewn
    end, dust on top and damp below."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:size, 0:size].astype(float) + 0.5
    bag_w, bag_h = size / per_row, size / rows
    # the bags' outlines are never straight
    wave_x = noise(size, size, 1.6, rng, low=2, high=10) * 3.0
    wave_y = noise(size, size, 1.6, rng, low=2, high=10) * 3.4
    px, py = x + wave_x, y + wave_y
    row = np.floor(py / bag_h).astype(int) % rows
    shift = np.where(row % 2 == 0, 0.0, bag_w * 0.5) + np.array([0.0, 9.0, -7.0, 5.0])[row]
    along = (px - shift) / bag_w
    col = np.floor(along).astype(int) % per_row
    u = (along - np.floor(along)) * 2.0 - 1.0                      # -1 .. 1 along the bag
    v = (py / bag_h - np.floor(py / bag_h)) * 2.0 - 1.0            # -1 (top) .. 1 (bottom)
    bag = row * per_row + col

    # how full the bag is at a place: 1 in its middle, 0 at its outline
    edge = np.maximum(np.abs(u) ** 9.0 + np.abs(v * (0.985 + 0.07 * u * u)) ** 4.6, 1e-6)
    full = np.sqrt(np.clip(1.0 - edge, 0.0, 1.0))
    gap = 1.0 - smooth(0.0, 0.40, full)

    # the light from above, painted in: the top of a bag faces it, the lower third is in its own shade
    lie = np.sign(v) * np.abs(v) ** 1.7
    light = 1.03 - 0.20 * smooth(-0.2, 1.0, lie) + 0.09 * (1.0 - smooth(-1.0, -0.35, lie))
    folds = noise(size, size, 1.5, rng, low=5, high=34, stretch=(0.55, 1.0))
    light *= 1.0 + 0.035 * folds * smooth(0.1, 0.6, full)

    # each bag its own cloth: clay, washed cream, damp
    cloth = np.array([(0.690, 0.606, 0.474), (0.742, 0.676, 0.555), (0.652, 0.572, 0.452), (0.704, 0.634, 0.508),
                      (0.752, 0.690, 0.574), (0.668, 0.584, 0.452), (0.716, 0.640, 0.508), (0.682, 0.606, 0.482)])
    colour = cloth[bag]

    # the weave: threads up and across, one over the other, thicker and thinner by turns
    period = 4.0
    tx, ty = x / period, y / period
    over = np.where((np.floor(tx) + np.floor(ty)) % 2 == 0, np.cos((ty % 1.0 - 0.5) * np.pi), np.cos((tx % 1.0 - 0.5) * np.pi))
    slub = noise(size, size, 0.6, rng, low=20, stretch=(0.25, 1.0)) + noise(size, size, 0.6, rng, low=20, stretch=(1.0, 0.25))
    weave = 1.0 + 0.085 * (over - 0.64) * 2.0 + 0.030 * slub
    colour = colour * weave[..., None]

    # the woven stripes of some sacks: two faded green lines along the bag
    straight = ((y + 0.35 * wave_y) / bag_h - np.floor(py / bag_h)) * 2.0 - 1.0
    line = np.maximum(smooth(0.062, 0.040, np.abs(straight + 0.24)), smooth(0.062, 0.040, np.abs(straight + 0.06)))
    fade = np.clip(0.60 + 0.16 * noise(size, size, 1.0, rng, low=6, high=60), 0.0, 0.85)
    line = line * fade * np.isin(bag, (1, 4, 6)) * smooth(0.99, 0.93, np.abs(u))
    colour = colour * (1.0 - line[..., None]) + rgb(BOTTLE) * 1.06 * weave[..., None] * line[..., None]

    # the sewn end: a seam across the bag near its right end and its stitches
    seam_at = 0.80 + 0.012 * noise(size, size, 1.4, rng, low=3, high=20)
    seam = np.exp(-((u - seam_at) / 0.012) ** 2)
    stitch = np.exp(-((u - seam_at) / 0.034) ** 2) * (np.sin(v * np.pi * 9.0 + bag) > 0.25)
    inside = smooth(0.25, 0.55, full)
    colour = colour * (1.0 - 0.26 * seam * inside)[..., None]
    colour = colour * (1.0 - (0.42 * stitch * inside)[..., None]) + np.array([0.80, 0.75, 0.64]) * (0.42 * stitch * inside)[..., None]

    colour = colour * light[..., None]
    # damp and mud in the lower part, dust on top
    damp = smooth(0.15, 0.95, v + 0.25 * noise(size, size, 1.3, rng, low=3, high=40)) * 0.20
    colour *= (1.0 - damp)[..., None] * (1.0 - np.array([0.0, 0.02, 0.06]) * damp[..., None] * 3.0)
    dust = smooth(-0.35, -0.95, v) * (0.5 + 0.3 * noise(size, size, 1.0, rng, low=4)) * 0.16
    colour = colour * (1.0 - np.clip(dust, 0, 0.3))[..., None] + np.array([0.80, 0.74, 0.62]) * np.clip(dust, 0, 0.3)[..., None]
    # the gaps between the bags: dark and warm, never black
    dark = np.array([0.235, 0.200, 0.158])
    colour = colour * (1.0 - gap[..., None]) + dark * gap[..., None]
    return picture(colour)


PICTURES = {"sandbags": sandbags}


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--out", default=TEXTURES)
    p.add_argument("--check", action="store_true")
    p.add_argument("names", nargs="*")
    a = p.parse_args()
    wrong = [n for n in a.names if n not in PICTURES]
    if wrong:
        p.error("no picture " + ", ".join(wrong) + " (there are " + ", ".join(PICTURES) + ")")
    bad = 0
    for name in a.names or PICTURES:
        made, path = PICTURES[name](), os.path.join(a.out, name + ".png")
        if not a.check:
            made.save(path, optimize=True)
            print(name, made.size, made.mode, os.path.getsize(path), "bytes")
            continue
        try:
            has = Image.open(path)
        except OSError:
            has = None
        # (an 8-bit step apart at most: another numpy may round a wave's sum the other way)
        same = has is not None and has.size == made.size and has.mode == made.mode \
            and int(np.abs(np.asarray(has, int) - np.asarray(made, int)).max()) <= 1
        print(name, "as made" if same else "NOT what this script makes")
        bad += not same
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
