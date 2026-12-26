#!/usr/bin/env python3
"""The pictures of the game's own look, made from nothing but arithmetic (numpy, Pillow): ours, no photo and no other
picture goes in; the letters are the game's own fonts (Resources/Fonts, SIL Open Font License). Each is the same every time
(its random numbers are seeded), so a picture can be made again and checked.

  python3 Tools/art/make_pictures.py                 make every picture where the game loads it (Resources/Art/Textures)
  python3 Tools/art/make_pictures.py --out <folder>  make them there instead (to look at)
  python3 Tools/art/make_pictures.py --check         say whether the game's files are what this script makes (exit 1: not)
  ... <name> <name>                                  only those

The names and what they are:
  sandbags      512 x 512    the shield wall's jute bags in running bond, 2 bags x 4 rows a tile (1.24 m x 0.96 m); it repeats
                             both ways, its light from above is painted in, one bag in three has the faded blue stripe jute
                             sacks are woven with
  hazard_stripes 1024 x 256  river gauge boards lying on their side: 4 m along, a board each half metre across (the picture is a
                             metre high); a dark block every 20 cm, a bar each half metre, the metres' numbers, one red mark, the
                             danger level. It repeats both ways. (The name is the Godot game's, which had stripes there.)
  signs         1024 x 512   the enamel plates, 4 x 2 of 256: A, B, 1, 2; a small gauge board, a painted arrow, a plate with an
                             arrow (the way out of a start), SAFE; see-through around them
  floor_hatch   1024 x 512   left: the frame painted round a place on the floor, with a mark every sixteenth, worn by feet and
                             wheels, see-through inside. Right: the hall's number, a 9, brushed on by hand, 470 pixels high
  floor_way     512 x 256    a length of the ways painted on the floor, 4.6 m along and 1.8 m across: harbour blue with a white line
                             along each side, thin where the trolleys roll, chipped at its ends, the bare floor in its holes
  window_view   1024 x 128   what lies outside the hall's windows: 18 m of the harbour on a sunny day after rain, white clouds over a blue
                             sea, the white town with its red roofs and palms, three wall bays with three windows each; it goes on
                             from its right edge to its left
  roof_sky      1024 x 512   the hall's glass roof from below: 24 m along the hall and 12 m up the slope, the blue sky and its white clouds
                             behind white glazing bars, a white painted sheet over each truss. It repeats both ways
  muzzle_flash  256 x 256    a shot's fire, 2 x 2 of 128: four single bursts, each of its own fat rays and with one long tongue to the
                             right; nearly white over half their width, marigold round it, vermilion at the edge, a soft light in the
                             air round them (the game shows one of them a shot, its tongue along the barrel)

The colours are the style's, a harbour town on a sunny day: warm white F2EEE2, harbour blue 2F6FA8, sky blue 8FB9D8, brick B4543F,
wood; nothing is green but the palms outside, and small red marks are vermilion E8452C."""
import argparse
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
RESOURCES = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources"))
TEXTURES = os.path.join(RESOURCES, "Art", "Textures")

CLAY, CREAM = (143, 128, 105), (207, 196, 171)          # the jute bags' and the old marks' own
WHITE, BLUE, SKY, BRICK = (242, 238, 226), (47, 111, 168), (143, 185, 216), (180, 84, 63)
VERMILION, INK = (232, 69, 44), (14, 35, 41)
MARIGOLD, HOT = (240, 162, 28), (255, 246, 220)      # a shot's fire alone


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

    # the woven stripes of some sacks: two faded blue lines along the bag
    straight = ((y + 0.35 * wave_y) / bag_h - np.floor(py / bag_h)) * 2.0 - 1.0
    line = np.maximum(smooth(0.062, 0.040, np.abs(straight + 0.24)), smooth(0.062, 0.040, np.abs(straight + 0.06)))
    fade = np.clip(0.60 + 0.16 * noise(size, size, 1.0, rng, low=6, high=60), 0.0, 0.85)
    line = line * fade * np.isin(bag, (1, 4, 6)) * smooth(0.99, 0.93, np.abs(u))
    colour = colour * (1.0 - line[..., None]) + rgb(BLUE) * 1.06 * weave[..., None] * line[..., None]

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


# ---------------------------------------------------------------- the river gauge, the enamel plates, the places on the floor

PAINTED = os.path.normpath(os.path.join(HERE, "..", "..", "..", "assets", "fonts"))


def letters(font, size):
    """The letters painted in the world (gauge boards, plates, wall numbers) are the first game's, not the pages'."""
    return ImageFont.truetype(os.path.join(PAINTED, font + ".ttf"), size)


def worn(im, rng, much, under=(118, 112, 101), grain=0.05):
    """Old enamel: chipped down to dull metal here and there, a little uneven all over. The see-through part stays as it is."""
    a = np.asarray(im.convert("RGBA")).astype(float) / 255.0
    h, w = a.shape[:2]
    spots = noise(h, w, 1.5, rng, low=4, high=70)
    fine = noise(h, w, 0.7, rng, low=24)
    chipped = smooth(2.45 - much, 2.75 - much, spots + 0.45 * fine)
    tone = 1.0 + grain * 0.5 * noise(h, w, 1.7, rng, low=1, high=14) + grain * 0.35 * fine
    a[..., :3] = a[..., :3] * tone[..., None] * (1.0 - chipped[..., None]) + (rgb(under) * (1.0 + 0.10 * fine)[..., None]) * chipped[..., None]
    return picture(a)


def hazard_stripes(w=1024, h=256, seed=5):
    """River gauge boards on their side, 256 pixels a metre: two of half a metre, one under the other."""
    m, board = w / 4.0, h // 2
    im = Image.new("RGB", (w, board), WHITE)
    d = ImageDraw.Draw(im)
    for k in range(20):
        d.rectangle((round(k * 0.2 * m), 0, round((k * 0.2 + 0.1) * m) - 1, round(0.10 * m)), fill=INK)      # the blocks along its edge
    for k in range(8):
        x = round(k * 0.5 * m)
        d.rectangle((x, 0, x + 8, round((0.29 if k % 2 == 0 else 0.20) * m)), fill=INK)                      # a bar each half metre
    for k in range(4):
        d.text(((k + 0.115) * m, 0.222 * m), str(k + 1), font=letters("number", 62), fill=INK, anchor="lm")
    x = round(3.80 * m)
    d.rectangle((x, 0, x + round(0.08 * m), round(0.40 * m)), fill=VERMILION)                                 # the danger level
    d.rectangle((0, board - 7, w, board), fill=INK)                                                           # the board's lower edge
    both = Image.new("RGB", (w, h))
    both.paste(im, (0, 0))
    both.paste(im, (0, board))
    return worn(both, np.random.default_rng(seed), 0.20, under=(150, 158, 164)).convert("RGB")


def plate(size, box, corner, fill, edge, rivets=True):
    """An enamel plate: its colour, a line round it, a rivet in each corner."""
    big = 4
    im = Image.new("RGBA", (size * big, size * big), fill + (0,))
    d = ImageDraw.Draw(im)
    x0, y0, x1, y1 = (v * big for v in box)
    d.rounded_rectangle((x0, y0, x1, y1), corner * big, fill=fill + (255,))
    inset = 10 * big
    d.rounded_rectangle((x0 + inset, y0 + inset, x1 - inset, y1 - inset), (corner - 7) * big, outline=edge + (255,), width=5 * big)
    if rivets:
        for cx in (x0 + 25 * big, x1 - 25 * big):
            for cy in (y0 + 25 * big, y1 - 25 * big):
                d.ellipse((cx - 5 * big, cy - 5 * big, cx + 5 * big, cy + 5 * big), fill=edge + (255,))
    return im.resize((size, size), Image.LANCZOS)


def signs(cell=256, seed=8):
    """The plates' sheet: big plain letters and numbers, no slanted plate, no warning triangle. A is the blue end of the hall and B the
    brick one; the way out is a white plate with a blue arrow."""
    rng = np.random.default_rng(seed)
    light, blue, brick = WHITE, (44, 98, 152), (170, 74, 56)
    whole = (12, 12, cell - 12, cell - 12)

    def word(im, text, font, size, colour, dy=0.0):
        ImageDraw.Draw(im).text((cell / 2, cell / 2 + dy), text, font=letters(font, size), fill=colour + (255,), anchor="mm")
        return im

    def arrow(im, colour, x0, x1, half, shaft, head):
        big = 4
        a = Image.new("L", (cell * big, cell * big), 0)
        cy = cell / 2
        ImageDraw.Draw(a).polygon([(x * big, y * big) for x, y in (
            (x0, cy - shaft), (x1 - head, cy - shaft), (x1 - head, cy - half), (x1, cy), (x1 - head, cy + half), (x1 - head, cy + shaft),
            (x0, cy + shaft))], fill=255)
        im.paste(Image.new("RGBA", im.size, colour + (255,)), (0, 0), a.resize(im.size, Image.LANCZOS))
        return im

    board = plate(cell, (76, 8, 180, 248), 12, light, INK, rivets=False)
    d = ImageDraw.Draw(board)
    for k in range(9):
        y = 27 + k * 23
        d.rectangle((92 if k % 2 == 0 else 128, y, 128 if k % 2 == 0 else 164, y + 22), fill=INK + (255,))
    d.rectangle((92, 92, 164, 102), fill=VERMILION + (255,))
    cells = [word(plate(cell, whole, 26, blue, light), "A", "ui_bold", 236, light, 2),
             word(plate(cell, whole, 26, brick, light), "B", "ui_bold", 236, light, 2),
             word(plate(cell, whole, 26, light, INK), "1", "number", 268, INK, 14),
             word(plate(cell, whole, 26, light, INK), "2", "number", 268, INK, 14),
             board,
             arrow(Image.new("RGBA", (cell, cell), light + (0,)), light, 18, 238, 66, 24, 88),
             arrow(plate(cell, (12, 52, 244, 204), 24, light, blue), blue, 48, 208, 44, 15, 62),
             word(plate(cell, (8, 62, 248, 194), 22, blue, light, rivets=False), "SAFE", "ui_bold", 98, light, 2)]
    sheet = Image.new("RGBA", (cell * 4, cell * 2), light + (0,))
    for i, c in enumerate(cells):
        sheet.paste(worn(c, rng, 0.12, under=(150, 158, 164)), (i % 4 * cell, i // 4 * cell))
    return sheet


def floor_hatch(size=512, seed=11):
    """A white frame on the floor, a mark every sixteenth and a longer one every quarter, an angle in each corner; nothing
    slanted."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:size, 0:size].astype(float) + 0.5
    near_x, near_y = np.minimum(x, size - x), np.minimum(y, size - y)
    edge = np.minimum(near_x, near_y)
    a = smooth(4.0, 5.5, edge) * smooth(18.5, 17.0, edge)
    for k in range(1, 16):
        at = k * size / 16.0
        deep = 44.0 if k % 4 == 0 else 29.0
        for along, away in ((x, near_y), (y, near_x)):
            a = np.maximum(a, smooth(3.6, 2.4, np.abs(along - at)) * smooth(deep + 1.0, deep - 1.0, away) * smooth(16.0, 18.0, away))
    for p, q in ((near_x, near_y), (near_y, near_x)):
        a = np.maximum(a, smooth(30.0, 31.5, p) * smooth(41.0, 39.5, p) * smooth(30.0, 31.5, q) * smooth(100.0, 98.0, q))
    gone = smooth(0.55, 1.25, noise(size, size, 1.4, rng, low=3, high=90) + 0.5 * noise(size, size, 0.6, rng, low=30))
    a = a * (1.0 - 0.94 * gone) * (0.90 + 0.05 * noise(size, size, 0.8, rng, low=8))
    out = np.empty((size, size * 2, 4))
    out[..., :3] = rgb(WHITE)
    out[:, :size, 3] = np.clip(a, 0.0, 0.94)
    number, tone = painted_number("9", size)
    out[:, size:, :3] *= tone[..., None]
    out[:, size:, 3] = number
    return picture(out)


def floor_way(w=512, h=256, seed=23):
    """A length of a painted way: rolled on along it, so its hairs run that way; what the floor shows through is where wheels and
    feet have been, and both ends are eaten away, so that two lengths with a gap between them are one old way."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:h, 0:w].astype(float) + 0.5
    across, along = y / h * 1.8, x / w * 4.6                                      # metres
    side, end = np.minimum(across, 1.8 - across), np.minimum(along, 4.6 - along)
    big, fine = noise(h, w, 1.45, rng, low=2, high=60), noise(h, w, 0.6, rng, low=30)
    hairs = noise(h, w, 1.0, rng, low=3, high=150, stretch=(1.0, 0.06))           # long along x: the roller went that way
    wheels = np.exp(-((np.abs(across - 0.9) - 0.38) / 0.10) ** 2)
    line = smooth(0.030, 0.040, side) * smooth(0.100, 0.090, side)
    gone = smooth(1.30, 2.05, big + 0.45 * fine + 0.55 * wheels)
    much = (0.88 + 0.03 * hairs + 0.04 * fine - 0.10 * wheels) * (1.0 - 0.93 * gone)
    much *= smooth(0.0, 0.016, side + 0.004 * fine) * smooth(0.0, 0.05, end - 0.09 - 0.045 * big - 0.02 * fine)
    paint = rgb((104, 151, 190)) * (1.0 + 0.035 * hairs + 0.05 * noise(h, w, 1.8, rng, low=1, high=10) + 0.07 * wheels)[..., None]
    out = np.empty((h, w, 4))
    out[..., :3] = paint + (rgb(WHITE) * (1.0 + 0.03 * hairs)[..., None] - paint) * line[..., None]
    out[..., 3] = np.clip(much, 0.0, 0.95)
    return picture(out)


def painted_number(text, size, high=470, seed=9):
    """A number painted on sheet metal with a wide brush: how much paint there is (0..1), and how light it is. In the marks' white:
    the wall's own paint colour is the game's (MapStyle.NumberPaint)."""
    rng = np.random.default_rng(seed)
    font = letters("ui_bold", 1000)
    x0, y0, x1, y1 = font.getbbox(text)
    font = letters("ui_bold", 1000.0 * high / (y1 - y0))
    im = Image.new("L", (size * 4, size * 4), 0)
    big = letters("ui_bold", 4000.0 * high / (y1 - y0))
    x0, y0, x1, y1 = big.getbbox(text)
    ImageDraw.Draw(im).text((size * 2 - (x0 + x1) / 2, size * 2 - (y0 + y1) / 2), text, font=big, fill=255)
    shape = np.asarray(im.resize((size, size), Image.LANCZOS)).astype(float) / 255.0
    # the brush's edge is not quite straight, the paint is thin in places and gone in a few
    soft = np.asarray(im.resize((size, size), Image.LANCZOS).filter(ImageFilter.GaussianBlur(2.2))).astype(float) / 255.0
    edge = smooth(0.40, 0.60, soft + 0.075 * noise(size, size, 0.9, rng, low=6, high=70))
    hairs = noise(size, size, 1.0, rng, low=4, high=160, stretch=(1.0, 0.06))          # long along x: the brush went across
    gone = smooth(1.55, 2.15, noise(size, size, 1.35, rng, low=4, high=90) + 0.45 * noise(size, size, 0.6, rng, low=30))
    much = np.minimum(edge, smooth(0.0, 0.05, shape + soft)) * (0.93 + 0.035 * hairs) * (1.0 - 0.9 * gone)
    tone = 1.0 + 0.045 * hairs + 0.03 * noise(size, size, 1.7, rng, low=1, high=10)
    return np.clip(much, 0.0, 0.97), tone


# ---------------------------------------------------------------- outside the windows

def palm(d, x, foot, top, lean, crown, colour, rng, scale):
    """A coconut palm on `d` (an ImageDraw at `scale` times the size): a thin trunk with a bend, a crown of hanging fronds."""
    k = scale
    trunk = [(x + lean * t * t, foot + (top - foot) * t) for t in np.linspace(0.0, 1.0, 12)]
    for (x0, y0), (x1, y1) in zip(trunk, trunk[1:]):
        d.line([(x0 * k, y0 * k), (x1 * k, y1 * k)], fill=colour, width=max(int(crown * 0.075 * k), 1))
    cx, cy = trunk[-1]
    for angle in np.linspace(-196.0, 16.0, 12) + rng.uniform(-8.0, 8.0, 12):
        a, length = np.radians(angle), crown * rng.uniform(0.80, 1.12)
        fall = crown * rng.uniform(0.62, 0.90)
        t = np.linspace(0.0, 1.0, 14)
        rib = np.stack([cx + np.cos(a) * length * t, cy + np.sin(a) * length * 0.78 * t + fall * t * t * (0.35 + 0.65 * abs(np.cos(a)))], 1)
        along = np.gradient(rib, axis=0)
        along /= np.maximum(np.hypot(along[:, 0], along[:, 1]), 1e-6)[:, None]
        across = np.stack([-along[:, 1], along[:, 0]], 1) * np.where(along[:, :1] >= 0.0, 1.0, -1.0)
        wide = crown * 0.17 * np.sin(np.pi * np.clip(t * 0.90 + 0.10, 0.0, 1.0)) ** 0.8
        ragged = np.where(np.arange(14) % 2 == 0, 1.0, 0.62)
        under = rib + across * (wide * ragged)[:, None]
        over = rib - across * (wide * 0.25)[:, None]
        d.polygon([tuple(q) for q in np.concatenate([over, under[::-1]]) * k], fill=colour)
    d.ellipse([(cx - crown * 0.10) * k, (cy - crown * 0.04) * k, (cx + crown * 0.10) * k, (cy + crown * 0.14) * k], fill=colour)


def heaps(d, x, foot, wide, high, rng):
    """One white heap of a cloud on `d`, a mask: round puffs on a flat foot, highest in its middle."""
    for _ in range(int(16 + wide / 5)):
        o = rng.uniform(-1.0, 1.0)
        size = high * rng.uniform(0.16, 0.34) * (1.15 - 0.5 * abs(o))
        cx, cy = x + o * wide * 0.5, foot - size * 0.5 - rng.uniform(0.0, 1.0) * max(high - 2.0 * size, 0.0) * (1.0 - abs(o) ** 1.6)
        d.ellipse((cx - size * 1.25, cy - size, cx + size * 1.25, min(cy + size, foot)), fill=255)


def window_view(w=1024, h=128, seed=11):
    """The harbour on a sunny day after rain: a clear blue sky with white clouds, a blue sea with a white line of light, the town on its
    headland, white with red roofs, and palms before it. The lightest thing on the hall's walls, never glaring."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:h, 0:w].astype(float) + 0.5
    up, k = 1.0 - y / h, 4                                           # 0 at the sill, 1 at the window's top
    sea = 0.26                                                       # where the sky begins
    sky = np.clip((up - sea) / (1.0 - sea), 0.0, 1.0)[..., None]
    top, middle, low = rgb((62, 142, 212)), rgb((122, 187, 233)), rgb((206, 230, 243))
    colour = low + (middle - low) * smooth(0.0, 0.42, sky) + (top - middle) * smooth(0.35, 1.0, sky)

    def drawn(paint):
        im = Image.new("L", (w * k, h * k), 0)
        paint(ImageDraw.Draw(im))
        return np.asarray(im.resize((w, h), Image.LANCZOS)).astype(float) / 255.0

    def turns(at, wide):                                             # what goes over the picture's edge goes on at the other one
        return [t for t in (-w, 0, w) if at + t + wide > 0 and at + t - wide < w]

    for at, foot, wide, high in ((40, 74, 150, 40), (215, 88, 110, 20), (330, 52, 170, 44), (505, 80, 130, 30), (640, 60, 180, 46),
                                 (800, 86, 120, 22), (905, 48, 140, 36)):
        mask = drawn(lambda d: [heaps(d, (at + t) * k, foot * k, wide * k, high * k, np.random.default_rng(seed * 100 + at)) for t in turns(at, wide)])
        lift = np.clip((foot - y) / high, 0.0, 1.0)[..., None]
        white = rgb((188, 212, 232)) + (rgb((250, 251, 250)) - rgb((188, 212, 232))) * smooth(0.02, 0.5, lift)
        colour += (white - colour) * (0.95 * mask)[..., None]

    # the sea, darker towards the window, with the light on its waves
    water = up < sea
    deep = rgb((44, 118, 178)) + (rgb((104, 172, 214)) - rgb((44, 118, 178))) * smooth(0.0, 1.0, up / sea)[..., None]
    ripple = noise(h, w, 1.1, rng, low=3, high=90, stretch=(1.0, 0.14))
    deep = deep * (1.0 + 0.05 * ripple)[..., None] + 0.16 * smooth(1.2, 2.4, ripple)[..., None]
    colour = np.where(water[..., None], deep, colour)

    # the headland across the water, pale with the air before it, then the town on its shore
    r = noise(4, w, 1.5, rng, low=2, high=14)[0]
    hill = sea + 0.10 + 0.045 * r
    colour += (rgb((134, 176, 206)) - colour) * (smooth(hill + 0.012, hill - 0.012, up) * (up > sea))[..., None]
    walls, roofs, panes = (Image.new("L", (w * k, h * k), 0) for _ in range(3))
    dw, dr, dp = ImageDraw.Draw(walls), ImageDraw.Draw(roofs), ImageDraw.Draw(panes)
    base, at = h * (1.0 - sea) + 1.0, 0.0
    while at < w - 8:
        wide, high = rng.uniform(9.0, 20.0), rng.uniform(5.0, 13.0)
        wide = min(wide, w - at)
        if rng.uniform() < 0.80:
            dw.rectangle((at * k, (base - high) * k, (at + wide) * k, base * k), fill=255)
            dr.polygon([(q * k, v * k) for q, v in ((at - 0.8, base - high), (at + wide + 0.8, base - high), (at + wide - 2.0, base - high - 3.2),
                                                    (at + 2.0, base - high - 3.2))], fill=255)
            for q in np.arange(at + 2.0, at + wide - 2.0, 3.6):
                for v in np.arange(base - high + 2.0, base - 2.5, 4.0):
                    dp.rectangle((q * k, v * k, (q + 1.4) * k, (v + 1.9) * k), fill=255)
        at += wide + rng.uniform(0.0, 5.0)
    for im, tone in ((walls, (244, 240, 230)), (roofs, (206, 104, 78)), (panes, (118, 152, 180))):
        a = np.asarray(im.resize((w, h), Image.LANCZOS)).astype(float) / 255.0
        colour += (rgb(tone) - colour) * (0.92 * a)[..., None]
    picture_ = picture(colour)

    # the palms, drawn at four times the size (three turns of the picture, so that they go over its edge)
    for tone, crown, tops, places in (((104, 150, 128), 9.0, (0.42, 0.52), (70, 238, 392, 520, 700, 985)),
                                      ((52, 112, 78), 17.0, (0.56, 0.78), (128, 168, 590, 812))):
        mask = Image.new("L", (w * k, h * k), 0)
        d = ImageDraw.Draw(mask)
        for x0 in places:
            r = np.random.default_rng(seed * 1000 + x0)
            top_ = h * (1.0 - r.uniform(*tops))
            lean = r.uniform(-14.0, 14.0)
            for turn in (-w, 0, w):
                palm(d, x0 + turn, h * (1.0 - sea * 0.9), top_, lean, crown * np.random.default_rng(x0).uniform(0.85, 1.15), 255,
                     np.random.default_rng(seed * 77 + x0), k)
        mask = np.asarray(mask.resize((w, h), Image.LANCZOS)).astype(float) / 255.0
        a = np.asarray(picture_).astype(float) / 255.0
        a += (rgb(tone) - a) * (0.94 * mask)[..., None]
        picture_ = picture(a)
    return picture_


def roof_sky(w=1024, h=512, seed=17):
    """The glass roof from below: 24 m along the hall and 12 m up its slope. The sky and its clouds are far away and soft; before them stand
    the white bars that hold the panes, few of them, so that the roof is calm behind the trusses: one half way between two trusses and one
    each four metres up; and over each truss, every six metres, lies a sheet of white painted metal."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:h, 0:w].astype(float) + 0.5
    along, up = x / w * 24.0, y / h * 12.0                            # metres
    big, puffs = noise(h, w, 1.9, rng, low=2, high=14, stretch=(1.0, 1.6)), noise(h, w, 1.55, rng, low=5, high=60, stretch=(1.0, 1.6))
    thick = 0.80 * big + 0.42 * puffs
    cover = smooth(0.20, 0.95, thick)
    lit = np.clip(0.80 + 0.30 * (np.roll(thick, (-7, 9), (0, 1)) - thick) - 0.10 * smooth(1.2, 2.6, thick), 0.0, 1.0)      # the sun's side
    veil = 0.16 * smooth(-0.6, 1.2, noise(h, w, 1.7, rng, low=2, high=40, stretch=(0.5, 2.0)))
    colour = rgb((74, 150, 214)) + (rgb((140, 198, 236)) - rgb((74, 150, 214))) * veil[..., None] * 2.0
    white = rgb((178, 204, 226)) + (rgb((248, 250, 251)) - rgb((178, 204, 226))) * smooth(0.55, 0.95, lit)[..., None]
    colour += (white - colour) * (0.94 * cover)[..., None]

    def from_line(at, step):
        return np.abs((at / step - np.floor(at / step + 0.5)) * step)

    # each bar has a lit edge and a shaded one
    for at, step, half in ((along, 3.0, 0.05), (up, 4.0, 0.07)):
        away = from_line(at, step)
        bar = smooth(half + 0.018, half - 0.004, away)
        tone = np.where((at / step - np.floor(at / step + 0.5)) > 0, 0.80, 0.93)
        colour += (rgb((236, 243, 248)) * tone[..., None] - colour) * bar[..., None]
    sheet = smooth(0.76, 0.74, from_line(along - 3.0, 6.0))
    ribs = 0.90 + 0.05 * np.cos(along / 0.25 * 2.0 * np.pi) + 0.012 * noise(h, w, 1.4, rng, low=2, high=40)
    colour += (rgb((226, 234, 240)) * ribs[..., None] - colour) * sheet[..., None]
    return picture(colour)


def muzzle_flash(cell=128, seed=31, fine=4):
    # its rays: (direction in turns, length, half its width at the root) of each of the four; the first is the long tongue, to the
    # right: the game turns it along the barrel; the others are short and fat
    bursts = [
        [(0.00, 1.10, 0.34), (0.135, 0.76, 0.26), (0.30, 0.84, 0.28), (0.485, 0.86, 0.27), (0.665, 0.80, 0.29), (0.845, 0.72, 0.26)],
        [(0.01, 1.10, 0.33), (0.19, 0.86, 0.30), (0.415, 0.88, 0.28), (0.61, 0.80, 0.29), (0.82, 0.78, 0.28)],
        [(0.99, 1.10, 0.33), (0.115, 0.72, 0.24), (0.25, 0.82, 0.26), (0.395, 0.72, 0.25), (0.52, 0.88, 0.26), (0.69, 0.84, 0.26),
         (0.86, 0.68, 0.24)],
        [(0.00, 1.10, 0.35), (0.155, 0.70, 0.26), (0.31, 0.86, 0.29), (0.46, 0.84, 0.26), (0.65, 0.78, 0.28), (0.82, 0.80, 0.27)],
    ]
    rng = np.random.default_rng(seed)
    n = cell * fine                                                   # (drawn four times as fine, then made small)
    right, down = np.meshgrid((np.arange(n) + 0.5) / n * 2.0 - 1.0, (np.arange(n) + 0.5) / n * 2.0 - 1.0)
    rim = np.maximum(abs(right), abs(down))
    x, y = right + 0.10, -down                                        # its middle is a little left: the tongue has the room
    far = np.hypot(x, y)
    out = Image.new("RGBA", (cell * 2, cell * 2))
    for k, rays in enumerate(bursts):
        # they waver, so that no edge is a ruler's
        u, v = (c + 0.028 * noise(n, n, 1.6, rng, low=2.0, high=16.0) * smooth(0.1, 0.8, far) for c in (x, y))
        heat = np.exp(-(np.hypot(u, v) / 0.40) ** 2.6)                # the burst's body
        for turn, length, wide in rays:
            a = turn * 2.0 * np.pi
            along, across = u * np.cos(a) + v * np.sin(a), v * np.cos(a) - u * np.sin(a)
            t = np.clip(along / (0.93 * length), 0.0, 1.0)
            half = wide * (1.0 - t) ** 0.85 + 1e-3
            ray = (1.0 - t) ** 0.34 * np.exp(-(across / half) ** 2) * (along > 0.0)
            heat = np.maximum(heat, np.where(t < 1.0, ray, 0.0))
        for _ in range(6):                                            # sparks thrown past the rays
            a, out_, size = rng.uniform(0.0, 2.0 * np.pi), rng.uniform(0.70, 0.88), rng.uniform(0.018, 0.030)
            heat = np.maximum(heat, 0.42 * np.exp(-(((x - out_ * np.cos(a)) ** 2 + (y - out_ * np.sin(a)) ** 2) / size ** 2) ** 2))
        heat = heat * smooth(0.0, 0.04, 0.97 - rim)                   # nothing at the edge: its neighbour is another
        # by its heat: vermilion, marigold, nearly white; and the light in the air round it
        rise, core = smooth(0.24, 0.40, heat)[..., None], smooth(0.56, 0.72, heat)[..., None]
        colour = rgb(VERMILION) * (1.0 - rise) + rgb(MARIGOLD) * rise
        colour = colour * (1.0 - core) + rgb(HOT) * core
        solid = smooth(0.12, 0.24, heat)[..., None]
        glow = (0.50 * np.exp(-(far / 0.62) ** 2) * smooth(0.98, 0.72, np.hypot(right, down)))[..., None] * (1.0 - solid)
        cellpic = np.concatenate([colour * solid + rgb(MARIGOLD) * glow, solid + glow], axis=2)
        cellpic = cellpic.reshape(cell, fine, cell, fine, 4).mean((1, 3))
        alpha = cellpic[..., 3:]
        colour = np.where(alpha > 1e-3, cellpic[..., :3] / np.maximum(alpha, 1e-6), rgb(MARIGOLD))
        out.paste(picture(np.concatenate([colour, alpha], axis=2)), ((k % 2) * cell, (k // 2) * cell))
    return out


PICTURES = {"window_view": window_view, "roof_sky": roof_sky, "sandbags": sandbags, "hazard_stripes": hazard_stripes, "signs": signs, "floor_hatch": floor_hatch,
            "floor_way": floor_way, "muzzle_flash": muzzle_flash}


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
