#!/usr/bin/env python3
"""The pictures of the app's own look (design/STYLE_SPEC.txt), painted by this script with numpy + Pillow: no photo, no
model, no outside service. Deterministic: every run gives the same files.

  banners   banner_3 HIVE and banner_5 SHARDS: the shapes of LoneWolfArena/tools/media/make_banners.py in flood teal (the
            marigold of the first ones is kept for rewards)
  fire      v_fire, the FIRE button's sign: a muzzle flash of six points round the open muzzle, white on nothing
  bags      v_wall, the shield wall's sign: a low wall of sand bags, white on nothing

The files go to Unity's Assets/WolfArena/Resources/Art (their .meta stay as they are; UiArtTests names every picture that
is ours). A file whose pixels did not change is not written again.
usage: python3 Tools/look/make_look.py [banners fire bags ...] [--out folder]   (no name: all of them)"""
from __future__ import annotations

import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Art"))
MEDIA = os.path.normpath(os.path.join(HERE, "..", "..", "..", "tools", "media"))

# the game's colours (UI/Palette.cs)
TEAL, TEAL_LINE, TEAL_DEEP = (15, 166, 155), (63, 224, 197), (10, 111, 104)


def save(img, *names, out=None):
    """The picture under Art (or `out`), only when its pixels changed."""
    path = os.path.join(out, names[-1]) if out else os.path.join(ART, *names)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    if os.path.exists(path):
        old = Image.open(path)
        if old.mode == img.mode and old.size == img.size and np.array_equal(np.asarray(old), np.asarray(img)):
            print("same ", names[-1])
            return
    img.save(path, optimize=True)
    print("wrote", names[-1], "%.0f KB" % (os.path.getsize(path) / 1024))


# ---------------------------------------------------------------- the two banners
def banners(out):
    sys.path.insert(0, MEDIA)
    import make_banners as mb
    warm_add = mb.add

    def cool(c):
        """A warm light colour as the teal of the same brightness and strength; a grey one stays."""
        c = np.asarray(c, np.float32)
        top = float(c.max())
        strong = 0.0 if c[0] <= c[2] else 1.0 - float(c.min()) / max(top, 1.0)
        return (np.array([1.0, 1.0, 1.0]) * (1 - strong) + np.array([0.06, 0.88, 0.80]) * strong) * top

    mb.add = lambda col, field, color, k=1.0: warm_add(col, field, cool(color), k)
    mb.GOLD = np.array(TEAL_LINE, np.float32) * 0.8
    mb.AMBER = np.array(TEAL, np.float32)
    mb.EMBER = np.array(TEAL_DEEP, np.float32) * 1.3
    for n in (3, 5):        # the same seeds as make_banners.main: the same shapes
        save(mb.finish(mb.BANNERS[n - 1](np.random.default_rng(1000 + n)), 2000 + n), "UI", "banners", "banner_%d.png" % n, out=out)


# ---------------------------------------------------------------- FIRE
FLASH = (95, 78, 90, 74, 93, 80)            # how far its six points reach (px of its 192), from the top round to the right


def fire(out):
    n, k = 192, 8                           # its size, and how much finer it is drawn

    def star(size):
        """The flash's outline, `size` of its full size: six points of uneven length, turned a little."""
        pts = []
        for i, reach in enumerate(FLASH):
            for turn, r in ((60 * i + 10, reach), (60 * i + 40, 40)):
                a = np.radians(turn)
                pts.append(((n / 2 + np.sin(a) * r * size) * k, (n / 2 - np.cos(a) * r * size) * k))
        return pts

    img = Image.new("L", (n * k, n * k), 0)
    draw = ImageDraw.Draw(img)
    for size, ink in ((1.0, 255), (0.62, 0), (0.39, 255)):     # the flame, the dark gap in it, the bright core
        draw.polygon(star(size), fill=ink)
    # worn points: blurred by a pixel or so and cut again
    soft = np.asarray(img.filter(ImageFilter.GaussianBlur(1.3 * k))) > 118
    out_img = np.full((n, n, 4), 255, np.uint8)
    out_img[..., 3] = np.asarray(Image.fromarray((soft * 255).astype(np.uint8)).resize((n, n), Image.BOX))
    save(Image.fromarray(out_img), "Hud", "v_fire.png", out=out)


def bags(out):
    n, k = 192, 8
    img = Image.new("L", (n * k, n * k), 0)
    d = ImageDraw.Draw(img)
    w, h, gap = 54.0, 29.0, 5.0             # a bag, and what is between two
    for row, (count, x0) in enumerate(((3, 10.0), (2, 10.0 + (w + gap) * 0.5), (3, 10.0), (2, 10.0 + (w + gap) * 0.5))):
        y = 158.0 - row * (h + gap * 0.6)
        whole = [(x0 + i * (w + gap), w) for i in range(count)]
        if count == 2:                      # the bond's half bags at both ends
            whole = [(10.0, (w - gap) * 0.5)] + whole + [(whole[-1][0] + w + gap, (w - gap) * 0.5)]
        if row == 3:                        # the top row is shorter
            whole = whole[1:-1]
        for x, wide in whole:
            # a filled bag: round ends, its middle a little higher than they are
            t = np.linspace(0, 2 * np.pi, 97)
            c, q = np.cos(t), np.sin(t)
            px = x + wide / 2 + np.sign(c) * np.abs(c) ** 0.42 * wide / 2
            sag = 1.6 * (np.abs(c) ** 2) * (q < 0)
            py = y - h / 2 + np.sign(q) * np.abs(q) ** 0.62 * h / 2 + sag
            d.polygon([(a * k, b * k) for a, b in zip(px, py)], fill=255)
    a = np.asarray(img.resize((n, n), Image.BOX))
    out_img = np.full((n, n, 4), 255, np.uint8)
    out_img[..., 3] = a
    save(Image.fromarray(out_img), "Hud", "v_wall.png", out=out)


PARTS = {"banners": banners, "fire": fire, "bags": bags}


def main():
    args = sys.argv[1:]
    out = None
    if "--out" in args:
        out = args[args.index("--out") + 1]
        del args[args.index("--out"):args.index("--out") + 2]
    for name in args or list(PARTS):
        if name not in PARTS:
            sys.exit("no part %r: %s" % (name, ", ".join(PARTS)))
        PARTS[name](out)


if __name__ == "__main__":
    main()
