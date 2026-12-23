#!/usr/bin/env python3
"""The pictures of the app's own look (design/STYLE_SPEC.txt), painted by this script with numpy + Pillow: no photo, no
model, no outside service. Deterministic: every run gives the same files.

  banners   banner_3 HIVE and banner_5 SHARDS: the shapes of LoneWolfArena/tools/media/make_banners.py in flood teal (the
            marigold of the first ones is kept for rewards)

The files go to Unity's Assets/WolfArena/Resources/Art (their .meta stay as they are; UiArtTests names every picture that
is ours). A file whose pixels did not change is not written again.
usage: python3 Tools/look/make_look.py [banners ...] [--out folder]   (no name: all of them)"""
from __future__ import annotations

import os
import sys

import numpy as np
from PIL import Image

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


PARTS = {"banners": banners}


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
