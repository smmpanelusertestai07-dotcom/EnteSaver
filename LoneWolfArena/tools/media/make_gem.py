#!/usr/bin/env python3
"""Draws the DIAMONDS gem: the icon of the WINNING wallet (prizes of paid matches, the only coins
that can be withdrawn), our own design. A cut gem seen from the front - a crown of five facets
(the wide table facet in the middle) over a pavilion of five that meet in a point - in the game's
blue (UI.BLUE) from icy white to deep navy, lit from the top left, with a navy outline that keeps
it sharp on any background, a glossy streak, a four-point glint and a soft blue glow. It reads
apart from our gold coin at a glance: another colour, another outline (a point, not a disc).

Writes (into assets/ui/icons/ unless an out dir is given):
  gem.png        192 x 192, the gem with its glow: big uses (48 px and up: the COINS page, WITHDRAW)
  gem_small.png   64 x 64, no glow, a heavier outline: small uses (16 to 40 px: the top bar,
                  TRANSACTIONS rows, cards, chips)
each with a lossless .import with mipmaps (make_ui_icons.ensure_import's), as the HUD's icons.
Only numpy and Pillow: polygons drawn 8 times larger, then scaled down (smooth edges).
Run `godot --headless --path . --import` afterwards.

usage: python3 tools/media/make_gem.py [out_dir] [--preview sheet.png]"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "assets", "ui", "icons")
SS = 8                                  # supersampling

# Our palette: UI.BLUE (#1B91D9) with its lighter and darker steps.
WHITE = (255, 255, 255)
ICE = (206, 245, 255)
LIGHT = (104, 207, 248)
BLUE = (27, 145, 217)
DARK = (18, 92, 172)
DEEP = (12, 52, 112)
NAVY = (8, 26, 58)                      # the outline
GLOW = (64, 170, 255)

# The gem in a unit box (x right, y down): the table's edge, the girdle, the point (culet).
TL, TR = (0.30, 0.15), (0.70, 0.15)
GL, GR = (0.03, 0.40), (0.97, 0.40)
P, M, Q = (0.235, 0.40), (0.50, 0.40), (0.765, 0.40)
CUL = (0.50, 0.95)
PAV = [GL, (0.235, 0.40), (0.405, 0.40), (0.595, 0.40), (0.765, 0.40), GR]   # the pavilion's girdle points

# Facets: (polygon, colour at its top, colour at its bottom). Light comes from the top left.
CROWN = [
    ([GL, TL, P], LIGHT, BLUE),               # left corner
    ([TL, M, P], ICE, LIGHT),                 # left star
    ([TL, TR, M], WHITE, LIGHT),              # the table, the brightest
    ([TR, Q, M], LIGHT, BLUE),                # right star
    ([TR, GR, Q], BLUE, DARK),                # right corner, in the shade
]
PAVILION = [
    ((PAV[0], PAV[1]), BLUE, DEEP),
    ((PAV[1], PAV[2]), LIGHT, DARK),
    ((PAV[2], PAV[3]), ICE, BLUE),            # the middle: the light that comes through
    ((PAV[3], PAV[4]), BLUE, DEEP),
    ((PAV[4], PAV[5]), DARK, NAVY),
]
SILHOUETTE = [GL, TL, TR, GR, CUL]


def _px(pt, box):
    """A unit point into the supersampled canvas: box = (x0, y0, size) in canvas pixels."""
    x0, y0, s = box
    return (x0 + pt[0] * s, y0 + pt[1] * s)


def _mask(size, pts):
    m = Image.new("L", (size, size), 0)
    ImageDraw.Draw(m).polygon(pts, fill=255)
    return np.asarray(m, dtype=np.float32) / 255.0


def _gradient(size, y0, y1, top, bottom):
    """A vertical colour ramp (size x size x 3) from `top` at y0 to `bottom` at y1."""
    ys = np.clip((np.arange(size, dtype=np.float32) - y0) / max(y1 - y0, 1.0), 0.0, 1.0)[:, None, None]
    t = np.asarray(top, dtype=np.float32)[None, None, :]
    b = np.asarray(bottom, dtype=np.float32)[None, None, :]
    return np.broadcast_to(t + (b - t) * ys, (size, size, 3))


def gem_layer(out_px, scale, outline):
    """The gem (no glow) as an RGBA image of out_px, the gem `scale` of the side, centred; outline:
    its width as a part of the gem's size."""
    size = out_px * SS
    s = size * scale
    box = ((size - s) / 2.0, (size - s) / 2.0 + s * 0.02, s)
    rgb = np.zeros((size, size, 3), dtype=np.float32)
    alpha = np.zeros((size, size), dtype=np.float32)
    # the outline: the silhouette drawn with a thick edge, under everything
    sil = [_px(p, box) for p in SILHOUETTE]
    ol = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(ol)
    d.polygon(sil, fill=255)
    w = max(1, int(round(outline * s)))
    d.line(sil + [sil[0]], fill=255, width=w * 2, joint="curve")
    for c in sil:
        d.ellipse([c[0] - w, c[1] - w, c[0] + w, c[1] + w], fill=255)
    olm = np.asarray(ol, dtype=np.float32) / 255.0
    rgb += np.asarray(NAVY, dtype=np.float32)[None, None, :] * olm[:, :, None]
    alpha = np.maximum(alpha, olm)
    # the facets, each a ramp from its top to its bottom
    facets = [(pts, top, bot) for pts, top, bot in CROWN]
    facets += [([a, b, CUL], top, bot) for (a, b), top, bot in PAVILION]
    for pts, top, bot in facets:
        poly = [_px(p, box) for p in pts]
        m = _mask(size, poly)
        ys = [p[1] for p in poly]
        col = _gradient(size, min(ys), max(ys), top, bot)
        rgb = rgb * (1.0 - m[:, :, None]) + col * m[:, :, None]
    # the facets' edges: thin icy lines (the cut catching the light)
    edges = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(edges)
    lw = max(1, int(round(s * 0.012)))
    for pts, _top, _bot in facets:
        poly = [_px(p, box) for p in pts]
        d.line(poly + [poly[0]], fill=255, width=lw)
    inside = Image.new("L", (size, size), 0)
    ImageDraw.Draw(inside).polygon(sil, fill=255)
    e = (np.asarray(edges, dtype=np.float32) / 255.0) * (np.asarray(inside, dtype=np.float32) / 255.0) * 0.55
    rgb = rgb * (1.0 - e[:, :, None]) + np.asarray(ICE, dtype=np.float32)[None, None, :] * e[:, :, None]
    # a glossy streak along the table's top left
    gloss = [_px(p, box) for p in [(0.33, 0.185), (0.56, 0.185), (0.40, 0.255), (0.27, 0.255)]]
    g = _mask(size, gloss) * 0.85
    rgb = rgb * (1.0 - g[:, :, None]) + np.asarray(WHITE, dtype=np.float32)[None, None, :] * g[:, :, None]
    img = np.dstack([np.clip(rgb, 0, 255), np.clip(alpha * 255.0, 0, 255)]).astype(np.uint8)
    big = Image.fromarray(img, "RGBA")
    return big.resize((out_px, out_px), Image.LANCZOS), box


def glint(size, c, r, alpha=1.0):
    """A four-point glint (RGBA, size x size) centred on c, arms r long."""
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    k = r * 0.2
    a = int(255 * alpha)
    d.polygon([(c[0], c[1] - r), (c[0] + k, c[1]), (c[0], c[1] + r), (c[0] - k, c[1])], fill=(255, 255, 255, a))
    d.polygon([(c[0] - r, c[1]), (c[0], c[1] - k), (c[0] + r, c[1]), (c[0], c[1] + k)], fill=(255, 255, 255, a))
    d.ellipse([c[0] - k * 1.4, c[1] - k * 1.4, c[0] + k * 1.4, c[1] + k * 1.4], fill=(255, 255, 255, a))
    return im


def make(out_px, scale, outline, glow, glint_r):
    gem, box = gem_layer(out_px, scale, outline)
    canvas = Image.new("RGBA", (out_px, out_px), (0, 0, 0, 0))
    if glow > 0:
        a = np.asarray(gem.split()[3], dtype=np.float32) / 255.0
        halo = Image.fromarray((a * 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(glow * out_px))
        h = np.asarray(halo, dtype=np.float32) / 255.0 * 0.75
        col = np.zeros((out_px, out_px, 4), dtype=np.float32)
        col[:, :, :3] = GLOW
        col[:, :, 3] = np.clip(h * 255.0, 0, 255)
        canvas = Image.alpha_composite(canvas, Image.fromarray(col.astype(np.uint8), "RGBA"))
    canvas = Image.alpha_composite(canvas, gem)
    if glint_r > 0:
        x0, y0, s = box
        gx = (x0 + 0.27 * s) / SS
        gy = (y0 + 0.17 * s) / SS
        big = glint(out_px * SS, (gx * SS, gy * SS), glint_r * out_px * SS)
        canvas = Image.alpha_composite(canvas, big.resize((out_px, out_px), Image.LANCZOS))
    return canvas


def ensure_import(png_path):
    sys.path.insert(0, HERE)
    from make_ui_icons import IMPORT_TEMPLATE
    imp = png_path + ".import"
    if not os.path.exists(imp):
        open(imp, "w").write(IMPORT_TEMPLATE % os.path.basename(png_path))


def main():
    args = sys.argv[1:]
    preview = None
    if "--preview" in args:
        i = args.index("--preview")
        preview = args[i + 1]
        del args[i:i + 2]
    out = args[0] if args else OUT
    os.makedirs(out, exist_ok=True)
    in_project = os.path.normpath(out) == os.path.normpath(OUT)
    big = make(192, 0.70, 0.035, 0.05, 0.13)
    small = make(64, 0.94, 0.06, 0.0, 0.11)
    for name, im in [("gem.png", big), ("gem_small.png", small)]:
        path = os.path.join(out, name)
        im.save(path, optimize=True)
        if in_project:
            ensure_import(path)
        print("wrote", path)
    if preview:
        sheet = Image.new("RGBA", (760, 300), (31, 24, 32, 255))
        light = Image.new("RGBA", (380, 120), (226, 226, 226, 255))
        sheet.paste(light, (380, 180))
        x = 10
        for px in [96, 64, 48, 32, 24, 16]:
            src = big if px >= 48 else small
            sheet.alpha_composite(src.resize((px, px), Image.LANCZOS), (x, 40))
            sheet.alpha_composite(src.resize((px, px), Image.LANCZOS), (380 + x // 2, 200))
            x += px + 14
        sheet.save(preview)
        print("preview", preview)


if __name__ == "__main__":
    main()
