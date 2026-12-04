"""The lobby aura of the legendary outfit NIGHT ALPHA (scripts/lobby_aura.gd): a spirit wolf of blue
fire rising behind the hero, and flames round his body. Drawn here as intensity masks (the shader
colours them: deep blue, neon blue, a white-hot core, and makes them flicker and rise).

The wolf: the game's own wolf mark (tools/media/make_icon.py: a faceted low-poly head, the eye
slanted, the ears up) turned into a side view with the mouth open: the same flat facets and
seams, its outline and seams lit like neon tubes, the eye white-hot; flame tongues stream up and
back from the brow, the ears and the mane, and the neck dissolves into fire. It faces right (away
from the hero, who stands to its left on screen).

Writes into assets/textures/ (lossless, mipmaps: soft gradients that VRAM compression would
band; listed in tools/qa/texture_import.py's SKIP):
  aura_wolf.png    512 x 512  the flame wolf head (grey = intensity)
  aura_flames.png  256 x 512  flames rising from the podium round the body
  aura_noise.png   128 x 128  tileable noise (R, G: the flames' wobble, B: flicker)
usage: python3 tools/media/make_aura.py [--out DIR] [--preview PNG]
Needs numpy, Pillow and scipy. Deterministic."""
from __future__ import annotations

import os
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
ARGS = sys.argv[1:]


def arg(name, default=None):
    return ARGS[ARGS.index(name) + 1] if name in ARGS else default


OUT = arg("--out", os.path.join(ROOT, "assets", "textures"))
PREVIEW = arg("--preview")
SS = 2                       # drawn at twice the size, filtered down

# The side view, facing right, in a unit box (y down). Named like make_icon.py's points.
W = {
    "NT": (0.935, 0.425), "NB": (0.925, 0.488), "UL": (0.80, 0.515), "MC": (0.615, 0.545),
    "LF": (0.845, 0.618), "LT": (0.835, 0.672), "JB": (0.64, 0.715), "TH": (0.52, 0.775),
    "S1": (0.83, 0.372), "S2": (0.70, 0.322), "BR": (0.625, 0.262), "EF": (0.565, 0.205),
    "ET": (0.515, 0.02), "EB": (0.395, 0.175),
    "M1": (0.31, 0.215), "M2": (0.215, 0.28), "M3": (0.265, 0.345), "M4": (0.12, 0.415),
    "M5": (0.205, 0.49), "M6": (0.065, 0.575), "M7": (0.185, 0.635), "M8": (0.085, 0.755),
    "M9": (0.245, 0.79), "M10": (0.19, 0.93), "M11": (0.36, 0.885), "M12": (0.43, 0.975),
    "CK": (0.47, 0.60), "C2": (0.40, 0.69),
    "E1": (0.605, 0.358), "E2": (0.715, 0.325), "E3": (0.69, 0.368), "E4": (0.625, 0.388),
}
OUTLINE = ["NT", "NB", "UL", "MC", "LF", "LT", "JB", "TH", "M12", "M11", "M10", "M9", "M8", "M7", "M6", "M5",
           "M4", "M3", "M2", "M1", "EB", "ET", "EF", "BR", "S2", "S1"]
# The facets' seams (as the mark's): brow, cheek, jaw, the snout's ridge, the mane's layers.
SEAMS = [("S2", "E2"), ("BR", "E1"), ("EF", "E1"), ("E4", "MC"), ("E1", "CK"), ("CK", "JB"), ("CK", "TH"),
         ("M3", "CK"), ("M5", "C2"), ("C2", "TH"), ("S1", "UL"), ("EB", "M3"), ("C2", "M9")]
# Facet shades (the mark's light from above): brighter facets glow a little more.
FACETS = [(("S1", "S2", "E2", "E3", "UL", "NB", "NT"), 1.0), (("S2", "BR", "E1", "E2"), 1.15),
          (("BR", "EF", "E1"), 1.1), (("EF", "ET", "EB", "M3", "CK", "E1"), 0.95),
          (("E4", "E3", "UL", "MC"), 0.85), (("E1", "E4", "MC", "JB", "CK"), 0.8),
          (("CK", "JB", "TH"), 0.65), (("M3", "M5", "C2", "CK"), 0.75), (("C2", "M9", "M11", "M12", "TH"), 0.6),
          (("M1", "M2", "M3", "EB"), 0.9), (("M3", "M4", "M5"), 0.7), (("M5", "M6", "M7", "M9", "C2"), 0.62)]
EYE = ["E1", "E2", "E3", "E4"]
INNER_EAR = [(0.50, 0.075), (0.455, 0.19), (0.535, 0.195)]
FANGS = [[(0.842, 0.508), (0.822, 0.6), (0.802, 0.515)], [(0.735, 0.522), (0.722, 0.585), (0.705, 0.527)],
         [(0.808, 0.622), (0.80, 0.563), (0.785, 0.626)]]
NOSE = [(0.935, 0.425), (0.905, 0.405), (0.885, 0.44), (0.925, 0.47)]


def tileable_noise(n, scale, seed):
    """Smooth periodic noise in 0..1 (n x n), features about `scale` px (filtered white noise)."""
    rng = np.random.default_rng(seed)
    f = np.fft.fft2(rng.standard_normal((n, n)))
    k = np.fft.fftfreq(n)
    kk = np.hypot(*np.meshgrid(k, k))
    f *= np.exp(-(kk * scale) ** 2 * 2.0)
    a = np.real(np.fft.ifft2(f))
    return (a - a.min()) / (a.max() - a.min())


def stretched_noise(h, w, sx, sy, seed):
    """Smooth noise in 0..1 with features sx x sy px (tall ones make flame tongues)."""
    rng = np.random.default_rng(seed)
    g = rng.random((int(h / sy) + 3, int(w / sx) + 3))
    a = ndimage.zoom(g, (sy, sx), order=3)[:h, :w]
    return np.clip(a, 0, 1)


def poly(d, names, fill, scale):
    d.polygon([(W[k][0] * scale, W[k][1] * scale) for k in names], fill=fill)


def wolf_head(size=512):
    S = size * SS
    body = Image.new("L", (S, S), 0)
    db = ImageDraw.Draw(body)
    poly(db, OUTLINE, 255, S)
    shade = Image.new("L", (S, S), 0)
    ds = ImageDraw.Draw(shade)
    for names, k in FACETS:
        poly(ds, names, int(min(255, 150 * k)), S)
    lines = Image.new("L", (S, S), 0)
    dl = ImageDraw.Draw(lines)
    lw = int(0.028 * S)
    dl.line([(W[k][0] * S, W[k][1] * S) for k in OUTLINE + OUTLINE[:1]], fill=255, width=lw, joint="curve")
    for a, b in SEAMS:
        dl.line([(W[a][0] * S, W[a][1] * S), (W[b][0] * S, W[b][1] * S)], fill=150, width=max(2, lw // 2))
    dl.polygon([(x * S, y * S) for x, y in INNER_EAR], fill=120)
    for f in FANGS:
        dl.polygon([(x * S, y * S) for x, y in f], fill=230)
    dl.polygon([(x * S, y * S) for x, y in NOSE], fill=200)
    eye = Image.new("L", (S, S), 0)
    poly(ImageDraw.Draw(eye), EYE, 255, S)

    def down(im):
        return np.asarray(im.resize((size, size), Image.LANCZOS), float) / 255.0
    m, sh, ln, ey = down(body), down(shade), down(lines), down(eye)
    yy, xx = np.mgrid[0:size, 0:size] / size
    # the head: facets of dim fire with brighter wisps rising inside (the shader makes them flow),
    # lit seams and outline, a white-hot eye with a halo
    wisp = stretched_noise(size, size, size / 30, size / 7, 5)
    head = m * (0.25 + 0.24 * sh + 0.38 * np.clip((wisp - 0.42) * 2.5, 0, 1)) * (1.15 - 0.4 * yy)
    head = np.maximum(head, ln * 0.92)
    head = np.maximum(head, ey)
    head = np.maximum(head, ndimage.gaussian_filter(ey, size / 60) * 1.6)
    # the neck dissolves into fire: the head fades out below 75 % of the box, with tongues
    fade = np.clip((0.97 - yy) / 0.22, 0, 1)
    tong = stretched_noise(size, size, size / 22, size / 6, 7)
    head *= np.clip(fade * (0.6 + 0.8 * tong), 0, 1)
    # flames streaming up and back from the edges that face up or back (brow, ears, mane)
    gy = ndimage.sobel(ndimage.gaussian_filter(m, 2.0), axis=0)
    gx = ndimage.sobel(ndimage.gaussian_filter(m, 2.0), axis=1)
    src = np.clip(gy + 0.7 * np.clip(gx, 0, None), 0, None)
    src = ndimage.gaussian_filter(src, size / 160)
    src /= max(src.max(), 1e-6)
    flames = np.zeros_like(m)
    for k in range(1, 48):
        dy, dx = -k * size * 0.0058, -k * size * 0.0024
        sh_ = ndimage.shift(src, (dy, dx), order=1, mode="constant")
        flames = np.maximum(flames, sh_ * (0.94 ** k))
    t1 = stretched_noise(size, size, size / 16, size / 3.2, 11)
    t2 = stretched_noise(size, size, size / 36, size / 7, 12)
    tongues = np.clip((t1 * 0.65 + t2 * 0.45 - 0.3) * 2.6, 0, 1)
    flames = ndimage.gaussian_filter(flames * tongues, 1.4)
    flames *= 1 - 0.7 * m
    out = np.maximum(head, flames * 0.95)
    out = np.maximum(out, ndimage.gaussian_filter(out, size / 45) * 0.75)       # a soft halo
    # keep clear of the box's border (mipmaps, the quad's edge)
    edge = np.minimum.reduce([xx, 1 - xx, yy, 1 - yy])
    out *= np.clip(edge / 0.03, 0, 1)
    return np.clip(out, 0, 1)


def body_flames(w=256, h=512):
    """Flames rising from the podium round the hero: a wide base, tongues up to his shoulders,
    brightest at the sides (the middle is behind him anyway)."""
    yy, xx = np.mgrid[0:h, 0:w]
    u = xx / (w - 1) * 2 - 1                 # -1..1 across
    v = 1 - yy / (h - 1)                     # 0 at the bottom, 1 at the top
    t1 = stretched_noise(h, w, w / 9, h / 5, 21)
    t2 = stretched_noise(h, w, w / 22, h / 9, 22)
    reach = 0.45 + 0.5 * stretched_noise(h, w, w / 6, h * 2, 23)       # how high each tongue climbs
    body = np.clip(1 - (v / reach) ** 1.6, 0, 1)
    tongues = np.clip((t1 * 0.6 + t2 * 0.5 - 0.3) * 2.2, 0, 1)
    sides = np.clip(np.abs(u) * 1.35, 0.25, 1)
    shape = np.clip((1 - np.abs(u) ** 2.2) * 1.4, 0, 1)                   # a candle flame's outline
    out = body * tongues * sides * shape
    out = np.maximum(out, np.clip(1 - v / 0.06, 0, 1) * shape * 0.8)      # the base on the podium
    out = ndimage.gaussian_filter(out, 1.0)
    edge = np.minimum.reduce([xx / w, 1 - xx / w, yy / h, 1 - yy / h])
    return np.clip(out * np.clip(edge / 0.03, 0, 1), 0, 1)


def noise_rgb(n=128):
    return np.stack([tileable_noise(n, 10, 31), tileable_noise(n, 10, 32), tileable_noise(n, 4, 33)], -1)


def write_import(path):
    """Lossless with mipmaps (like glow.png): the soft gradients stay clean."""
    res = "res://" + os.path.relpath(path, ROOT).replace(os.sep, "/")
    lines = ["[remap]", "", 'importer="texture"', 'type="CompressedTexture2D"', "", "[deps]", "",
             'source_file="%s"' % res, "", "[params]", "",
             "compress/mode=0", "compress/high_quality=false", "compress/lossy_quality=0.7",
             "compress/uastc_level=0", "compress/rdo_quality_loss=0.0", "compress/hdr_compression=1",
             "compress/normal_map=0", "compress/channel_pack=0", "mipmaps/generate=true", "mipmaps/limit=-1",
             "roughness/mode=0", 'roughness/src_normal=""', "process/channel_remap/red=0",
             "process/channel_remap/green=1", "process/channel_remap/blue=2", "process/channel_remap/alpha=3",
             "process/fix_alpha_border=true", "process/premult_alpha=false", "process/normal_map_invert_y=false",
             "process/hdr_as_srgb=false", "process/hdr_clamp_exposure=false", "process/size_limit=0",
             "detect_3d/compress_to=0", ""]
    imp = path + ".import"
    if os.path.exists(imp):
        head = open(imp).read().split("[params]")[0]
        open(imp, "w").write(head + "\n".join(lines[lines.index("[params]"):]))
    else:
        open(imp, "w").write("\n".join(lines))


def save(name, arr, mode):
    path = os.path.join(OUT, name)
    Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8), mode).save(path, optimize=True)
    if os.path.normpath(OUT) == os.path.join(ROOT, "assets", "textures"):
        write_import(path)
    print("wrote", path, os.path.getsize(path), "bytes")


def preview(wolf, flames, path):
    """The two masks coloured as the shader does, on the lobby's dusk."""
    def tint(i):
        deep, mid, core = np.array([0.02, 0.16, 0.7]), np.array([0.1, 0.55, 1.0]), np.array([0.8, 0.96, 1.0])
        a = np.clip((i - 0.12) / 0.45, 0, 1)[..., None]
        b = np.clip((i - 0.7) / 0.3, 0, 1)[..., None]
        return (deep * (1 - a) + mid * a) * (1 - b) + core * b
    bg = np.zeros((512, 768, 3)) + np.array([0.16, 0.08, 0.22])
    f = np.asarray(Image.fromarray((flames * 255).astype(np.uint8)).resize((256, 512)), float) / 255
    bg[:, 40:296] += tint(f) * f[..., None]
    bg[:, 256:768] += tint(wolf) * wolf[..., None]
    Image.fromarray((np.clip(bg, 0, 1) * 255).astype(np.uint8)).save(path)
    print("preview", path)


def main():
    os.makedirs(OUT, exist_ok=True)
    wolf = wolf_head()
    flames = body_flames()
    save("aura_wolf.png", wolf, "L")
    save("aura_flames.png", flames, "L")
    save("aura_noise.png", noise_rgb(), "RGB")
    if PREVIEW:
        preview(wolf, flames, PREVIEW)


if __name__ == "__main__":
    main()
