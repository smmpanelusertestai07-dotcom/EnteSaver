#!/usr/bin/env python3
"""The pictures of the app's own look (design/STYLE_SPEC.txt), painted by this script with numpy + Pillow: no photo, no
model, no outside service. Deterministic: every run gives the same files.

  banners   banner_3 HIVE and banner_5 SHARDS: the shapes of LoneWolfArena/tools/media/make_banners.py in flood teal (the
            marigold of the first ones is kept for rewards)
  fire      v_fire, the FIRE button's sign: a rifle round that points to the upper left and two pale sparks, white on nothing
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
def fire(out):
    n, k = 192, 8                           # its size, and how much finer it is drawn
    c, q = np.cos(np.radians(45)), np.sin(np.radians(45))

    def at(along, across):
        """A point of the round, which lies from the lower right (its foot) to the upper left (its tip)."""
        return ((n / 2 - 4 - along * c + across * q) * k, (n / 2 - 4 - along * q - across * c) * k)

    def body(draw, *half):
        """One solid piece: (along, half its width there) from its foot to its head."""
        draw.polygon([at(a, w) for a, w in half] + [at(a, -w) for a, w in reversed(half)], fill=255)

    round_, sparks = Image.new("L", (n * k, n * k), 0), Image.new("L", (n * k, n * k), 0)
    d = ImageDraw.Draw(round_)
    body(d, (-88, 18), (-85, 21), (-78, 21))                                                          # the foot's rim
    body(d, (-72, 17), (-69, 21), (6, 19.5), (20, 13), (27, 13))                                       # the case and its shoulder
    tip = np.linspace(0, 1, 40)
    body(d, *[(32 + 60 * t, 12.5 * (1 - t ** 2.1) ** 0.8) for t in tip])                               # the bullet
    d = ImageDraw.Draw(sparks)
    for side, size in ((1, 1.0), (-1, 0.74)):                                                          # a spark of four points on each side
        x, y = at(-52, side * 49)
        pts = []
        for i in range(8):
            a = np.radians(45 * i + 12)
            r = (29 if i % 4 == 0 else 22 if i % 2 == 0 else 7.5) * size * k
            pts.append((x + np.sin(a) * r, y - np.cos(a) * r))
        d.polygon(pts, fill=255)
    a = np.asarray(round_.resize((n, n), Image.BOX)).astype(float)
    b = np.asarray(sparks.resize((n, n), Image.BOX)).astype(float) * 0.55                              # they are paler than the round
    out_img = np.full((n, n, 4), 255, np.uint8)
    out_img[..., 3] = np.maximum(a, b).round()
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
