"""The 2x sight of the GROZA and the SKS, Resources/Art/Look/sight_2x.png: one looks through it while aiming (UI.Hud/HUD.Sight.cs). A
ring of worn gunmetal round a clear window, its rim enamelled in bottle green and rubbed bare where hands and slings touch it, three
screws in its face, a short plain rail below, and a shade inside the glass's edge. No mark is in it: the game draws the nail and the
diamond. Drawn by this script alone from numbers (numpy + Pillow), the same file every time:

usage: python3 Tools/look/make_sight.py [--out folder]"""
import os
import sys

import numpy as np
from PIL import Image

N, K = 512, 4                                # its size, and how much finer it is drawn
HALF = 290.0                                 # what half of it shows, in pixels of a picture 960 high (HUD.Sight.cs SIGHT_HALF)
WINDOW, BODY, SHADE = 215.0, 270.0, 40.0     # the window's and the body's radius, how far in from the window's edge the shade reaches
METAL, GREEN, BARE = (0x1B, 0x21, 0x24), (0x55, 0x69, 0x5C), (0x8C, 0x93, 0x90)
INK = (0x07, 0x0E, 0x11)
HERE = os.path.dirname(os.path.abspath(__file__))
FILE = os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Art", "Look", "sight_2x.png")


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def noise(rng, shape, cells):
    """Soft noise 0..1: `cells` lattice points a side, smoothly between them."""
    rows, cols = shape
    grid = rng.random((cells + 1, cells + 1)).astype(np.float32)
    y, x = np.linspace(0, cells, rows, endpoint=False), np.linspace(0, cells, cols, endpoint=False)
    j, i = y.astype(int), x.astype(int)
    v, u = step(0, 1, y - j)[:, None], step(0, 1, x - i)[None, :]
    a, b = grid[j][:, i], grid[j][:, i + 1]
    c, d = grid[j + 1][:, i], grid[j + 1][:, i + 1]
    return ((a * (1 - u) + b * u) * (1 - v) + (c * (1 - u) + d * u) * v).astype(np.float32)


def paint(col, share, tint):
    """`tint` over the colours `col`, as much of it as `share`."""
    for k in range(3):
        col[..., k] += (tint[k] - col[..., k]) * share


def main():
    n = N * K
    rng = np.random.default_rng(1427)
    at = ((np.arange(n, dtype=np.float32) + 0.5) / n * 2.0 - 1.0) * HALF
    x, y = np.meshgrid(at, at)
    r, a = np.hypot(x, y), np.arctan2(y, x)
    blotch, fine = noise(rng, (n, n), 22), noise(rng, (n, n), 110)
    # turned on a lathe: rings of a hair's breadth, the same all round
    rings = np.interp(r, np.linspace(0, 420, 1300), rng.random(1300)).astype(np.float32)
    light = -(np.cos(a) * 0.45 + np.sin(a) * 0.89)                # the lamp stands above, a little to the left

    col = np.empty((n, n, 3), np.float32)
    for k in range(3):
        col[..., k] = METAL[k]
    # the face: flat metal, lit a little from above, with a groove round its middle
    col *= (1.12 + 0.34 * light + 0.22 * (rings - 0.5) + 0.16 * (blotch - 0.5))[..., None]
    groove = np.exp(-((r - 238.0) / 1.3) ** 2)
    col *= (1.0 - 0.62 * groove)[..., None]
    paint(col, 0.30 * np.exp(-((r - 240.4) / 1.0) ** 2) * np.clip(0.55 - light, 0, 1.3), (0xB9, 0xC2, 0xC0))
    # the inner slope down to the glass: dark, with one bright line where it turns
    paint(col, step(222.5, 219.0, r), INK)
    paint(col, 0.75 * np.exp(-((r - 222.8) / 0.9) ** 2) * (0.42 - 0.34 * light), (0xD8, 0xDE, 0xDA))
    # the rim: a slope with enamel on it, bright above and dark below, rubbed bare at its edge
    rim = step(251.5, 253.5, r)
    shine = 1.0 + 0.55 * light
    enamel = [GREEN[k] * shine * (0.94 + 0.12 * fine) for k in range(3)]
    worn = step(0.635, 0.685, blotch * 0.60 + fine * 0.40 + 0.15 * step(259.0, 269.5, r))
    for k in range(3):
        rubbed = BARE[k] * (0.62 + 0.42 * light) * (0.86 + 0.28 * fine)
        col[..., k] += ((enamel[k] * (1 - worn) + rubbed * worn) - col[..., k]) * rim
    paint(col, 0.8 * np.exp(-((r - 252.0) / 1.1) ** 2), INK)
    paint(col, 0.50 * np.exp(-((r - 260.5) / 2.2) ** 2) * np.clip(light, 0, 1), (0xE6, 0xEC, 0xDF))
    paint(col, 0.75 * step(266.0, 270.0, r) * np.clip(0.35 - light, 0, 1), INK)
    # three screws in the face
    for turn in (-150.0, -30.0, 90.0):
        t = np.radians(turn)
        sx, sy = x - 238.0 * np.cos(t), y - 238.0 * np.sin(t)
        d = np.hypot(sx, sy)
        head = step(7.4, 6.6, d)
        paint(col, 0.85 * step(9.0, 7.0, d), INK)
        paint(col, head, tuple(v * 0.62 for v in BARE))
        paint(col, head * 0.55 * np.clip((-sy * 0.89 - sx * 0.45) / 7.0, 0, 1), (0xDF, 0xE4, 0xE0))
        slot = np.radians(turn * 1.7 + 25.0)
        paint(col, head * step(1.7, 1.0, np.abs(sx * np.sin(slot) - sy * np.cos(slot))), INK)

    # the rail below: a short block with two grooves across, behind the ring
    wide = 58.0 + (y - 255.0) * 0.35
    block = step(wide + 0.7, wide - 0.7, np.abs(x)) * step(228.0, 232.0, y) * step(HALF - 1.0, HALF - 2.4, y)
    rail = np.empty((n, n, 3), np.float32)
    for k in range(3):
        rail[..., k] = METAL[k] * (1.18 - 0.9 * step(262.0, 292.0, y) + 0.2 * (fine - 0.5))
    paint(rail, 0.6 * np.exp(-((y - 272.6) / 0.9) ** 2), (0x9A, 0xA3, 0xA0))
    paint(rail, 0.85 * np.exp(-((y - 280.0) / 1.5) ** 2), INK)
    paint(rail, 0.55 * step(wide - 3.4, wide - 0.8, np.abs(x)), INK)
    inside = step(BODY + 0.6, BODY - 0.6, r)
    col = rail * (1 - inside[..., None]) + col * inside[..., None]
    # (the ring throws its shade on the rail)
    col *= (1.0 - 0.6 * (1 - inside) * step(277.0, 269.5, r))[..., None]

    body = step(WINDOW - 0.6, WINDOW + 0.6, r)
    whole = np.maximum(inside, block) * body
    glass = 0.45 * step(WINDOW - SHADE, WINDOW, r) * (1 - body)
    alpha = np.clip(whole + glass, 0, 1)
    for k in range(3):
        col[..., k] = col[..., k] * whole + INK[k] * glass
    out = np.dstack([np.clip(col, 0, 255), alpha * 255.0]).reshape(N, K, N, K, 4).mean(axis=(1, 3))       # (colours times alpha)
    share = np.maximum(out[..., 3:4] / 255.0, 1e-4)
    out[..., :3] = np.where(out[..., 3:4] > 0.5, out[..., :3] / share, INK)
    to = os.path.join(sys.argv[sys.argv.index("--out") + 1], "sight_2x.png") if "--out" in sys.argv else FILE
    Image.fromarray(np.clip(np.rint(out), 0, 255).astype(np.uint8)).save(to, optimize=True)
    print(os.path.basename(to), N, "x", N)


if __name__ == "__main__":
    main()
