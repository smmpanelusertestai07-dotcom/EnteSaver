"""The flood's sign, Resources/Art/Hud/v_zone.png: two waves and the rain that falls on them, white on nothing (the game tints
it), 192 x 192 like the match's other signs. It stands beside DRY GROUND under the small map, on the plate of who was taken by the
flood and in HOW TO PLAY. Drawn by this script alone, the same file every time:

usage: python3 Tools/look/make_flood.py [--out folder]"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw

N, K = 192, 8                               # its size, and how much finer it is drawn
HERE = os.path.dirname(os.path.abspath(__file__))
FILE = os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Art", "Hud", "v_zone.png")


def wave(draw, middle, thick):
    """One wave from side to side round `middle` px down: a line as thick everywhere, with round ends."""
    for x in np.linspace(20, N - 20, 900):
        y = middle - 9.5 * np.sin((x - 20) / (N - 40) * 5 * np.pi)
        draw.ellipse([(x - thick / 2) * K, (y - thick / 2) * K, (x + thick / 2) * K, (y + thick / 2) * K], fill=255)


def drop(draw, x, y, long):
    """A drop of rain, its round end down, that falls from the right."""
    r, lean = 9.5, 0.36
    a = np.linspace(np.pi * -0.02, np.pi * 1.02, 40) + lean * 0.5
    round_end = [(x + r * np.cos(t), y + r * np.sin(t)) for t in a]
    draw.polygon([(p * K, q * K) for p, q in round_end + [(x + lean * long, y - long)]], fill=255)


def main():
    img = Image.new("L", (N * K, N * K), 0)
    draw = ImageDraw.Draw(img)
    for x, y, long in ((42, 62, 42), (90, 80, 46), (138, 60, 42)):
        drop(draw, x, y, long)
    wave(draw, 122, 17)
    wave(draw, 161, 17)
    out = np.full((N, N, 4), 255, np.uint8)
    out[..., 3] = np.asarray(img.resize((N, N), Image.BOX))
    to = os.path.join(sys.argv[sys.argv.index("--out") + 1], "v_zone.png") if "--out" in sys.argv else FILE
    Image.fromarray(out).save(to, optimize=True)
    print(os.path.basename(to), N, "x", N)


if __name__ == "__main__":
    main()
