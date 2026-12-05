#!/usr/bin/env python3
"""Profile pictures (avatars) for LONE WOLF ARENA, drawn procedurally with numpy + Pillow at 2x and
box-downsampled. Deterministic (fixed seeds): every run gives the same pictures.

  night_mask  NIGHT MASK  the legendary outfit's face: the black mask with its glowing blue wolf
                          muzzle (tools/character/make_wolf_bundle.py mask_art), hair styled up, the
                          open jacket's hood and neon piping, the flame wolf behind
  howler      HOWLER      a wolf's head and neck raised to howl, black against a huge pale moon
  frostbite   FROSTBITE   the game's low-poly wolf head in ice, glowing eyes, a burst of shards
  neon_fang   NEON FANG   the wolf mark as a neon sign, magenta and cyan, on a brick wall
  feral       FERAL       a snarling wolf in profile, fangs bared, against fire
  claw_mark   CLAW MARK   three claw slashes torn through a steel plate, glowing hot inside
  visor       VISOR       a tactical helmet, its visor glowing amber
  toxic       TOXIC       a gas mask with green lenses over a hazard-striped ground

They are drawn to read at the smallest size the game shows a picture (44 px in the lists): one
big shape, a strong silhouette, one bright accent, a background of its own colour. 256x256 px
each, written to assets/ui/avatars/<id>.png with their Godot .import (2D art: lossy WebP at
quality 0.86, mipmaps for the small sizes, never VRAM-compressed), then run
`godot --headless --path . --import`. A picture whose pixels did not change is not rewritten.
The ids are Game.AVATAR_ART (autoload/game.gd); their names are LobbyProfile.AVATAR_NAMES.
usage: python3 tools/media/make_avatars.py [out_dir] [--preview sheet.png]"""
from __future__ import annotations

import math
import os
import re
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(ROOT, "tools", "character"))
import make_aura  # noqa: E402  (the flame wolf, catmull)
import make_icon  # noqa: E402  (the game's low-poly wolf head: P, OUTLINE_R, FACETS, EYE, ...)
import make_banners  # noqa: E402  (flame_tint)
import make_wolf_bundle  # noqa: E402  (the legendary outfit's mask line art and neon wolf)

OUT = os.path.join(ROOT, "assets", "ui", "avatars")
N = 256                                   # output size
SS = 2                                    # supersampling factor
S = N * SS


# ---------------------------------------------------------------- helpers (unit square, y down)
def grid():
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32) + 0.5
    return xx / S, yy / S


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def blur(a, sigma):
    """Gaussian blur, sigma in output pixels; colour images are blurred per channel."""
    s = sigma * SS
    return ndimage.gaussian_filter(a, (s, s, 0) if a.ndim == 3 else s)


def ramp(stops, t):
    """Piecewise-linear colour ramp: stops = [(pos, (r, g, b)), ...] -> t.shape + (3,)."""
    pos = np.array([p for p, _ in stops], np.float32)
    cols = np.array([c for _, c in stops], np.float32)
    t = np.clip(t, pos[0], pos[-1])
    out = np.empty(t.shape + (3,), np.float32)
    for ch in range(3):
        out[..., ch] = np.interp(t, pos, cols[:, ch])
    return out


def noise(rng, cells):
    """Smooth value noise over the canvas, roughly in [-1, 1]."""
    g = rng.standard_normal((cells + 3, cells + 3)).astype(np.float32)
    z = ndimage.zoom(g, (S + 2) / (cells + 3), order=3)[1:S + 1, 1:S + 1]
    return z / (np.abs(z).max() + 1e-6)


def layer():
    return Image.new("L", (S, S), 0)


def to_f(im):
    return np.asarray(im).astype(np.float32) / 255.0


def px(pts):
    return [(float(x) * S, float(y) * S) for x, y in pts]


def poly(pts, smooth=0, fill=255):
    """A filled polygon (unit coordinates) as a canvas mask; smooth > 0 rounds it (Catmull-Rom)."""
    im = layer()
    q = make_aura.catmull(pts, smooth, closed=True) if smooth else pts
    ImageDraw.Draw(im).polygon(px(q), fill=fill)
    return to_f(im)


def add(col, mask, color, k=1.0):
    col += (mask * k)[..., None] * np.asarray(color, np.float32)
    return col


def mix(col, mask, color):
    m = np.clip(mask, 0, 1)[..., None]
    return col * (1 - m) + np.asarray(color, np.float32) * m


def edge_light(mask, dx, dy):
    """The rim of a mask on the side facing (dx, dy) (output px): 0..1."""
    return np.clip(mask - ndimage.shift(mask, (dy * SS, dx * SS), order=1), 0, 1)


def place(img, x0, y0, w, h, xs, ys, order=1):
    """An image (rows x cols) laid on the canvas with its top-left at (x0, y0), w x h (unit
    coordinates): its value at every canvas pixel (0 outside)."""
    rows, cols = img.shape[:2]
    return ndimage.map_coordinates(img, [(ys - y0) / h * rows, (xs - x0) / w * cols], order=order, mode="constant")


def finish(col, seed):
    """A soft vignette, the 2x box downsample, a 1-LSB triangular dither against banding."""
    u, v = grid()
    r = np.hypot(u - 0.5, v - 0.5)
    col = col * (1.0 - 0.35 * smoothstep(0.42, 0.75, r))[..., None]
    col = col.reshape(N, SS, N, SS, 3).mean(axis=(1, 3))
    rng = np.random.default_rng(seed)
    col += rng.random((N, N, 1)) - rng.random((N, N, 1))
    return Image.fromarray(np.clip(col + 0.5, 0, 255).astype(np.uint8), "RGB")


def lowpoly_wolf(pal, box, cx=0.5, cy=0.5):
    """The game's low-poly wolf head (make_icon's geometry), front view, `box` wide, centred on
    (cx, cy): (rgb, alpha) canvas arrays. pal: top / bottom facet colours, seam, ear, eye, glint,
    nose, mark (the brow diamond)."""
    rgb = np.zeros((S, S, 3), np.float32)
    im = Image.new("RGB", (S, S), (0, 0, 0))
    d = ImageDraw.Draw(im)
    ox, oy = cx - box / 2, cy - box / 2

    def tp(pts):
        return px([(ox + x * box, oy + y * box) for x, y in pts])

    def shade(y, k):
        t = min(max((y - 0.03) / 0.92, 0.0), 1.0)
        c = np.array(pal["top"], float) * (1 - t) + np.array(pal["bottom"], float) * t
        return tuple(int(v) for v in np.clip(c * k, 0, 255))
    sil_r = [make_icon.P[k] for k in make_icon.OUTLINE_R]
    sil = sil_r + make_icon.mirror(sil_r[::-1])[1:-1]
    a = layer()
    ImageDraw.Draw(a).polygon(tp(sil), fill=255)
    d.polygon(tp(sil), fill=shade(0.5, 0.85))
    for side in (0, 1):
        for keys, k in make_icon.FACETS:
            pts = [make_icon.P[q] for q in keys]
            if side:
                pts = make_icon.mirror(pts)
                k *= 0.88
            d.polygon(tp(pts), fill=shade(float(np.mean([p[1] for p in pts])), k))
    for side in (0, 1):
        for keys, _ in make_icon.FACETS:
            pts = [make_icon.P[q] for q in keys]
            if side:
                pts = make_icon.mirror(pts)
            q = tp(pts)
            d.line(q + [q[0]], fill=pal["seam"], width=max(1, int(0.004 * S)))
    for side in (0, 1):
        f = make_icon.mirror if side else (lambda p: p)
        d.polygon(tp(f(make_icon.INNER_EAR)), fill=pal["ear"])
        d.polygon(tp(f(make_icon.EYE)), fill=(16, 16, 20))
        d.polygon(tp(f(make_icon.shrink(make_icon.EYE, 0.74))), fill=pal["eye"])
        d.polygon(tp(f(make_icon.GLINT)), fill=pal["glint"])
        d.line(tp(f(make_icon.MOUTH)), fill=(16, 16, 20), width=max(1, int(0.009 * S)), joint="curve")
    d.polygon(tp(make_icon.BROW_MARK), fill=pal["mark"])
    d.polygon(tp(make_icon.NOSE), fill=pal["nose"])
    rgb[:] = np.asarray(im, np.float32)
    al = to_f(a)
    return rgb * al[..., None], al


# ---------------------------------------------------------------- 1 NIGHT MASK
NEON = (40, 150, 255)
NEON_CORE = (200, 240, 255)


def night_mask(rng):
    u, v = grid()
    r = np.hypot(u - 0.5, (v - 0.42) * 1.1)
    col = ramp([(0.0, (18, 40, 110)), (0.35, (8, 16, 48)), (0.7, (3, 5, 16))], r)
    # the flame wolf rising behind the head (make_aura.wolf_head, the lobby aura's art), faint
    wolf = make_aura.wolf_head(512)
    i = np.clip(place(wolf, 0.12, -0.18, 1.0, 1.0, u, v), 0, 1)
    col += make_banners.flame_tint(i) * (0.5 * i ** 1.3)[..., None]
    # embers
    sp = layer()
    ds = ImageDraw.Draw(sp)
    for _ in range(26):
        x, y, rr = rng.uniform(0.02, 0.98), rng.uniform(0.02, 0.7), rng.uniform(0.003, 0.007)
        ds.ellipse(px([(x - rr, y - rr), (x + rr, y + rr)]), fill=int(255 * rng.uniform(0.4, 1.0)))
    spf = to_f(sp)
    add(col, spf, (190, 235, 255), 0.8)
    add(col, blur(spf, 2.0), (30, 120, 255), 1.0)
    # the jacket: shoulders, the hood lying round the neck, the open front over a black tee
    body = poly([(-0.1, 1.1), (-0.05, 0.9), (0.12, 0.81), (0.3, 0.765), (0.4, 0.745), (0.6, 0.745), (0.7, 0.765),
                 (0.88, 0.81), (1.05, 0.9), (1.1, 1.1)], 6)
    hood = poly([(0.25, 0.80), (0.27, 0.735), (0.36, 0.70), (0.5, 0.69), (0.64, 0.70), (0.73, 0.735), (0.75, 0.80),
                 (0.62, 0.86), (0.5, 0.875), (0.38, 0.86)], 6)
    tee = poly([(0.41, 0.80), (0.5, 0.79), (0.59, 0.80), (0.555, 1.1), (0.445, 1.1)], 0)
    jacket = ramp([(0.0, (30, 32, 40)), (1.0, (12, 13, 17))], np.clip((v - 0.75) / 0.25, 0, 1))
    jacket *= (0.85 + 0.3 * smoothstep(0.5, 0.0, np.abs(u - 0.5)))[..., None]
    col = col * (1 - body[..., None]) + jacket * body[..., None]
    col = mix(col, hood, (24, 25, 31))
    add(col, hood * smoothstep(0.74, 0.70, v) * 0.6, (60, 64, 76))
    col = mix(col, tee, (9, 9, 11))
    # neck in shadow
    neck = poly([(0.43, 0.6), (0.57, 0.6), (0.585, 0.79), (0.5, 0.81), (0.415, 0.79)], 4)
    col = mix(col, neck, (104, 72, 56))
    add(col, neck * smoothstep(0.62, 0.78, v), (-50, -36, -28))
    # neon piping: the hood's edge and the zip's two edges
    pip = layer()
    dp = ImageDraw.Draw(pip)
    hood_edge = make_aura.catmull([(0.26, 0.79), (0.28, 0.738), (0.36, 0.703), (0.5, 0.693), (0.64, 0.703), (0.72, 0.738),
                                   (0.74, 0.79)], 8)
    dp.line(px(hood_edge), fill=255, width=int(0.012 * S), joint="curve")
    for s_ in (-1, 1):
        dp.line(px([(0.5 + s_ * 0.105, 0.80), (0.5 + s_ * 0.06, 1.02)]), fill=255, width=int(0.011 * S))
    pf = to_f(pip) * (1 - neck)
    add(col, blur(pf, 3.0), NEON, 1.6)
    add(col, pf, NEON_CORE, 0.9)
    # the head: face, ears, the hair styled up
    face_pts = [(0.5, 0.17), (0.62, 0.19), (0.675, 0.27), (0.685, 0.38), (0.678, 0.47), (0.655, 0.56), (0.6, 0.65),
                (0.5, 0.705), (0.4, 0.65), (0.345, 0.56), (0.322, 0.47), (0.315, 0.38), (0.325, 0.27), (0.38, 0.19)]
    face = poly(face_pts, 6)
    ears = poly([(0.30, 0.40), (0.33, 0.39), (0.335, 0.5), (0.31, 0.5), (0.29, 0.45)], 4) + \
        poly([(0.70, 0.40), (0.67, 0.39), (0.665, 0.5), (0.69, 0.5), (0.71, 0.45)], 4)
    skin = ramp([(0.0, (214, 164, 132)), (1.0, (150, 100, 78))], np.clip(np.abs(u - 0.47) / 0.2, 0, 1))
    skin *= (1.0 - 0.25 * smoothstep(0.3, 0.17, v))[..., None]
    head = np.clip(face + ears, 0, 1)
    col = col * (1 - head[..., None]) + skin * head[..., None]
    add(col, ears * 0.5, (-40, -30, -26))
    # the blue rim light from the aura on the head's sides
    rim = (edge_light(head, -2.2, 0) + edge_light(head, 2.2, 0)) * smoothstep(0.75, 0.3, v)
    add(col, blur(rim, 0.8), (80, 170, 255), 1.0)
    # brows and eyes
    br = layer()
    db = ImageDraw.Draw(br)
    for s_ in (-1, 1):
        cx = 0.5 + s_ * 0.085
        db.polygon(px([(cx - s_ * 0.06, 0.352), (cx + s_ * 0.05, 0.338), (cx + s_ * 0.058, 0.352), (cx - s_ * 0.055, 0.368)]),
                   fill=255)
    col = mix(col, blur(to_f(br), 0.5), (34, 22, 18))
    for s_ in (-1, 1):
        cx, cy = 0.5 + s_ * 0.083, 0.41
        eye = poly([(cx - 0.042, cy + 0.002), (cx - 0.012, cy - 0.016), (cx + 0.03, cy - 0.012), (cx + 0.044, cy + 0.003),
                    (cx + 0.01, cy + 0.014), (cx - 0.025, cy + 0.012)], 4)
        col = mix(col, eye, (226, 228, 234))
        iris = np.clip(1 - np.hypot(u - cx - s_ * -0.004, v - cy) / 0.0165, 0, 1) * eye
        col = mix(col, smoothstep(0.0, 0.25, iris), (54, 38, 30))
        col = mix(col, smoothstep(0.45, 0.6, iris), (10, 8, 8))
        add(col, np.clip(1 - np.hypot(u - cx - 0.006, v - cy + 0.006) / 0.0055, 0, 1) * eye, (200, 240, 255), 1.0)
        lid = poly([(cx - 0.046, cy + 0.0), (cx - 0.012, cy - 0.02), (cx + 0.03, cy - 0.016), (cx + 0.048, cy + 0.002),
                    (cx + 0.03, cy - 0.009), (cx - 0.012, cy - 0.013)], 3)
        col = mix(col, lid, (40, 26, 22))
    # the hair: dark, swept up into points, lit blue along its edge
    hair = poly([(0.31, 0.33), (0.30, 0.24), (0.31, 0.17), (0.35, 0.11), (0.33, 0.06), (0.40, 0.085), (0.42, 0.03),
                 (0.47, 0.07), (0.52, 0.005), (0.55, 0.065), (0.62, 0.02), (0.625, 0.085), (0.69, 0.07), (0.675, 0.13),
                 (0.70, 0.19), (0.695, 0.26), (0.69, 0.33), (0.665, 0.25), (0.62, 0.225), (0.55, 0.235), (0.47, 0.225),
                 (0.40, 0.235), (0.345, 0.26)], 0)
    hair = blur(hair, 0.6)
    hcol = ramp([(0.0, (40, 40, 50)), (1.0, (14, 14, 18))], np.clip((v - 0.0) / 0.3, 0, 1))
    strands = 0.85 + 0.3 * np.sin(u * 140 + 30 * v + 4 * noise(rng, 20))
    col = col * (1 - hair[..., None]) + (hcol * strands[..., None]) * hair[..., None]
    hrim = edge_light(hair, 0, -2.0) + 0.6 * edge_light(hair, -1.6, 0) + 0.6 * edge_light(hair, 1.6, 0)
    add(col, blur(hrim, 0.6), (90, 180, 255), 0.9)
    # the mask over the nose and mouth, black, its wolf muzzle glowing (the outfit's own art)
    mask_pts = [(0.318, 0.455), (0.40, 0.44), (0.5, 0.418), (0.6, 0.44), (0.682, 0.455), (0.675, 0.54), (0.64, 0.625),
                (0.5, 0.735), (0.36, 0.625), (0.325, 0.54)]
    mask = poly(mask_pts, 6)
    mcol = ramp([(0.0, (36, 38, 46)), (1.0, (10, 10, 13))], np.clip(np.hypot(u - 0.44, v - 0.5) / 0.22, 0, 1))
    add(col, blur(mask, 2.0) * (1 - mask), (-30, -24, -22), 0.8)          # its shadow on the face
    col = col * (1 - mask[..., None]) + mcol * mask[..., None]
    loops = layer()
    dl = ImageDraw.Draw(loops)
    dl.line(px([(0.318, 0.47), (0.30, 0.445)]), fill=255, width=int(0.008 * S))
    dl.line(px([(0.682, 0.47), (0.70, 0.445)]), fill=255, width=int(0.008 * S))
    col = mix(col, to_f(loops), (12, 12, 14))
    art = make_wolf_bundle.mask_art(256)
    line = np.clip(place(art, 0.325, 0.405, 0.35, 0.34, u, v), 0, 1) * mask
    add(col, blur(line, 2.5), NEON, 1.8)
    add(col, line, NEON_CORE, 1.1)
    add(col, mask * edge_light(mask, 0, -1.5), (120, 200, 255), 0.6)
    return col


# ---------------------------------------------------------------- 2 HOWLER
# The howling wolf: its head in its own frame (x from the back of the skull, 0, to the nose, 1; y
# down from the skull's axis), the top from the nose back to the nape, then the underside from the
# throat to the upper lip; HOWL_NAPE and HOWL_CHEST are the neck's back and front in the picture's
# frame, down to below its bottom edge.
HOWL_TOP = [(1.00, 0.03), (0.985, -0.025), (0.95, -0.045), (0.80, -0.075), (0.64, -0.105),   # the nose, the muzzle
            (0.55, -0.15), (0.47, -0.20), (0.40, -0.225),                                       # the stop, the brow
            (0.36, -0.235), (0.315, -0.38), (0.255, -0.53), (0.20, -0.38), (0.15, -0.24),     # the ear
            (0.08, -0.17), (0.02, -0.08)]                                                       # the back of the skull
HOWL_LOW = [(0.30, 0.40), (0.40, 0.33), (0.55, 0.28), (0.70, 0.235), (0.82, 0.205),            # the throat, the jaw
            (0.875, 0.185), (0.86, 0.165), (0.74, 0.150),                                       # the chin, the open mouth
            (0.90, 0.105), (0.975, 0.085)]                                                      # the upper lip
HOWL_NAPE = [(0.33, 0.52), (0.298, 0.565), (0.318, 0.578), (0.29, 0.635), (0.306, 0.648), (0.282, 0.71),
             (0.275, 0.78), (0.26, 0.88), (0.24, 1.06)]
HOWL_CHEST = [(0.80, 1.06), (0.77, 0.92), (0.74, 0.84), (0.75, 0.815), (0.715, 0.76), (0.70, 0.71), (0.71, 0.69),
              (0.675, 0.64), (0.66, 0.60), (0.67, 0.58), (0.635, 0.55)]


def howl_bust(origin=(0.36, 0.50), size=0.48, angle=52.0):
    """The howling wolf's outline: the head `size` long from the back of its skull at `origin`, its
    nose raised `angle` degrees above level, joined to the neck."""
    c, s = math.cos(math.radians(angle)), math.sin(math.radians(angle))

    def w(p):
        return origin[0] + size * (p[0] * c + p[1] * s), origin[1] + size * (-p[0] * s + p[1] * c)
    return [w(p) for p in HOWL_TOP] + HOWL_NAPE + HOWL_CHEST + [w(p) for p in HOWL_LOW]


def howler(rng):
    u, v = grid()
    col = ramp([(0.0, (4, 8, 26)), (0.6, (14, 28, 70)), (1.0, (22, 40, 92))], v)
    mx, my, mr = 0.56, 0.42, 0.36
    d = np.hypot(u - mx, v - my) / mr
    out = np.maximum(d - 1, 0)
    add(col, np.exp(-(out / 0.25) ** 2) * (d > 1), (90, 130, 230), 0.55)
    add(col, np.exp(-(out / 0.9) ** 2) * (d > 1), (40, 70, 160), 0.5)
    st = layer()
    dst = ImageDraw.Draw(st)
    for _ in range(40):
        x, y, rr = rng.random(), rng.random() * 0.8, rng.uniform(0.002, 0.005)
        dst.ellipse(px([(x - rr, y - rr), (x + rr, y + rr)]), fill=int(255 * rng.uniform(0.3, 0.9)))
    add(col, to_f(st) * (d > 1.15), (220, 235, 255), 0.8)
    disc = np.clip((1 - d) * mr * S * 0.5 + 0.5, 0, 1)
    limb = np.sqrt(np.clip(1 - d ** 2, 0, 1))
    fb = noise(rng, 4) * 0.6 + noise(rng, 11) * 0.4
    seas = smoothstep(0.0, 0.4, fb)
    face = ramp([(0.0, (150, 166, 200)), (0.6, (218, 226, 242)), (1.0, (246, 248, 255))], limb ** 0.5)
    face *= (1 - 0.2 * seas + 0.04 * noise(rng, 60))[..., None]
    for _ in range(9):
        a, rr = rng.uniform(0, 2 * math.pi), rng.uniform(0, 0.8) * mr
        cx, cy, cr = mx + math.cos(a) * rr, my + math.sin(a) * rr, mr * rng.uniform(0.03, 0.07)
        q = np.hypot(u - cx, v - cy) / cr
        face *= (1 - 0.12 * np.exp(-(q / 1.0) ** 4))[..., None]
    col = col * (1 - disc[..., None]) + face * disc[..., None]
    # the wolf, its head raised over the moon, its neck running out of the frame; the edge broken
    # up a little by fine noise (fur); the moon's light on the edges facing it
    wm = poly(howl_bust(), 3)
    fur = noise(rng, 70) * 0.6 + noise(rng, 30) * 0.4
    wm = smoothstep(0.38, 0.62, blur(wm, 0.9) + 0.10 * fur)
    col = mix(col, wm, (6, 8, 16))
    lit = np.maximum(edge_light(wm, 1.8, -1.2), edge_light(wm, 1.2, -1.8) * 0.8)
    lit *= np.exp(-(np.hypot(u - mx, v - my) / (1.3 * mr)) ** 2)
    add(col, lit, (190, 215, 255), 1.0)
    add(col, blur(lit, 2.0), (80, 130, 255), 0.6)
    return col


# ---------------------------------------------------------------- 3 FROSTBITE
FROST = {"top": (238, 250, 255), "bottom": (96, 168, 220), "seam": (44, 104, 150), "ear": (28, 70, 120),
         "eye": (110, 240, 255), "glint": (255, 255, 255), "nose": (16, 30, 46), "mark": (120, 210, 245)}


def frostbite(rng):
    u, v = grid()
    r = np.hypot(u - 0.5, v - 0.5)
    col = ramp([(0.0, (30, 96, 140)), (0.4, (10, 40, 70)), (0.75, (3, 14, 28))], r)
    # shards bursting out from behind the head
    sh = layer()
    dsh = ImageDraw.Draw(sh)
    for i in range(22):
        a = i / 22 * 2 * math.pi + rng.uniform(-0.1, 0.1)
        ln = rng.uniform(0.32, 0.62)
        w_ = rng.uniform(0.025, 0.05)
        ca, sa = math.cos(a), math.sin(a)
        dsh.polygon(px([(0.5 - sa * w_, 0.5 + ca * w_), (0.5 + ca * ln, 0.5 + sa * ln), (0.5 + sa * w_, 0.5 - ca * w_)]),
                    fill=int(255 * rng.uniform(0.35, 0.8)))
    shf = to_f(sh)
    add(col, shf, (90, 190, 240), 0.5)
    add(col, edge_light(shf, -1.0, -1.0), (200, 245, 255), 0.6)
    add(col, np.exp(-(r / 0.3) ** 2), (60, 160, 220), 0.5)
    rgb, al = lowpoly_wolf(FROST, 0.86, 0.5, 0.53)
    add(col, blur(al, 5.0), (120, 220, 255), 0.6)
    col = col * (1 - al[..., None]) + rgb
    # frost on the head's top edges, eyes glowing
    add(col, edge_light(al, 0, -1.6) * smoothstep(0.75, 0.3, v), (230, 250, 255), 0.7)
    eyes = layer()
    de = ImageDraw.Draw(eyes)
    ox, oy, box = 0.5 - 0.43, 0.53 - 0.43, 0.86
    for side in (0, 1):
        f = make_icon.mirror if side else (lambda p: p)
        de.polygon(px([(ox + x * box, oy + y * box) for x, y in f(make_icon.EYE)]), fill=255)
    add(col, blur(to_f(eyes), 3.0), (80, 220, 255), 1.2)
    # snow sparkles
    sp = layer()
    dsp = ImageDraw.Draw(sp)
    for _ in range(40):
        x, y, rr = rng.random(), rng.random(), rng.uniform(0.002, 0.006)
        dsp.ellipse(px([(x - rr, y - rr), (x + rr, y + rr)]), fill=int(255 * rng.uniform(0.4, 1.0)))
    spf = to_f(sp) * (1 - al)
    add(col, spf, (230, 250, 255), 0.9)
    add(col, blur(spf, 1.5), (120, 220, 255), 0.6)
    return col


# ---------------------------------------------------------------- 4 NEON FANG
PINK = (255, 46, 176)
PINK_CORE = (255, 214, 244)
CYAN = (40, 226, 255)


def neon_fang(rng):
    u, v = grid()
    # a brick wall, dark, each brick a little different
    rows = 13
    bh = 1.0 / rows
    row = np.floor(v / bh)
    off = np.where(row % 2 == 0, 0.0, 0.09)
    bw = 0.18
    bx = (u + off) / bw
    col_i = np.floor(bx)
    fx, fy = bx - col_i, v / bh - row
    mortar = np.maximum(smoothstep(0.06, 0.0, np.minimum(fx, 1 - fx) * bw / bh), smoothstep(0.1, 0.0, np.minimum(fy, 1 - fy)))
    h = np.sin(col_i * 12.9898 + row * 78.233) * 43758.5453
    h = h - np.floor(h)
    brick = ramp([(0.0, (30, 22, 34)), (1.0, (46, 32, 46))], h)
    brick *= (0.9 + 0.15 * noise(rng, 70))[..., None]
    col = brick * (1 - 0.75 * mortar[..., None])
    # the sign: the wolf mark's outline and seams as tubes (make_wolf_bundle.wolf_art)
    lines, fill, eyes = make_wolf_bundle.wolf_art(256, line=0.03)
    box, ox, oy = 0.84, 0.08, 0.1
    ln = np.clip(place(lines, ox, oy, box, box, u, v), 0, 1)
    ey = np.clip(place(eyes, ox, oy, box, box, u, v), 0, 1)
    fl = np.clip(place(fill, ox, oy, box, box, u, v), 0, 1)
    col *= (1 - 0.35 * fl)[..., None]                                 # the sign's backing board
    glow = blur(ln, 6.0)
    col += col * (glow * 2.5)[..., None] * np.array([1.0, 0.3, 0.8])  # the wall lit pink
    add(col, glow, PINK, 1.1)
    add(col, blur(ln, 1.8), PINK, 1.2)
    add(col, ln, PINK_CORE, 0.9)
    add(col, blur(ey, 4.0), CYAN, 1.4)
    add(col, ey, (210, 250, 255), 1.0)
    # the tube's mounts: small dark clips along the outline
    sil = make_wolf_bundle.wolf_silhouette()
    cl = layer()
    dc = ImageDraw.Draw(cl)
    for i in range(0, len(sil), 3):
        x, y = ox + sil[i][0] * box, oy + sil[i][1] * box
        dc.rectangle(px([(x - 0.008, y - 0.008), (x + 0.008, y + 0.008)]), fill=255)
    col = mix(col, to_f(cl) * 0.8, (20, 16, 24))
    return col


# ---------------------------------------------------------------- 5 FERAL
# A wolf's head in profile facing right, snarling: one outline from the nose tip, y down; the far
# ear behind it.
SNARL = [
    (0.955, 0.462), (0.94, 0.432), (0.89, 0.418), (0.85, 0.41),                   # the nose, the snout's top
    (0.83, 0.398), (0.81, 0.405), (0.79, 0.392), (0.77, 0.40), (0.745, 0.385),     # snarl wrinkles
    (0.70, 0.36), (0.655, 0.33), (0.62, 0.305),                                   # the stop, the brow
    (0.59, 0.215), (0.565, 0.11), (0.525, 0.19), (0.495, 0.275),                  # the ear, pricked
    (0.455, 0.30), (0.42, 0.315), (0.40, 0.305), (0.375, 0.345), (0.35, 0.34),     # the nape's fur
    (0.33, 0.385), (0.30, 0.39), (0.285, 0.43),
    (0.22, 0.52), (0.15, 0.64), (0.09, 0.77), (0.04, 0.9), (-0.1, 1.1),            # the neck, out of frame
    (0.76, 1.1), (0.74, 0.98), (0.755, 0.94), (0.73, 0.905), (0.75, 0.87),         # the chest's ruff
    (0.73, 0.835), (0.752, 0.80), (0.74, 0.77),
    (0.775, 0.70), (0.82, 0.66), (0.87, 0.632), (0.905, 0.612),                   # under the jaw, the chin
    (0.912, 0.59), (0.895, 0.58),                                                 # the lower lip
    (0.82, 0.566), (0.76, 0.55), (0.725, 0.528),                                  # the lower teeth, the mouth's corner
    (0.77, 0.518), (0.85, 0.512), (0.91, 0.502), (0.945, 0.49), (0.962, 0.476),   # the upper lip, raised
]
FAR_EAR = [(0.47, 0.285), (0.495, 0.135), (0.545, 0.26)]
CHEEK_FUR = [(0.64, 0.53), (0.61, 0.58), (0.625, 0.60), (0.595, 0.65), (0.615, 0.67), (0.585, 0.72), (0.61, 0.74)]


def feral(rng):
    u, v = grid()
    r = np.hypot(u - 0.72, v - 0.42)
    col = ramp([(0.0, (255, 170, 60)), (0.22, (230, 80, 20)), (0.5, (120, 18, 10)), (0.85, (30, 4, 4))], r)
    n = noise(rng, 8) * 0.6 + noise(rng, 20) * 0.4
    add(col, np.clip(n, 0, 1) * smoothstep(0.7, 0.2, r), (255, 120, 30), 0.35)
    # embers
    sp = layer()
    ds = ImageDraw.Draw(sp)
    for _ in range(30):
        x, y, rr = rng.uniform(0.3, 1.0), rng.uniform(0.0, 1.0), rng.uniform(0.003, 0.007)
        ds.ellipse(px([(x - rr, y - rr), (x + rr, y + rr)]), fill=int(255 * rng.uniform(0.4, 1.0)))
    spf = to_f(sp)
    add(col, spf, (255, 230, 160), 0.9)
    add(col, blur(spf, 2.0), (255, 100, 20), 1.0)
    far = blur(poly(FAR_EAR, 0), 0.5)
    col = mix(col, far, (30, 18, 14))
    add(col, edge_light(far, 1.2, -1.2), (255, 150, 70), 0.8)
    head = blur(poly(SNARL, 0), 0.5)
    # the inside of the mouth and the fangs
    mouth = poly([(0.725, 0.528), (0.76, 0.545), (0.82, 0.56), (0.895, 0.576), (0.92, 0.54), (0.95, 0.49),
                  (0.91, 0.503), (0.85, 0.51), (0.77, 0.516)], 0)
    hcol = ramp([(0.0, (40, 28, 24)), (1.0, (8, 6, 6))], np.clip(np.hypot(u - 0.8, v - 0.3) / 0.6, 0, 1))
    col = col * (1 - head[..., None]) + hcol * head[..., None]
    col = mix(col, mouth, (64, 6, 10))
    teeth = layer()
    dt = ImageDraw.Draw(teeth)
    dt.polygon(px([(0.885, 0.503), (0.907, 0.50), (0.898, 0.57)]), fill=255)      # the upper fang
    dt.polygon(px([(0.835, 0.563), (0.857, 0.567), (0.848, 0.512)]), fill=255)    # the lower fang
    for x0 in (0.815, 0.795, 0.775):
        dt.polygon(px([(x0, 0.512), (x0 + 0.016, 0.511), (x0 + 0.008, 0.53)]), fill=230)
    dt.polygon(px([(0.873, 0.571), (0.887, 0.573), (0.881, 0.55)]), fill=220)
    col = mix(col, to_f(teeth), (240, 234, 220))
    # fur: strokes down the cheek and the neck, the snarl's wrinkles, the eye burning
    fur = layer()
    dfu = ImageDraw.Draw(fur)
    dfu.line(px(make_aura.catmull(CHEEK_FUR, 6)), fill=255, width=int(0.007 * S), joint="curve")
    for i in range(9):
        x0, y0 = 0.28 + i * 0.045 + rng.uniform(-0.01, 0.01), 0.45 + i * 0.03 + rng.uniform(0, 0.05)
        dfu.line(px([(x0, y0), (x0 - 0.05, y0 + 0.12)]), fill=180, width=int(0.006 * S))
    for (x0, y0, x1, y1) in ((0.84, 0.41, 0.855, 0.45), (0.815, 0.405, 0.83, 0.445), (0.79, 0.40, 0.805, 0.44)):
        dfu.line(px([(x0, y0), (x1, y1)]), fill=255, width=int(0.007 * S))
    add(col, to_f(fur) * head, (80, 46, 34), 0.8)
    eye = poly([(0.64, 0.382), (0.675, 0.356), (0.71, 0.36), (0.687, 0.386), (0.655, 0.394)], 0)
    add(col, blur(eye, 4.0), (255, 140, 20), 1.4)
    col = mix(col, eye, (255, 200, 70))
    add(col, poly([(0.671, 0.363), (0.683, 0.361), (0.679, 0.386), (0.667, 0.388)]), (-200, -170, -60))
    brow = layer()
    ImageDraw.Draw(brow).line(px([(0.615, 0.36), (0.675, 0.348), (0.725, 0.365)]), fill=255, width=int(0.012 * S))
    col = mix(col, to_f(brow) * head, (10, 8, 8))
    # the fire's rim light along the top and front edges
    rim = np.maximum(edge_light(head, 1.6, -1.2), edge_light(head, 1.4, 0) * 0.7)
    add(col, rim, (255, 170, 80), 1.0)
    add(col, blur(rim, 2.0), (255, 90, 20), 0.8)
    return col


# ---------------------------------------------------------------- 6 CLAW MARK
def claw_mark(rng):
    u, v = grid()
    # brushed steel, dark, a bevelled edge and four bolts
    brushed = noise(rng, 90)
    streak = ndimage.gaussian_filter(rng.standard_normal((S, S)).astype(np.float32), (0.4 * SS, 14 * SS))
    streak /= np.abs(streak).max() + 1e-6
    base = ramp([(0.0, (70, 76, 88)), (0.5, (44, 48, 58)), (1.0, (26, 28, 34))], u * 0.5 + v * 0.5)
    col = base * (1 + 0.08 * brushed + 0.12 * streak)[..., None]
    edge = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    add(col, smoothstep(0.035, 0.02, edge) * (u + v < 1.0), (60, 64, 72), 0.6)
    add(col, smoothstep(0.035, 0.02, edge) * (u + v >= 1.0), (-30, -30, -30), 0.8)
    for bx, by in ((0.08, 0.08), (0.92, 0.08), (0.08, 0.92), (0.92, 0.92)):
        q = np.hypot(u - bx, v - by)
        bolt = smoothstep(0.03, 0.025, q)
        col = mix(col, bolt, (90, 96, 108))
        add(col, bolt * (1 - smoothstep(0.0, 0.03, np.hypot(u - bx + 0.01, v - by + 0.01))), (90, 90, 90), 0.8)
    # three slashes from the top right down to the bottom left, torn open, glowing inside
    hot = np.zeros_like(u)
    lip_hi = np.zeros_like(u)
    for k, (x0, x1) in enumerate(((0.78, 0.20), (0.92, 0.34), (1.04, 0.48))):
        pts_l, pts_r = [], []
        for i in range(25):
            t = i / 24
            cx = x0 + (x1 - x0) * t - 0.05 * math.sin(t * math.pi)
            cy = 0.06 + 0.86 * t + (k - 1) * 0.02
            w_ = 0.045 * math.sin(t * math.pi) ** 0.7 * (1 - 0.15 * k) + 0.002
            jag = 0.006 * rng.standard_normal()
            pts_l.append((cx - w_ - jag, cy))
            pts_r.append((cx + w_ + jag, cy + 0.01))
        m = poly(pts_l + pts_r[::-1])
        hot = np.maximum(hot, m)
        lip_hi = np.maximum(lip_hi, edge_light(m, 2.0, 1.4))
    glow_in = ramp([(0.0, (255, 250, 200)), (0.5, (255, 170, 40)), (1.0, (200, 50, 10))],
                   np.clip(1 - ndimage.distance_transform_edt(hot > 0.5) / (0.03 * S), 0, 1) * -1 + 1)
    add(col, blur(hot, 9.0), (255, 90, 10), 1.3)
    col = col * (1 - hot[..., None]) + glow_in * hot[..., None]
    lip = np.clip(blur(hot, 1.5) - hot, 0, 1)
    add(col, lip, (255, 200, 120), 1.6)
    add(col, lip_hi * (1 - hot), (255, 255, 230), 0.6)
    # sparks flying from the cuts
    sp = layer()
    dsp = ImageDraw.Draw(sp)
    for _ in range(26):
        x, y = rng.uniform(0.2, 0.95), rng.uniform(0.1, 0.95)
        a = rng.uniform(-2.6, -0.6)
        ln = rng.uniform(0.02, 0.06)
        dsp.line(px([(x, y), (x + math.cos(a) * ln, y + math.sin(a) * ln)]), fill=int(255 * rng.uniform(0.5, 1.0)), width=2)
    spf = to_f(sp)
    add(col, spf, (255, 220, 140), 1.0)
    add(col, blur(spf, 1.5), (255, 120, 20), 0.8)
    return col


# ---------------------------------------------------------------- 7 VISOR
def visor(rng):
    u, v = grid()
    col = ramp([(0.0, (70, 76, 52)), (0.5, (34, 38, 26)), (1.0, (12, 14, 10))], np.hypot(u - 0.5, v - 0.4) / 0.7)
    # a faint tactical grid
    gx = np.abs(((u * 12) % 1.0) - 0.5)
    gy = np.abs(((v * 12) % 1.0) - 0.5)
    add(col, (smoothstep(0.47, 0.5, gx) + smoothstep(0.47, 0.5, gy)) * 0.5, (110, 120, 80), 0.18)
    # shoulders in a dark vest
    body = poly([(-0.1, 1.1), (-0.05, 0.92), (0.2, 0.83), (0.4, 0.79), (0.6, 0.79), (0.8, 0.83), (1.05, 0.92), (1.1, 1.1)], 6)
    col = mix(col, body, (26, 28, 24))
    add(col, body * smoothstep(0.8, 0.86, v) * smoothstep(0.3, 0.0, np.abs(u - 0.5)), (20, 22, 16))
    # the jaw: a dark balaclava, its weave catching the visor's light
    jaw = poly([(0.33, 0.5), (0.67, 0.5), (0.66, 0.66), (0.6, 0.76), (0.5, 0.80), (0.4, 0.76), (0.34, 0.66)], 6)
    weave = 0.5 + 0.5 * np.sin(u * S * 0.9) * np.sin(v * S * 0.9)
    jc = ramp([(0.0, (62, 50, 36)), (1.0, (16, 16, 18))], np.clip((v - 0.54) / 0.22, 0, 1))
    jc *= (0.9 + 0.12 * weave)[..., None]
    col = col * (1 - jaw[..., None]) + jc * jaw[..., None]
    collar = poly([(0.26, 0.86), (0.36, 0.76), (0.5, 0.84), (0.64, 0.76), (0.74, 0.86), (0.66, 0.95), (0.5, 0.98),
                   (0.34, 0.95)], 4)
    col = mix(col, collar, (40, 42, 32))
    add(col, edge_light(collar, 0, -1.2), (110, 116, 84), 0.6)
    # the helmet's shell: a dome, olive drab, lit from the upper left, rails at the sides
    shell = poly([(0.20, 0.52), (0.19, 0.38), (0.24, 0.24), (0.34, 0.14), (0.5, 0.10), (0.66, 0.14), (0.76, 0.24),
                  (0.81, 0.38), (0.80, 0.52), (0.74, 0.55), (0.70, 0.44), (0.5, 0.42), (0.30, 0.44), (0.26, 0.55)], 6)
    lx, ly = u - 0.4, v - 0.2
    light = np.clip(1 - np.hypot(lx, ly) / 0.5, 0, 1)
    scol = ramp([(0.0, (36, 40, 28)), (0.6, (78, 84, 58)), (1.0, (128, 134, 100))], light)
    scol *= (1 + 0.06 * noise(rng, 60))[..., None]
    col = col * (1 - shell[..., None]) + scol * shell[..., None]
    add(col, edge_light(shell, -1.2, -1.2), (160, 168, 130), 0.6)
    rails = layer()
    dr = ImageDraw.Draw(rails)
    for s_ in (-1, 1):
        x = 0.5 + s_ * 0.27
        dr.polygon(px([(x - 0.03, 0.30), (x + 0.03, 0.30), (x + 0.035, 0.46), (x - 0.035, 0.46)]), fill=255)
    rf = to_f(rails) * shell
    col = mix(col, rf, (30, 32, 26))
    # the headset: an ear cup each side, a boom mic to the mouth
    cups = poly([(0.19, 0.42), (0.26, 0.41), (0.28, 0.5), (0.27, 0.6), (0.2, 0.61), (0.17, 0.52)], 4) + \
        poly([(0.81, 0.42), (0.74, 0.41), (0.72, 0.5), (0.73, 0.6), (0.8, 0.61), (0.83, 0.52)], 4)
    col = mix(col, cups, (30, 32, 28))
    add(col, edge_light(cups, -1.2, -1.2), (120, 126, 100), 0.7)
    boom = layer()
    ImageDraw.Draw(boom).line(px(make_aura.catmull([(0.24, 0.56), (0.30, 0.66), (0.38, 0.71), (0.45, 0.715)], 8)),
                              fill=255, width=int(0.014 * S), joint="curve")
    bm = to_f(boom)
    col = mix(col, bm, (22, 22, 20))
    add(col, edge_light(bm, 0, -1.0), (110, 110, 96), 0.5)
    mic = poly([(0.44, 0.70), (0.48, 0.698), (0.485, 0.73), (0.445, 0.733)], 3)
    col = mix(col, mic, (14, 14, 14))
    # the night vision mount on the front
    mount = poly([(0.45, 0.13), (0.55, 0.13), (0.56, 0.22), (0.44, 0.22)], 0)
    col = mix(col, mount, (24, 26, 22))
    add(col, edge_light(mount, -1, -1), (120, 124, 100), 0.5)
    # the visor: a wide curved band glowing amber, a sheen across it
    vis_pts = [(0.25, 0.40), (0.5, 0.36), (0.75, 0.40), (0.78, 0.47), (0.74, 0.535), (0.5, 0.56), (0.26, 0.535), (0.22, 0.47)]
    vm = poly(vis_pts, 6)
    t = np.clip((v - 0.36) / 0.2, 0, 1)
    vcol = ramp([(0.0, (255, 214, 110)), (0.45, (255, 150, 30)), (1.0, (150, 50, 6))], t)
    sheen = smoothstep(0.02, 0.0, np.abs((u - 0.5) * 0.35 + (v - 0.43))) * 0.8
    add(col, blur(vm, 7.0), (255, 120, 20), 0.8)
    col = col * (1 - vm[..., None]) + vcol * vm[..., None]
    add(col, sheen * vm, (255, 245, 210), 0.7)
    add(col, edge_light(vm, 0, 1.4) * 0.8, (40, 14, 0), -1.0)
    add(col, edge_light(vm, 0, -1.2), (255, 240, 200), 0.6)
    # a scan line inside the visor and two status lights on the rail
    add(col, smoothstep(0.006, 0.0, np.abs(v - (0.47 + 0.03 * np.sin(u * 9)))) * vm, (255, 255, 220), 0.5)
    for x in (0.235, 0.765):
        q = np.hypot(u - x, v - 0.33)
        add(col, smoothstep(0.012, 0.004, q), (120, 255, 120), 1.0)
        add(col, np.exp(-(q / 0.02) ** 2), (40, 200, 40), 0.6)
    return col


# ---------------------------------------------------------------- 8 TOXIC
def toxic(rng):
    u, v = grid()
    # hazard stripes, worn, under a green haze
    st = (np.floor((u + v) * 7.0) % 2 == 0).astype(np.float32)
    st = blur(st, 0.6)
    col = ramp([(0.0, (40, 38, 16)), (1.0, (120, 104, 20))], st) * 0.55
    col *= (0.8 + 0.25 * noise(rng, 30))[..., None]
    haze = np.clip(noise(rng, 6) * 0.6 + noise(rng, 14) * 0.4 + 0.2, 0, 1)
    add(col, haze, (60, 140, 20), 0.6)
    add(col, np.exp(-(np.hypot(u - 0.5, v - 0.55) / 0.45) ** 2), (40, 110, 10), 0.6)
    # the hood and the straps behind the mask
    hood = poly([(0.18, 1.1), (0.15, 0.7), (0.17, 0.4), (0.27, 0.2), (0.5, 0.12), (0.73, 0.2), (0.83, 0.4), (0.85, 0.7),
                 (0.82, 1.1)], 6)
    col = mix(col, hood, (20, 22, 20))
    add(col, edge_light(hood, -1.5, -1.0), (120, 150, 90), 0.4)
    # the face piece: black rubber, shaped round the eyes and down to the filter
    fp = poly([(0.24, 0.36), (0.30, 0.25), (0.42, 0.21), (0.5, 0.215), (0.58, 0.21), (0.70, 0.25), (0.76, 0.36),
               (0.75, 0.52), (0.68, 0.66), (0.58, 0.76), (0.5, 0.78), (0.42, 0.76), (0.32, 0.66), (0.25, 0.52)], 6)
    light = np.clip(1 - np.hypot(u - 0.38, v - 0.3) / 0.6, 0, 1)
    fcol = ramp([(0.0, (14, 15, 16)), (1.0, (64, 68, 66))], light)
    col = col * (1 - fp[..., None]) + fcol * fp[..., None]
    add(col, edge_light(fp, -1.4, -1.4), (140, 150, 140), 0.5)
    # the lenses: round, ringed, glowing green
    for s_ in (-1, 1):
        cx, cy = 0.5 + s_ * 0.125, 0.38
        q = np.hypot(u - cx, v - cy)
        ring = smoothstep(0.1, 0.095, q) * smoothstep(0.072, 0.077, q)
        lens = smoothstep(0.076, 0.07, q)
        add(col, np.exp(-(q / 0.12) ** 2) * (1 - lens), (60, 255, 40), 0.35)
        col = mix(col, ring, (70, 74, 72))
        add(col, ring * smoothstep(0.1, 0.06, np.hypot(u - cx + 0.04, v - cy + 0.04)), (90, 90, 90), 0.6)
        g = ramp([(0.0, (220, 255, 150)), (0.5, (80, 230, 40)), (1.0, (20, 90, 10))], np.clip(q / 0.075, 0, 1))
        col = col * (1 - lens[..., None]) + g * lens[..., None]
        add(col, smoothstep(0.02, 0.0, np.hypot(u - cx + 0.03, v - cy + 0.03)), (255, 255, 255), 0.7)
    # the filter: a ribbed canister under the nose, a valve on each cheek
    can = poly([(0.40, 0.58), (0.60, 0.58), (0.63, 0.66), (0.62, 0.86), (0.5, 0.9), (0.38, 0.86), (0.37, 0.66)], 6)
    ccol = ramp([(0.0, (110, 116, 110)), (0.5, (56, 60, 58)), (1.0, (20, 22, 22))], np.clip((u - 0.38) / 0.25, 0, 1))
    col = col * (1 - can[..., None]) + ccol * can[..., None]
    ribs = (np.sin(v * S / 9.0) > 0.4).astype(np.float32) * can * smoothstep(0.64, 0.66, v)
    add(col, blur(ribs, 0.5), (-28, -28, -28), 1.0)
    add(col, smoothstep(0.012, 0.0, np.abs(v - 0.62)) * can, (180, 190, 180), 0.6)
    for s_ in (-1, 1):
        cx, cy = 0.5 + s_ * 0.17, 0.62
        q = np.hypot(u - cx, v - cy)
        valve = smoothstep(0.055, 0.05, q)
        col = mix(col, valve, (40, 42, 42))
        add(col, valve * smoothstep(0.05, 0.0, np.hypot(u - cx + 0.02, v - cy + 0.02)), (90, 96, 92), 0.8)
        add(col, smoothstep(0.02, 0.016, q) * valve, (20, 20, 20), -1.0)
    return col


AVATARS = [("night_mask", "NIGHT MASK", night_mask), ("howler", "HOWLER", howler), ("frostbite", "FROSTBITE", frostbite),
           ("neon_fang", "NEON FANG", neon_fang), ("feral", "FERAL", feral), ("claw_mark", "CLAW MARK", claw_mark),
           ("visor", "VISOR", visor), ("toxic", "TOXIC", toxic)]


# ---------------------------------------------------------------- outputs
def write_import(path):
    """2D art import: lossy WebP at 0.86 (as the banners), mipmaps (the lists draw them at 44 px),
    never VRAM. Writes a new .import (Godot fills in the uid and the rest on import) or fixes
    these keys."""
    want = {"compress/mode": "1", "compress/lossy_quality": "0.86", "mipmaps/generate": "true", "detect_3d/compress_to": "0"}
    imp = path + ".import"
    if os.path.exists(imp):
        text = open(imp).read()
        new = text
        for k, v in want.items():
            pat = re.compile(r"^%s=.*$" % re.escape(k), re.M)
            new = pat.sub("%s=%s" % (k, v), new) if pat.search(new) else new.replace("[params]\n", "[params]\n\n%s=%s\n" % (k, v), 1)
        if new != text:
            open(imp, "w").write(new)
        return
    res = "res://" + os.path.relpath(path, ROOT).replace(os.sep, "/")
    lines = ["[remap]", "", 'importer="texture"', 'type="CompressedTexture2D"', "", "[deps]", "",
             'source_file="%s"' % res, "", "[params]", ""] + ["%s=%s" % kv for kv in want.items()] + [""]
    open(imp, "w").write("\n".join(lines))


def preview_sheet(paths, out):
    """Each picture at the sizes the game shows it: 256, the pickers' 88, the lists' 44, 32."""
    font = None
    try:
        font = ImageFont.truetype(os.path.join(ROOT, "assets", "fonts", "ui_bold.ttf"), 15)
    except OSError:
        pass
    cell = 256 + 12 + 88 + 12 + 44 + 12 + 32 + 24
    sheet = Image.new("RGB", (2 * cell + 16, ((len(paths) + 1) // 2) * 296 + 16), (28, 29, 33))
    d = ImageDraw.Draw(sheet)
    for i, (p, name) in enumerate(paths):
        x, y = 16 + (i % 2) * cell, 16 + (i // 2) * 296
        im = Image.open(p).convert("RGB")
        sheet.paste(im, (x, y))
        xx = x + 268
        for s_ in (88, 44, 32):
            d.rectangle([xx - 2, y - 2, xx + s_ + 1, y + s_ + 1], outline=(255, 255, 255))
            sheet.paste(im.resize((s_, s_), Image.LANCZOS), (xx, y))
            xx += s_ + 12
        d.text((x, y + 262), name, fill=(255, 220, 120), font=font)
    sheet.save(out)


def main():
    args = sys.argv[1:]
    preview = None
    if "--preview" in args:
        preview = args[args.index("--preview") + 1]
        del args[args.index("--preview"):args.index("--preview") + 2]
    out = args[0] if args else OUT
    os.makedirs(out, exist_ok=True)
    in_project = os.path.normpath(out) == os.path.normpath(OUT)
    paths = []
    for n, (aid, name, fn) in enumerate(AVATARS, start=1):
        img = finish(fn(np.random.default_rng(3000 + n)), 4000 + n)
        path = os.path.join(out, "%s.png" % aid)
        same = os.path.exists(path) and np.array_equal(np.asarray(Image.open(path).convert("RGB")), np.asarray(img))
        if not same:
            img.save(path, optimize=True)
        if in_project:
            write_import(path)
        paths.append((path, name))
        print("%s %s  %s  %.0f KB" % ("same " if same else "wrote", path, name, os.path.getsize(path) / 1024))
    if preview:
        preview_sheet(paths, preview)
        print("preview", preview)


if __name__ == "__main__":
    main()
