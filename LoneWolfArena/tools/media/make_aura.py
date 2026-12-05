"""The lobby aura of the legendary outfit NIGHT ALPHA (scripts/lobby_aura.gd): a spirit wolf of blue
fire rising behind the hero, and flames round his body. Drawn here as intensity masks (the shader
colours them: deep blue, neon blue, a white-hot core, and makes them flicker and rise).

The wolf: a snarling wolf head in side view, facing right (away from the hero, who stands to its
left on screen): the ear up, the eye slanted under a heavy brow, the lips drawn back from the
fangs. Its fur flows back along the face and up and back in the mane as strands of fire (noise
smeared along the fur's flow), a rim of light runs round it, brightest on top, the eye and the
fangs are white-hot, the middle stays dim (a spirit: one sees through it). The mane breaks into
curled tongues of flame, more flames stream up and back off its crown, and the neck dissolves
into fire.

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


def catmull(points, n=16, closed=False):
    """A Catmull-Rom curve through the points (n samples a span)."""
    P = np.asarray(points, float)
    P = np.vstack([P[-1:], P, P[:2]]) if closed else np.vstack([P[:1], P, P[-1:]])
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for t in np.linspace(0, 1, n, endpoint=False):
            out.append(0.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                              + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    if not closed:
        out.append(P[-2])
    return np.array(out)


def resample(poly, step):
    """The polyline's points every `step` along it, and its length."""
    seg = np.diff(poly, axis=0)
    L = np.r_[0, np.cumsum(np.hypot(seg[:, 0], seg[:, 1]))]
    s = np.arange(0, L[-1], step)
    return np.stack([np.interp(s, L, poly[:, 0]), np.interp(s, L, poly[:, 1])], 1), L[-1]


def lic(noise, dirx, diry, steps, h):
    """Smear noise along the direction field (both ways): fur strands, flame streaks."""
    H, W = noise.shape
    yy, xx = np.mgrid[0:H, 0:W].astype(float)
    acc = noise.copy()
    wsum = np.ones_like(noise)
    for sgn in (1, -1):
        px, py = xx.copy(), yy.copy()
        for k in range(1, steps + 1):
            ix = np.clip(px, 0, W - 1).astype(int)
            iy = np.clip(py, 0, H - 1).astype(int)
            px = px + sgn * dirx[iy, ix] * h
            py = py + sgn * diry[iy, ix] * h
            w = 1 - k / (steps + 1)
            acc += w * ndimage.map_coordinates(noise, [py, px], order=1, mode="nearest")
            wsum += w
    return acc / wsum


def smoothstep(a, b, x):
    """0 below a, 1 above b, smooth between."""
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# The head, facing right, in a unit box (y down): its outline from the nose over the head to the
# neck and back along the jaw and the open mouth.
FACE_TOP = [(0.955, 0.402), (0.94, 0.366), (0.885, 0.347), (0.80, 0.333), (0.73, 0.305), (0.67, 0.262),
            (0.615, 0.21)]
EAR = [(0.615, 0.21), (0.59, 0.13), (0.552, 0.018), (0.50, 0.10), (0.458, 0.178)]
MANE = [(0.458, 0.178), (0.36, 0.20), (0.255, 0.255), (0.165, 0.35), (0.10, 0.48), (0.075, 0.63),
        (0.10, 0.79), (0.15, 0.95)]
BOTTOM = [(0.15, 0.95), (0.29, 0.985), (0.43, 0.975)]
THROAT = [(0.43, 0.975), (0.49, 0.875), (0.545, 0.785), (0.60, 0.725)]
JAW = [(0.60, 0.725), (0.68, 0.688), (0.76, 0.658), (0.825, 0.632), (0.85, 0.603)]
LOWER_LIP = [(0.85, 0.603), (0.835, 0.585), (0.78, 0.576), (0.70, 0.56), (0.645, 0.535), (0.607, 0.503)]
UPPER_LIP = [(0.607, 0.503), (0.65, 0.49), (0.72, 0.478), (0.80, 0.47), (0.875, 0.465), (0.93, 0.455),
             (0.955, 0.43), (0.955, 0.402)]
MOUTH = LOWER_LIP + UPPER_LIP[1:-2]
FANGS = [[(0.897, 0.461), (0.866, 0.465), (0.878, 0.54)],      # upper canine
         [(0.93, 0.455), (0.915, 0.458), (0.925, 0.482)],       # upper incisor
         [(0.80, 0.469), (0.778, 0.472), (0.79, 0.503)],        # upper premolar
         [(0.825, 0.584), (0.798, 0.579), (0.812, 0.522)],      # lower canine
         [(0.755, 0.571), (0.736, 0.567), (0.746, 0.545)]]      # lower premolar
EYE_UP = [(0.697, 0.349), (0.668, 0.326), (0.635, 0.316), (0.606, 0.318)]
EYE_LO = [(0.606, 0.318), (0.64, 0.338), (0.675, 0.347), (0.697, 0.349)]
BROW = [(0.725, 0.326), (0.69, 0.304), (0.64, 0.286), (0.585, 0.282)]
WRINKLES = [[(0.77 + 0.032 * i, 0.352), (0.772 + 0.032 * i, 0.372), (0.785 + 0.032 * i, 0.398)]
            for i in range(3)]
NOSE = (0.936, 0.392)
CHEEK = [(0.545, 0.255), (0.505, 0.36), (0.49, 0.47), (0.515, 0.6), (0.57, 0.71)]
EAR_IN = [(0.595, 0.205), (0.572, 0.12), (0.552, 0.06)]


def outline():
    """The head's outline as one closed polygon (the mouth open: the lips run into it)."""
    parts = [catmull(FACE_TOP, 20), catmull(EAR, 10), catmull(MANE, 16),
             catmull(BOTTOM, 12), catmull(THROAT, 10), catmull(JAW, 14),
             catmull(LOWER_LIP, 12), catmull(UPPER_LIP, 14)]
    return np.vstack(parts)


def tongues_along(base, n, length, width, lean, curl, seed, inset=0.02, jitter=0.35):
    """Flame tongues of fur along a curve that runs like the outline (outward is on the right-hand
    side of the travel, as seen): n tapered curved blades rooted just inside the curve, pointing
    out and `lean` of the way up and back, their tips curling up by `curl`."""
    rng = np.random.default_rng(seed)
    pts, _ = resample(catmull(base, 24), 0.002)
    seg = np.gradient(pts, axis=0)
    seg /= np.linalg.norm(seg, axis=1, keepdims=True)
    normal = np.stack([-seg[:, 1], seg[:, 0]], 1)
    polys = []
    m = len(pts)
    for i in range(n):
        f = (i + 0.5 + rng.uniform(-jitter, jitter)) / n
        j = int(np.clip(f, 0, 1) * (m - 1))
        p = pts[j] - normal[j] * inset
        d = normal[j] * (1 - lean) + np.array([-0.5, -0.86]) * lean
        d /= np.linalg.norm(d)
        perp = np.array([-d[1], d[0]])
        L = length * rng.uniform(0.6, 1.3)
        Wd = width * rng.uniform(0.75, 1.25)
        c = rng.uniform(0.6, 1.4) * curl
        t = np.linspace(0, 1, 14)
        up = np.array([0.0, -1.0])
        centre = p[None] + d[None] * (L * t)[:, None] + up[None] * (c * L * t ** 2)[:, None]
        half = (Wd / 2) * (1 - t) ** 0.9
        left = centre + perp[None] * half[:, None]
        right = centre - perp[None] * half[:, None]
        polys.append(np.vstack([left, right[::-1]]))
    return polys


def draw_mask(size, polys, width=0, fill=255, closed=True):
    """Polygons filled (or polylines `width` wide), drawn at SS times the size and filtered down."""
    S = size * SS
    im = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(im)
    for p in polys:
        q = [(float(x) * S, float(y) * S) for x, y in p]
        if closed and width == 0:
            d.polygon(q, fill=fill)
        else:
            d.line(q, fill=fill, width=max(1, int(width * S)), joint="curve")
    return np.asarray(im.resize((size, size), Image.LANCZOS), float) / 255.0


def warp(a, amount, seed, scale):
    """Displace an image by smooth noise (curls the flames)."""
    S = a.shape[0]
    yy, xx = np.mgrid[0:S, 0:S].astype(float)
    ox = (stretched_noise(S, S, S / scale, S / scale, seed) - 0.5) * 2 * amount * S
    oy = (stretched_noise(S, S, S / scale, S / scale, seed + 1) - 0.5) * 2 * amount * S
    return ndimage.map_coordinates(a, [yy + oy, xx + ox], order=1, mode="constant")


def wolf_head(size=512):
    """The flame wolf's intensity (0..1, size x size)."""
    S = size
    yy, xx = np.mgrid[0:S, 0:S] / S
    out_line = outline()
    tuft_polys = (tongues_along(MANE[:-1], 13, 0.13, 0.065, 0.6, 0.55, 3)
                  + tongues_along(MANE[1:], 8, 0.08, 0.05, 0.4, 0.4, 5, inset=0.035)
                  + tongues_along(THROAT, 5, 0.06, 0.045, 0.15, -0.15, 4))
    m = np.maximum(draw_mask(S, [out_line]), draw_mask(S, tuft_polys))
    mouth = draw_mask(S, [MOUTH])
    m = np.clip(m - mouth, 0, 1)
    # outward normals and the distance in from the edge
    sm = ndimage.gaussian_filter(m, 2.0)
    gy, gx = np.gradient(sm)
    gl = np.hypot(gx, gy) + 1e-6
    nx, ny = -gx / gl, -gy / gl                        # outward
    din = ndimage.distance_transform_edt(m > 0.5) / S
    # the fur's flow: back along the face, up and back in the mane
    w = smoothstep(0.45, 0.68, xx)
    fx = -(0.55 * (1 - w) + 1.0 * w)
    fy = -(0.85 * (1 - w) + 0.18 * w)
    fl = np.hypot(fx, fy)
    fx, fy = fx / fl, fy / fl
    rng = np.random.default_rng(7)
    n1 = ndimage.gaussian_filter(rng.random((S, S)), 0.7)
    strands = lic(n1, fx, fy, 12, 1.4)
    strands = (strands - strands.mean()) / (strands.std() + 1e-6)
    n2 = ndimage.gaussian_filter(rng.random((S, S)), 2.2)
    big = lic(n2, fx, fy, 10, 3.0)
    big = (big - big.mean()) / (big.std() + 1e-6)
    fur = np.clip(0.5 + 0.32 * strands + 0.14 * big, 0, 1)
    # the head's light: from above (the forehead, the snout's ridge), a rim round the edge; the
    # middle darker (a spirit: one sees through it)
    top = np.clip(-ny, 0, 1)
    rim = np.exp(-din / 0.014) * (0.5 + 0.5 * top)
    deep_in = smoothstep(0.0, 0.14, din)
    face = smoothstep(0.56, 0.7, xx)               # the face: calmer fur, so its lines read
    vol = m * (0.1 + 0.1 * (1 - yy) + (0.42 - 0.14 * face) * fur ** 1.7) * (1 - 0.28 * deep_in)
    head = vol + m * rim * 0.72
    # the face's lines: the brow, the snarl's wrinkles, the lips, the inner ear's edge
    lines = np.zeros((S, S))
    lines = np.maximum(lines, draw_mask(S, [catmull(BROW, 10)], width=0.012, closed=False) * 0.85)
    lines = np.maximum(lines, draw_mask(S, [catmull(w_, 8) for w_ in WRINKLES], width=0.006, closed=False) * 0.42)
    lines = np.maximum(lines, draw_mask(S, [catmull(UPPER_LIP[:-2], 10), catmull(LOWER_LIP, 10)], width=0.008,
                                        closed=False) * 0.8)
    lines = np.maximum(lines, draw_mask(S, [catmull(EAR_IN, 8)], width=0.007, closed=False) * 0.55)
    lines = ndimage.gaussian_filter(lines, 0.6)
    head = np.maximum(head, lines * m)
    # the cheek's ruff: a soft lit fold in the fur from behind the eye down to the throat
    cheek = ndimage.gaussian_filter(draw_mask(S, [catmull(CHEEK, 12)], width=0.02, closed=False), 3.0)
    head = head + cheek * m * (0.3 + 0.5 * fur) * 0.45
    # the inner ear and the mouth darker; the teeth white-hot; the nose a dark tip with a shine
    head = head * (1 - 0.5 * draw_mask(S, [[(0.588, 0.2), (0.556, 0.06), (0.515, 0.14), (0.49, 0.19)]]))
    head = np.maximum(head, mouth * 0.1)
    teeth = draw_mask(S, FANGS)
    head = np.maximum(head, teeth * 0.95)
    nose = np.exp(-(((xx - NOSE[0]) / 0.024) ** 2 + ((yy - NOSE[1]) / 0.02) ** 2))
    head = head * (1 - 0.55 * nose) + 0.55 * np.exp(-(((xx - 0.93) / 0.012) ** 2 + ((yy - 0.378) / 0.006) ** 2))
    # the eye: white-hot with a halo
    eye = draw_mask(S, [np.vstack([catmull(EYE_UP, 8), catmull(EYE_LO, 8)])])
    head = np.maximum(head, eye)
    head = head + ndimage.gaussian_filter(eye, S / 55) * 1.6
    # the neck dissolves into fire below 70 % of the box
    tong = stretched_noise(S, S, S / 24, S / 6, 17)
    fade = np.clip((0.97 - yy) / 0.27, 0, 1)
    head *= np.clip(fade * (0.5 + 1.0 * tong), 0, 1)
    # flames: streaming up and back from the edges facing up or back (the mane, the ear, the brow)
    edge = np.exp(-din / 0.01) * m
    src = edge * np.clip(top + 0.9 * np.clip(-nx, 0, 1), 0, 1) * (1 - smoothstep(0.6, 0.78, xx)) * fade
    src = ndimage.gaussian_filter(src, 1.5)
    flames = np.zeros_like(m)
    for k in range(1, 70):
        dy = -k * S * 0.0047
        dx = -k * S * 0.0017
        sh = ndimage.shift(src, (dy, dx), order=1, mode="constant")
        flames = np.maximum(flames, sh * (0.966 ** k))
    t1 = stretched_noise(S, S, S / 14, S / 3.0, 11)
    t2 = stretched_noise(S, S, S / 30, S / 6.0, 12)
    tongues = np.clip((t1 * 0.6 + t2 * 0.5 - 0.27) * 2.5, 0, 1)
    flames = warp(flames * tongues, 0.025, 31, 7)
    flames = ndimage.gaussian_filter(flames, 1.3) * (1 - 0.9 * m)
    # long blades of flame off the crown and the mane, bright at the root and fading to the tip
    im = Image.new("L", (S * SS, S * SS), 0)
    d = ImageDraw.Draw(im)
    for poly in (tongues_along([(0.62, 0.2), (0.5, 0.17), (0.36, 0.2), (0.22, 0.3), (0.12, 0.46), (0.08, 0.62)],
                               9, 0.26, 0.085, 0.8, 0.5, 21, inset=0.05)
                 + tongues_along(MANE[3:], 6, 0.2, 0.07, 0.75, 0.6, 22, inset=0.04)):
        n = len(poly) // 2
        for i in range(n - 1):
            quad = [poly[i], poly[i + 1], poly[len(poly) - 2 - i], poly[len(poly) - 1 - i]]
            v = int(255 * (1 - i / (n - 1)) ** 1.3)
            d.polygon([(float(x) * S * SS, float(y) * S * SS) for x, y in quad], fill=v)
    blades = np.asarray(im.resize((S, S), Image.LANCZOS), float) / 255.0
    blades = ndimage.gaussian_filter(warp(blades, 0.012, 41, 9), 2.2) * (1 - 0.9 * m)
    flames = np.maximum(flames, blades * 0.75)
    out = np.maximum(head, flames)
    out = out + ndimage.gaussian_filter(out, S / 40) * 0.4          # a soft halo
    edge_box = np.minimum.reduce([xx, 1 - xx, yy, 1 - yy])
    out *= np.clip(edge_box / 0.03, 0, 1)
    return np.clip(out, 0, 1)


def body_flames(w=256, h=512):
    """Flames rising from the podium round the hero: a wide base, tongues up to his shoulders (the
    quad is 2.3 m from the floor, scripts/lobby_aura.gd: his shoulders at v 0.64), brightest at the
    sides (the middle is behind him anyway). On the wolf's side (+u) the tongues lean out as they
    rise, toward its neck, and climb a little higher: the two layers read as one fire."""
    yy, xx = np.mgrid[0:h, 0:w]
    u = xx / (w - 1) * 2 - 1                 # -1..1 across
    v = 1 - yy / (h - 1)                     # 0 at the bottom, 1 at the top
    lean = np.clip(u + 0.15, 0, 1) * v ** 1.5 * 0.3 * (w - 1) / 2      # px the wolf's side bends out

    def leaning(a):
        return ndimage.map_coordinates(a, [yy, xx - lean], order=1, mode="nearest")
    t1 = leaning(stretched_noise(h, w, w / 9, h / 5, 21))
    t2 = leaning(stretched_noise(h, w, w / 22, h / 9, 22))
    reach = 0.7 + 0.3 * leaning(stretched_noise(h, w, w / 6, h * 2, 23)) + 0.08 * np.clip(u, 0, 1)
    body = np.clip(1 - (v / reach) ** 2.5, 0, 1)                         # how high each tongue climbs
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
