"""The lobby aura of the legendary outfit NIGHT ALPHA (scripts/lobby_aura.gd), as the owner's concept
of the lobby draws it: blue fire envelops the hero and a spirit wolf's head of blue fire comes out
behind his left shoulder. Drawn here as intensity masks from numbers alone (outlines, capsules,
seeded noise: no picture is read, no image tool used); the shader colours them (deep blue, neon
blue, a white-hot core) and makes them flicker and rise.

The wolf (spirit_wolf): a snarling wolf's head in side view facing right (the viewer's right, away
from the hero): the ears up, one eye white-hot under a heavy brow, the lips drawn back from white
fangs, a see-through dark fill with sparse bright strands of fur along its flow, a thin bright rim
and contour lines, wisps of fire off the mane, the neck dissolving into flame at the bottom.
The body's fire (body_fire), two layers: the outline, a thin bright glow hugging STAND TALL's own
silhouette as the lobby's camera sees it (baked from the model by tests/aura_silhouette.gd into
aura_stance.png next to this script, GROW_M outside it) and a softer one round it, the silhouette
filled (seen between his arms and body), all computed SIL_SS times finer and averaged down (a
smooth edge, no staircase on a large screen); and the flames, tongues rooted along both sides from
the platform up past the shoulders (FIRE_RUNS, brighter at their edges, fading to their tips), thin
wisps round the legs and arms (FIRE_WISPS), a faint haze and the glow at his feet. The lobby fades
the outline when he turns or stands in another pose and keeps the flames (scripts/lobby_aura.gd).
wolf_head() and body_flames() are the first drawing (1.13), still used by make_banners.py and
make_avatars.py for NIGHT ALPHA's card and portrait.

Writes into assets/textures/ (lossless, mipmaps: soft gradients that VRAM compression would
band; listed in tools/qa/texture_import.py's SKIP):
  aura_wolf.png    512 x 512  the spirit wolf's head (grey = intensity)
  aura_flames.png  256 x 512  the fire round the body (the quad FIRE_QUAD m, its bottom FIRE_Y0 m):
                              R the flames, G the outline round STAND TALL
  aura_noise.png   128 x 128  tileable noise (R, G: the flames' wobble, B: flicker)
usage: python3 tools/media/make_aura.py [--out DIR] [--preview PNG]
(--preview: both masks coloured as the shader does, round a dark STAND TALL on the lobby's dusk.)
Reads aura_stance.png (make it first with tests/aura_silhouette.gd when STAND TALL, NIGHT ALPHA or
the lobby's camera change).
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


# ----------------------------------------------------------------------------- the lobby aura
# Since 1.14 the lobby draws the owner's concept of it: blue fire ENVELOPS the hero (tongues of flame
# rising from the platform along both sides up past the shoulders, thin wisps round the legs and
# arms, brightest at his outline) and a spirit wolf's head of blue fire comes out right behind his
# left shoulder (the viewer's right), close to his head, snarling to the viewer's right, one eye
# white-hot, its neck dissolving into the body's fire. spirit_wolf() and body_fire() draw them from
# the numbers below and STAND TALL's silhouette baked from our model (aura_stance.png). wolf_head() and body_flames() above are the first
# drawing, still used by make_banners.py (NIGHT ALPHA's card) and make_avatars.py (its portrait).

def spline(pts, n=10):
    """Catmull-Rom through the points (unit box); a point given twice makes a corner."""
    segs, cur = [], [pts[0]]
    for p in pts[1:]:
        if p == cur[-1]:
            segs.append(cur)
            cur = [p]
        else:
            cur.append(p)
    segs.append(cur)
    return np.vstack([catmull(s, n) for s in segs if len(s) >= 2])


def fill_shape(S, pts, n=10):
    """The closed spline through the points, filled (S x S)."""
    im = Image.new("L", (S * SS, S * SS), 0)
    ImageDraw.Draw(im).polygon([(float(x) * S * SS, float(y) * S * SS) for x, y in spline(pts, n)], fill=255)
    return np.asarray(im.resize((S, S), Image.LANCZOS), float) / 255.0


def stroke(S, pts, width, n=10):
    """The spline through the points as a line `width` wide (S x S)."""
    im = Image.new("L", (S * SS, S * SS), 0)
    ImageDraw.Draw(im).line([(float(x) * S * SS, float(y) * S * SS) for x, y in spline(pts, n)], fill=255,
                            width=max(1, int(round(width * S * SS))), joint="curve")
    return np.asarray(im.resize((S, S), Image.LANCZOS), float) / 255.0


# The spirit wolf in a unit box (y down), facing right: its outline from the near ear's tip round the
# mane, the neck's foot, the throat and the open jaws to the nose and back over the brow and the far
# ear. MC: the mouth's corner, JT: the lower jaw's tip, CAN: the upper canine's tip.
SW_TIP_N, SW_TIP_F, SW_MC = (0.31, 0.07), (0.597, 0.105), (0.565, 0.574)
SW_CAN, SW_JT = (0.778, 0.682), (0.75, 0.714)
SW_OUTLINE = [SW_TIP_N, SW_TIP_N, (0.298, 0.16), (0.296, 0.245), (0.25, 0.275), (0.18, 0.33), (0.13, 0.41),
              (0.105, 0.50), (0.12, 0.58), (0.165, 0.65), (0.215, 0.72), (0.255, 0.80), (0.285, 0.90), (0.31, 1.04),
              (0.31, 1.04), (0.50, 1.04), (0.50, 1.04), (0.505, 0.93), (0.525, 0.86), (0.56, 0.82), (0.61, 0.80),
              (0.645, 0.785), (0.68, 0.778), (0.72, 0.755), (0.746, 0.733), SW_JT, SW_JT, (0.735, 0.706),
              (0.70, 0.694), (0.65, 0.664), (0.60, 0.622), SW_MC, SW_MC, (0.62, 0.597), (0.67, 0.62), (0.72, 0.641),
              (0.765, 0.656), SW_CAN, SW_CAN, (0.785, 0.652), (0.81, 0.648), (0.832, 0.625), (0.84, 0.603),
              (0.855, 0.595), (0.862, 0.578), (0.852, 0.56), (0.83, 0.545), (0.79, 0.51), (0.752, 0.466),
              (0.742, 0.43), (0.742, 0.43), (0.755, 0.39), (0.735, 0.35), (0.69, 0.30), (0.69, 0.30), (0.655, 0.225),
              (0.626, 0.16), SW_TIP_F, SW_TIP_F, (0.578, 0.145), (0.56, 0.19), (0.545, 0.24), (0.545, 0.24),
              (0.50, 0.235), (0.455, 0.25), (0.455, 0.25), (0.42, 0.20), (0.38, 0.15), (0.335, 0.10), SW_TIP_N]
SW_MOUTH = [SW_MC, SW_MC, (0.62, 0.599), (0.67, 0.622), (0.72, 0.643), (0.77, 0.658), (0.785, 0.654), (0.785, 0.654),
            (0.775, 0.69), SW_JT, SW_JT, (0.735, 0.704), (0.70, 0.692), (0.65, 0.662), (0.60, 0.62), SW_MC]
SW_EYE = [(0.54, 0.40), (0.565, 0.397), (0.595, 0.405), (0.625, 0.425), (0.646, 0.452), (0.646, 0.452), (0.62, 0.451),
          (0.59, 0.441), (0.56, 0.425), (0.54, 0.40)]
SW_NOSE = [(0.79, 0.552), (0.83, 0.55), (0.855, 0.562), (0.862, 0.579), (0.853, 0.594), (0.82, 0.597), (0.795, 0.585),
           (0.79, 0.552)]
SW_EARS_IN = [[(0.315, 0.125), (0.315, 0.125), (0.31, 0.20), (0.325, 0.255), (0.39, 0.245), (0.405, 0.22), (0.375, 0.17),
               (0.34, 0.135), (0.315, 0.125)],
              [(0.597, 0.14), (0.597, 0.14), (0.582, 0.19), (0.576, 0.24), (0.64, 0.26), (0.646, 0.235), (0.62, 0.18),
               (0.597, 0.14)]]
# darker zones (x, y, rx, ry, amount): the temple behind the eye, the muzzle's side, the forehead, the mane
SW_DARK = [(0.50, 0.40, 0.06, 0.05, 0.10), (0.70, 0.54, 0.07, 0.03, 0.08), (0.62, 0.30, 0.05, 0.03, 0.06),
           (0.40, 0.42, 0.06, 0.08, 0.05)]
# lighter zones: the cheek's ruff, the mane's crest, the brow, the throat
SW_LIGHT = [(0.52, 0.58, 0.05, 0.08, 0.10), (0.25, 0.42, 0.07, 0.10, 0.10), (0.62, 0.38, 0.05, 0.015, 0.08),
            (0.56, 0.74, 0.07, 0.04, 0.08)]
# tufts of fur along the outline: (base run, count, length, width, lean (0 out .. 1 up and back), curl, seed)
SW_TUFTS = [([(0.30, 0.25), (0.25, 0.275), (0.18, 0.33), (0.13, 0.41)], 3, 0.06, 0.04, 0.8, 0.8, 31),
            ([(0.13, 0.41), (0.105, 0.50), (0.12, 0.58)], 3, 0.05, 0.035, 0.45, 0.5, 32),
            ([(0.12, 0.58), (0.165, 0.65), (0.215, 0.72), (0.255, 0.80)], 3, 0.045, 0.035, 0.1, -0.3, 33),
            ([(0.72, 0.755), (0.68, 0.778), (0.645, 0.785), (0.61, 0.80), (0.56, 0.82)], 6, 0.035, 0.022, 0.0, -0.4, 34)]
# the fur's flow: (where, which way, how long the strands are there)
SW_FLOW = [((0.83, 0.55), (-0.95, -0.32), 0.012), ((0.76, 0.47), (-0.9, -0.44), 0.016), ((0.67, 0.35), (-0.85, -0.52), 0.02),
           ((0.50, 0.28), (-0.92, -0.1), 0.024), ((0.37, 0.34), (-0.85, 0.4), 0.03), ((0.33, 0.18), (-0.12, -1.0), 0.022),
           ((0.60, 0.19), (0.12, -1.0), 0.02), ((0.62, 0.50), (-0.92, 0.32), 0.02), ((0.50, 0.53), (-0.6, 0.78), 0.035),
           ((0.56, 0.72), (-0.35, 0.94), 0.045), ((0.68, 0.75), (-0.45, 0.9), 0.04), ((0.69, 0.70), (-0.95, 0.25), 0.02),
           ((0.21, 0.38), (-0.6, 0.8), 0.05), ((0.16, 0.55), (0.15, 1.0), 0.06), ((0.35, 0.80), (0.05, 1.0), 0.07),
           ((0.42, 0.97), (0.0, 1.0), 0.07), ((0.44, 0.45), (-0.7, 0.7), 0.04)]


def fur_flow(x, y):
    """The fur's direction (unit) and strand length at the points: SW_FLOW blended by distance."""
    P = np.array([g[0] for g in SW_FLOW])
    D = np.array([g[1] for g in SW_FLOW], float)
    Ls = np.array([g[2] for g in SW_FLOW])
    D /= np.linalg.norm(D, axis=1, keepdims=True)
    w = np.exp(-((P[:, 0][:, None] - x[None]) ** 2 + (P[:, 1][:, None] - y[None]) ** 2) / (2 * 0.06 ** 2)) + 1e-9
    w /= w.sum(0, keepdims=True)
    dx, dy = (w * D[:, 0][:, None]).sum(0), (w * D[:, 1][:, None]).sum(0)
    n = np.hypot(dx, dy) + 1e-9
    return dx / n, dy / n, (w * Ls[:, None]).sum(0)


def fur_strokes(S, mask, value, rng, sp=0.006, width=3, lmul=1.0, vjit=(0.75, 1.2)):
    """Strands of fur where the mask is on, every `sp` or so, each bent a little along the flow and
    as bright as `value` there."""
    gx, gy = np.meshgrid(np.arange(0, 1, sp), np.arange(0, 1.05, sp))
    sx = (gx + rng.uniform(0, sp, gx.shape)).ravel()
    sy = (gy + rng.uniform(0, sp, gy.shape)).ravel()
    ok = ndimage.map_coordinates(mask, [np.clip(sy, 0, 0.999) * S, sx * S], order=1) > 0.5
    sx, sy = sx[ok], sy[ok]
    o = rng.permutation(len(sx))
    sx, sy = sx[o], sy[o]
    fx, fy, fl = fur_flow(sx, sy)
    val = ndimage.map_coordinates(value, [np.clip(sy, 0, 0.999) * S, sx * S], order=1)
    im = Image.new("L", (S * SS, S * SS), 0)
    d = ImageDraw.Draw(im)
    for i in range(len(sx)):
        L = fl[i] * lmul * rng.uniform(0.6, 1.3)
        bend = rng.normal(0, 0.3)
        x, y, dx, dy = sx[i], sy[i], fx[i], fy[i]
        pts = []
        for _k in range(6):
            pts.append((x * S * SS, y * S * SS))
            a = bend * 0.25
            dx, dy = dx * np.cos(a) - dy * np.sin(a), dx * np.sin(a) + dy * np.cos(a)
            x += dx * L / 5
            y += dy * L / 5
        d.line(pts, fill=int(np.clip(val[i] * rng.uniform(*vjit), 0, 1) * 255), width=width)
    return np.asarray(im.resize((S, S), Image.LANCZOS), float) / 255.0


def spirit_wolf(S=512, seed=5):
    """The spirit wolf's intensity (0..1, S x S): a dark see-through fill with sparse bright strands
    of fur, a thin bright rim all round, bright contour lines (the brow, the muzzle, the cheek, the
    jaw), the lips drawn back from white fangs, one white-hot eye with its glow, wisps of fire off
    the mane rising up and back, the neck dissolving into flame at the bottom."""
    rng = np.random.default_rng(seed)
    yy, xx = np.mgrid[0:S, 0:S] / S
    mouth = fill_shape(S, SW_MOUTH)
    tufts = []
    for run, n, length, wd, lean, curl, sd in SW_TUFTS:
        tufts += tongues_along(run, n, length, wd, lean, curl, sd, inset=0.015, jitter=0.3)
    sil = np.maximum(fill_shape(S, SW_OUTLINE, 12), ndimage.gaussian_filter(draw_mask(S, tufts), 1.6))
    sil = np.clip(sil - mouth, 0, 1)
    din = ndimage.distance_transform_edt(sil > 0.5) / S
    val = 0.28 + 0.07 * smoothstep(0.8, 0.2, yy)                   # the fill: lighter up top
    for x0, y0, rx, ry, a in SW_DARK:
        val = val - a * np.exp(-(((xx - x0) / rx) ** 2 + ((yy - y0) / ry) ** 2))
    for x0, y0, rx, ry, a in SW_LIGHT:
        val = val + a * np.exp(-(((xx - x0) / rx) ** 2 + ((yy - y0) / ry) ** 2))
    out = sil * val
    strand_mask = (sil > 0.5) * (din > 0.01) * (1 - 0.7 * smoothstep(0.66, 0.74, xx))
    out = np.maximum(out, fur_strokes(S, strand_mask, np.clip(val * 2.4, 0, 1), rng, sp=0.012, width=2, lmul=1.3,
                                      vjit=(0.6, 1.3)) * 0.9)
    for shape in SW_EARS_IN:                                       # the ears' insides: darker, fine fur
        m = ndimage.gaussian_filter(fill_shape(S, shape, 8), 1.5)
        out = out * (1 - 0.55 * m)
        out = np.maximum(out, fur_strokes(S, m, np.full((S, S), 0.6), rng, sp=0.012, width=2, lmul=1.2) * m)
    out = np.maximum(out, (np.exp(-din / 0.006) * 0.95 + np.exp(-din / 0.028) * 0.3) * sil)   # the rim
    lines = [([(0.53, 0.392), (0.57, 0.377), (0.62, 0.382), (0.665, 0.405), (0.70, 0.43), (0.73, 0.455)], 0.008, 0.85),  # brow
             ([(0.76, 0.47), (0.79, 0.505), (0.82, 0.535)], 0.006, 0.6),                                              # muzzle
             ([(0.648, 0.455), (0.625, 0.49), (0.60, 0.52), (0.58, 0.55), (0.567, 0.575)], 0.005, 0.5),                 # cheek
             ([(0.50, 0.45), (0.48, 0.52), (0.49, 0.60), (0.52, 0.68), (0.56, 0.74)], 0.005, 0.45),                    # ruff
             ([(0.575, 0.64), (0.595, 0.70), (0.625, 0.745), (0.66, 0.77), (0.70, 0.768)], 0.006, 0.7),                 # jaw
             ([(0.31, 0.10), (0.305, 0.18), (0.31, 0.24)], 0.005, 0.55),
             ([(0.597, 0.13), (0.585, 0.19), (0.58, 0.24)], 0.005, 0.5)]
    for pts, w, v in lines:
        out = np.maximum(out, ndimage.gaussian_filter(stroke(S, pts, w), 0.7) * v)
    for i in range(3):                                             # the snarl's wrinkles on the muzzle
        pts = [(0.735 + 0.022 * i, 0.49 + 0.018 * i), (0.74 + 0.022 * i, 0.51 + 0.018 * i), (0.75 + 0.022 * i, 0.528 + 0.018 * i)]
        out = np.maximum(out, ndimage.gaussian_filter(stroke(S, pts, 0.005, 6), 0.6) * 0.5)
    out = np.where(mouth > 0.5, 0.1 + 0.05 * smoothstep(0.62, 0.68, yy), out)     # inside the mouth: dark
    lip = (stroke(S, [SW_MC, (0.62, 0.599), (0.67, 0.622), (0.72, 0.643), (0.77, 0.658), (0.785, 0.654)], 0.007)
           + stroke(S, [SW_MC, (0.60, 0.62), (0.65, 0.662), (0.70, 0.692), (0.735, 0.704), SW_JT], 0.007)
           + stroke(S, [(0.785, 0.654), (0.81, 0.648), (0.832, 0.625), (0.84, 0.603)], 0.007))
    out = np.maximum(out, np.clip(lip, 0, 1) * 0.9)
    teeth = [[(0.765, 0.655), (0.788, 0.652), SW_CAN],                                       # the upper canine
             [(0.62, 0.598), (0.632, 0.603), (0.627, 0.618)], [(0.655, 0.613), (0.668, 0.619), (0.661, 0.636)],
             [(0.69, 0.628), (0.703, 0.633), (0.697, 0.652)], [(0.725, 0.642), (0.738, 0.646), (0.733, 0.664)],
             [(0.728, 0.705), (0.746, 0.71), (0.738, 0.678)], [(0.69, 0.69), (0.703, 0.695), (0.696, 0.672)],  # lower
             [(0.65, 0.662), (0.662, 0.668), (0.656, 0.65)]]
    out = np.maximum(out, draw_mask(S, teeth) * 0.95)
    nose = fill_shape(S, SW_NOSE, 8)
    nd = ndimage.distance_transform_edt(nose > 0.5) / S
    out = (out * (1 - 0.6 * nose) + nose * np.exp(-nd / 0.004) * 0.85
           + 0.6 * np.exp(-(((xx - 0.835) / 0.012) ** 2 + ((yy - 0.558) / 0.005) ** 2)))
    eye = fill_shape(S, SW_EYE, 8)                                 # white-hot, with its glow
    out = np.maximum(out, eye)
    out = out + ndimage.gaussian_filter(eye, S / 90) * 1.0 + ndimage.gaussian_filter(eye, S / 26) * 0.35
    # wisps of fire off the mane, rising up and back
    wisps = (tongues_along([(0.45, 0.25), (0.36, 0.245), (0.27, 0.265), (0.19, 0.31), (0.14, 0.38), (0.11, 0.47)],
                           7, 0.12, 0.02, 0.9, 1.0, 21, inset=0.0)
             + tongues_along([(0.12, 0.57), (0.17, 0.66), (0.22, 0.74), (0.27, 0.85)], 5, 0.08, 0.02, 0.55, 0.7, 22, inset=0.0))
    im = Image.new("L", (S * SS, S * SS), 0)
    d = ImageDraw.Draw(im)
    for poly in wisps:                                             # each one fading to its tip
        n = len(poly) // 2
        for i in range(n - 1):
            q = [poly[i], poly[i + 1], poly[len(poly) - 2 - i], poly[len(poly) - 1 - i]]
            d.polygon([(float(a) * S * SS, float(b) * S * SS) for a, b in q], fill=int(255 * (1 - i / (n - 1)) ** 1.1))
    fl = np.asarray(im.resize((S, S), Image.LANCZOS), float) / 255.0
    out = np.maximum(out, ndimage.gaussian_filter(warp(fl, 0.012, 41, 8), 1.2) * (1 - 0.9 * sil) * 0.6)
    # the neck dissolves into tongues of flame (they meet the body's fire at the shoulder)
    tong = stretched_noise(S, S, S / 18, S / 5, 17)
    fade = np.clip((1.02 - yy) / 0.3, 0, 1)
    out = out * np.where(yy > 0.72, np.clip(fade * (0.55 + 0.9 * tong), 0, 1), 1.0)
    out = out + ndimage.gaussian_filter(out, S / 40) * 0.3        # a soft glow round it all
    box = np.minimum.reduce([xx, 1 - xx, yy, 1 - yy])
    return np.clip(out * np.clip(box / 0.03, 0, 1), 0, 1)


# The body's fire: one quad behind the hero facing the camera (scripts/lobby_aura.gd AuraFlames:
# FIRE_QUAD metres wide and tall, its bottom FIRE_Y0 from his soles), FIRE_W x FIRE_H texels.
FIRE_W, FIRE_H = 256, 512
FIRE_QUAD = (1.5, 2.3)
FIRE_Y0 = -0.04
# STAND TALL's silhouette as the lobby's camera sees it (NIGHT ALPHA on the podium, the solo view,
# through the loop's breathing and weight shift), baked from the model by tests/aura_silhouette.gd:
# SIL_SS times FIRE_W x FIRE_H, white inside. The outline stands GROW_M outside it (the bright edge
# just off his body on screen); the gaps under his arms narrower than twice CLOSE_M are filled.
SIL_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "aura_stance.png")
SIL_SS = 4
GROW_M = 0.01
CLOSE_M = 0.04
FILL = 0.65                  # the outline layer inside the silhouette (behind him, seen in its gaps)
# where the tongues of flame root, on the viewer's left (mirrored to the right with other seeds):
# [points low to high], count, length, width, lean (0 straight up .. 1 sideways), sway, seed, and
# the share of the count on the wolf's side (the viewer's right: its neck's fire takes the place
# of the shoulder's and the head's tongues there). They hug him: short, nearly upright.
FIRE_RUNS = [
    ([(-0.38, 0.78), (-0.38, 0.95), (-0.36, 1.10), (-0.33, 1.25), (-0.31, 1.40), (-0.28, 1.50)], 9, 0.34, 0.095, 0.28, 0.7, 1, 1.0),  # arm
    ([(-0.26, 1.50), (-0.18, 1.54), (-0.10, 1.57)], 4, 0.36, 0.075, 0.15, 0.5, 2, 0.5),                          # shoulder
    ([(-0.27, 0.10), (-0.265, 0.30), (-0.255, 0.50), (-0.24, 0.70), (-0.225, 0.88)], 8, 0.28, 0.08, 0.3, 0.8, 3, 1.0),  # leg
    ([(-0.05, 0.12), (-0.055, 0.35), (-0.04, 0.60), (-0.025, 0.80)], 4, 0.2, 0.045, 0.1, 0.6, 4, 1.0),           # inner leg
    ([(-0.13, 1.64), (-0.12, 1.74), (-0.07, 1.82)], 3, 0.22, 0.055, 0.15, 0.4, 5, 0.0),                          # by the head
]
# thin wisps round the legs and arms, a little off the outline: [root, length, lean, sway, seed]
FIRE_WISPS = [((-0.30, 0.20), 0.38, 0.18, 1.0, 11), ((-0.31, 0.55), 0.34, 0.2, -0.9, 12), ((-0.42, 0.95), 0.36, 0.18, 1.1, 13),
              ((-0.40, 1.30), 0.32, 0.12, -1.0, 14), ((-0.09, 0.30), 0.3, 0.05, 0.9, 15)]


def fire_px(x, y, k=1):
    """Metres in the body's quad to texels (k times the size)."""
    return ((x + FIRE_QUAD[0] / 2) / FIRE_QUAD[0] * FIRE_W * k, (FIRE_Y0 + FIRE_QUAD[1] - y) / FIRE_QUAD[1] * FIRE_H * k)


def stance_mask():
    """STAND TALL's silhouette (SIL_SS x FIRE_W x FIRE_H, True inside), as tests/aura_silhouette.gd
    baked it."""
    a = np.asarray(Image.open(SIL_PATH).convert("L"))
    if a.shape != (FIRE_H * SIL_SS, FIRE_W * SIL_SS):
        sys.exit("%s is %s, not %s: bake it again (tests/aura_silhouette.gd)"
                 % (SIL_PATH, a.shape, (FIRE_H * SIL_SS, FIRE_W * SIL_SS)))
    return a > 127


def shrink(a, k):
    """The picture k times smaller, each texel the mean of the k x k it covers (anti-aliased)."""
    h, w = a.shape
    return a.reshape(h // k, k, w // k, k).mean(axis=(1, 3))


def stance_silhouette():
    """STAND TALL from the lobby's camera (FIRE_W x FIRE_H, the share of each texel inside)."""
    return shrink(stance_mask().astype(float), SIL_SS)


def stance_outline():
    """The outline layer and the silhouette it hugs (FIRE_W x FIRE_H): STAND TALL's silhouette grown
    GROW_M, the narrow gaps under his arms closed (not the one between his legs: |x| > 0.12 m), filled
    with FILL; outside it a thin bright glow peaking at its edge and a softer one round it. Computed
    SIL_SS times finer and averaged down: the edge is smooth to a quarter of a texel."""
    k = SIL_SS
    metres = (FIRE_QUAD[1] / (FIRE_H * k), FIRE_QUAD[0] / (FIRE_W * k))
    grown = ndimage.distance_transform_edt(~stance_mask(), sampling=metres) <= GROW_M
    wide = ndimage.distance_transform_edt(~grown, sampling=metres) <= CLOSE_M
    closed = ndimage.distance_transform_edt(wide, sampling=metres) > CLOSE_M       # dilated, eroded back
    xm = ((np.arange(FIRE_W * k) + 0.5) / (FIRE_W * k) * FIRE_QUAD[0] - FIRE_QUAD[0] / 2)[None, :]
    solid = grown | (closed & (np.abs(xm) > 0.12))
    out_d = ndimage.distance_transform_edt(~solid, sampling=metres)
    near = np.exp(-out_d / 0.035) * 0.66 + np.exp(-out_d / 0.07) * 0.2
    return shrink(np.where(solid, FILL, near), k), shrink(solid.astype(float), k)


def flame_tongue(root, direction, length, width, sway, t_n=18):
    """One tongue of flame (metres): its centre line swaying in an S as it rises, its half widths
    tapering to the tip, and the side direction."""
    d = np.asarray(direction, float)
    d /= np.linalg.norm(d)
    perp = np.array([-d[1], d[0]])
    t = np.linspace(0, 1, t_n)
    centre = np.asarray(root, float)[None] + d[None] * (length * t)[:, None] \
        + perp[None] * (sway * 0.25 * length * np.sin(t * np.pi * 1.5))[:, None]
    half = (width / 2) * (1 - t) ** 0.8 * (0.6 + 0.4 * np.sin(np.clip(t * 3, 0, 1) * np.pi / 2))
    return centre, half, perp


def fire_tongues():
    """All the tongues and wisps, both sides."""
    out = []
    for side, off in ((-1, 0), (1, 50)):
        for pts, n, length, width, lean, sway, seed, wolf_share in FIRE_RUNS:
            rng = np.random.default_rng(seed + off)
            c = catmull([(x * -side, y) for x, y in pts], 16)        # FIRE_RUNS are the left side's
            seg = np.diff(c, axis=0)
            L = np.r_[0, np.cumsum(np.hypot(seg[:, 0], seg[:, 1]))]
            if side > 0:
                n = int(round(n * wolf_share))
            for i in range(n):
                s = (i + 0.5 + rng.uniform(-0.35, 0.35)) / n * L[-1]
                root = (np.interp(s, L, c[:, 0]), np.interp(s, L, c[:, 1]))
                a = np.radians(lean * 50) * rng.uniform(0.7, 1.3)
                out.append(flame_tongue(root, (side * np.sin(a), np.cos(a)), length * rng.uniform(0.6, 1.35),
                                        width * rng.uniform(0.7, 1.3), sway * rng.uniform(-1, 1)))
        for (x, y), length, lean, sway, seed in FIRE_WISPS:
            rng = np.random.default_rng(seed + off)
            a = np.radians(lean * 50)
            out.append(flame_tongue((x * -side, y), (side * np.sin(a), np.cos(a)),
                                    length * rng.uniform(0.85, 1.15), 0.022, sway))
    return out


def body_fire():
    """The fire round the hero (FIRE_W x FIRE_H; the bottom row at his soles + FIRE_Y0), two layers
    (0..1): the flames, tongues rooted along his sides (brighter at their edges, fading to their tips)
    and thin wisps, a faint haze, a glow at his feet; and the outline (stance_outline): a glow
    hugging his silhouette, brightest just off it and soft (a few centimetres between the drawing and
    his body on screen show no seam), the silhouette itself filled with the gaps under his arms
    closed (the fire seen between his arms and body). The lobby draws the brighter of the two."""
    k = 3
    yy, xx = np.mgrid[0:FIRE_H, 0:FIRE_W]
    xm = (xx + 0.5) / FIRE_W * FIRE_QUAD[0] - FIRE_QUAD[0] / 2
    ym = FIRE_Y0 + FIRE_QUAD[1] - (yy + 0.5) / FIRE_H * FIRE_QUAD[1]
    metres = (FIRE_QUAD[1] / FIRE_H, FIRE_QUAD[0] / FIRE_W)
    line, solid = stance_outline()
    tongues = np.zeros((FIRE_H, FIRE_W))
    for centre, half, perp in fire_tongues():
        im = Image.new("L", (FIRE_W * k, FIRE_H * k), 0)
        d = ImageDraw.Draw(im)
        m = len(centre)
        for i in range(m - 1):
            a0, b0 = centre[i] + perp * half[i], centre[i] - perp * half[i]
            a1, b1 = centre[i + 1] + perp * half[i + 1], centre[i + 1] - perp * half[i + 1]
            d.polygon([fire_px(*a0, k), fire_px(*a1, k), fire_px(*b1, k), fire_px(*b0, k)], fill=255)
        mask = np.asarray(im.resize((FIRE_W, FIRE_H), Image.LANCZOS), float) / 255.0
        if mask.max() <= 0:
            continue
        # along the tongue: 1 at the root, 0 at the tip (the nearest centre point)
        ys, xs = np.nonzero(mask > 0.02)
        px_c = np.array([fire_px(*p) for p in centre])
        dist = (xs[:, None] - px_c[None, :, 0]) ** 2 + (ys[:, None] - px_c[None, :, 1]) ** 2
        along = np.argmin(dist, axis=1) / (m - 1)
        fade = np.zeros_like(mask)
        fade[ys, xs] = (1 - along) ** 0.7
        din = ndimage.distance_transform_edt(mask > 0.5, sampling=metres)
        tongues = np.maximum(tongues, mask * fade * (0.55 + 0.45 * np.exp(-din / 0.012)))
    tongues = ndimage.gaussian_filter(warp_rect(tongues, 0.012, 41, 7), 1.0)
    haze = ndimage.gaussian_filter(solid, (0.13 / metres[0], 0.13 / metres[1])) * 0.12
    feet = np.exp(-np.maximum(ym, 0) / 0.04) * np.exp(-(xm / 0.42) ** 2) * 0.8
    flames = np.maximum.reduce([tongues, haze, feet])
    box = np.clip(np.minimum.reduce([xx / FIRE_W, 1 - xx / FIRE_W, yy / FIRE_H, 1 - yy / FIRE_H]) / 0.04, 0, 1)
    out = []
    for layer in (flames, line):
        layer = layer + ndimage.gaussian_filter(layer, 6) * 0.2
        out.append(np.clip(layer * box, 0, 1))
    return out


def warp_rect(a, amount, seed, scale):
    """warp() for a picture of any shape: displaced by smooth noise, `amount` of its size."""
    h, w = a.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(float)
    ox = (stretched_noise(h, w, w / scale, h / scale, seed) - 0.5) * 2 * amount * w
    oy = (stretched_noise(h, w, w / scale, h / scale, seed + 1) - 0.5) * 2 * amount * h
    return ndimage.map_coordinates(a, [yy + oy, xx + ox], order=1, mode="constant")


def flame_tint(i):
    """The shader's colours (scripts/lobby_aura.gd): deep blue, neon blue, a white-hot core."""
    deep, mid, core = np.array([0.02, 0.16, 0.7]), np.array([0.08, 0.45, 1.0]), np.array([0.8, 0.96, 1.0])
    a = np.clip((i - 0.12) / 0.45, 0, 1)[..., None]
    b = np.clip((i - 0.7) / 0.3, 0, 1)[..., None]
    return (deep * (1 - a) + mid * a) * (1 - b) + core * b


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
    if mode == "RGB" and arr.ndim == 2:
        arr = arr[..., None]
    if mode == "RGB" and arr.shape[-1] < 3:
        arr = np.concatenate([arr, np.zeros(arr.shape[:2] + (3 - arr.shape[-1],))], -1)
    Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8), mode).save(path, optimize=True)
    if os.path.normpath(OUT) == os.path.join(ROOT, "assets", "textures"):
        write_import(path)
    print("wrote", path, os.path.getsize(path), "bytes")


def preview(wolf, fire, path):
    """The two masks coloured as the shader does, where the lobby puts them round the hero (a dark
    STAND TALL), on the lobby's dusk: what scripts/lobby_aura.gd draws, without the flicker."""
    ppm = 250.0                                                    # pixels a metre
    W, H = int(FIRE_QUAD[0] * ppm), int(FIRE_QUAD[1] * ppm)
    v = np.linspace(0, 1, H)[:, None, None]
    bg = np.array([0.16, 0.05, 0.32]) * (1 - v) + np.array([0.75, 0.32, 0.30]) * v + np.zeros((H, W, 3))

    def put(mask, size, centre, shade, strength):
        w, h = int(size[0] * ppm), int(size[1] * ppm)
        m = np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).resize((w, h), Image.LANCZOS), float) / 255
        x0 = int((centre[0] + FIRE_QUAD[0] / 2) * ppm - w / 2)
        y0 = int((FIRE_Y0 + FIRE_QUAD[1] - centre[1]) * ppm - h / 2)
        ys, xs = slice(max(y0, 0), min(y0 + h, H)), slice(max(x0, 0), min(x0 + w, W))
        mm = m[ys.start - y0:ys.stop - y0, xs.start - x0:xs.stop - x0]
        a = np.clip(mm * shade, 0, 0.8)[..., None]
        bg[ys, xs] = bg[ys, xs] * (1 - a) + flame_tint(mm) * mm[..., None] * strength
    put(fire, FIRE_QUAD, (0.0, FIRE_Y0 + FIRE_QUAD[1] / 2), 0.5, 1.3)
    put(wolf, (0.7, 0.7), (0.28, 1.565), 0.75, 1.8)
    sil = np.asarray(Image.fromarray((stance_silhouette() * 255).astype(np.uint8)).resize((W, H), Image.LANCZOS), float) / 255
    bg = bg * (1 - sil[..., None]) + np.array([0.04, 0.04, 0.05]) * sil[..., None]
    Image.fromarray((np.clip(bg, 0, 1) * 255).astype(np.uint8)).save(path)
    print("preview", path)


def main():
    os.makedirs(OUT, exist_ok=True)
    wolf = spirit_wolf()
    flames, line = body_fire()
    save("aura_wolf.png", wolf, "L")
    save("aura_flames.png", np.stack([flames, line], -1), "RGB")      # R the flames, G the outline
    save("aura_noise.png", noise_rgb(), "RGB")
    if PREVIEW:
        preview(wolf, np.maximum(flames, line), PREVIEW)


if __name__ == "__main__":
    main()
