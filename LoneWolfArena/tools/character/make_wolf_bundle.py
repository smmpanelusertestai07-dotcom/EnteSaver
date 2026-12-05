"""The legendary outfit NIGHT ALPHA (bundle id "wolf"): the textures of its pieces, painted here in UV
space. Its own meshes come from the character pipeline (tools/character/char_config.py, stage B:
the casual suit cut to its jacket and tee, a hood lying behind the neck, cargo pants tapered into
joggers, sneakers grown into high-tops); it also wears the NEON STRIKER mask and the SHADOW OPS
gloves (char_config.SHARED_PARTS), with textures of its own.

How: every mesh is baked into a UV-space G-buffer (for each texel the triangle's rest-pose position
and normal, its UV island, its bone weights; padded past the islands' borders so mipmaps never bleed
black). The garment's open edges (the jacket's front edges and hem, the cuffs, the collar, the tee's
hem, the trousers' ankles) are found as the boundary loops of the mesh welded by position, and
every texel knows its 3D distance to them (the hood's rim: its top edge all round the neck);
the motifs are drawn by 3D position, so they run on
across UV seams and islands without a break: the chest wolf (the game's own wolf mark from
tools/media/make_icon.py drawn as neon line art) is a crest on the left chest, whole on the one
piece of the jacket that faces the front there (fit_crest: the open fronts leave only ~4 cm of the
tee between them and lie in front of it, so a picture across fronts and tee broke at their edges);
the back wolf is drawn the right way round for a viewer behind; nothing is mirrored or stretched. The fabric keeps the source textures' fine
grain (MakeHuman CC0), re-graded to black.

Writes into assets/character/ (with Godot .import settings like the other outfits' textures:
lossless, mipmaps):
  character_wolf_Jacket.jpg      1024  jacket and tee (albedo)
  character_wolf_Jacket_glow.png 1024  their glow (emission mask, the neon blue: grey = strength)
  character_wolf_Hood.jpg         512  the hood lying behind the neck, its rim piped
  character_wolf_Hood_glow.png    512
  character_wolf_Joggers.jpg     1024  cargo joggers: straps, buckles, a chain, ribbed cuffs
  character_wolf_Joggers_glow.png 1024
  character_wolf_Mask.jpg         256  the face mask with the wolf muzzle line art
  character_wolf_Mask_glow.png    256
  character_wolf_Gloves.png       512  fingerless gloves (alpha cuts the fingers free)
  character_wolf_Gloves_glow.png  512  the wrist bands
  character_wolf_Shoes.jpg        512  black and white high-tops, blue soles
  character_wolf_Shoes_glow.png   512
and adds (or replaces) the "wolf" bundle in assets/character/manifest.json: its meshes, the body
parts it hides, and "skins": the textures that replace each mesh's own while it is worn (read by
scripts/character_model.gd). The lobby's aura art (the flame wolf head) is made by
tools/media/make_aura.py.

usage: python3 tools/character/make_wolf_bundle.py [--out DIR] [--preview DIR]
  --out DIR      write the textures there instead of assets/character (the manifest is left alone)
  --preview DIR  also write UV-layout previews (islands, edges, regions) for checking
Needs numpy, Pillow and scipy (as tools/media/make_icon.py). Deterministic."""
from __future__ import annotations

import io
import json
import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(ROOT, "tools", "media"))
from gltf_read import Glb  # noqa: E402
import make_icon as WOLF  # noqa: E402  (the game's wolf mark: P, OUTLINE_R, FACETS, EYE, NOSE, ...)

ARGS = sys.argv[1:]


def arg(name, default=None):
    return ARGS[ARGS.index(name) + 1] if name in ARGS else default


CHAR = os.path.join(ROOT, "assets", "character")
OUT = arg("--out", CHAR)
PREVIEW = arg("--preview")
GLB = os.path.join(CHAR, "character.glb")
BUNDLE = "wolf"
NAME = "NIGHT ALPHA"

# The bundle: the meshes it wears (its own and two of other bundles'), the body parts it hides.
JACKET, HOOD, JOGGERS, SHOES = "Outfit_wolf_Jacket", "Outfit_wolf_Hood", "Outfit_wolf_Joggers", "Outfit_wolf_Shoes"
MASK, GLOVES = "Outfit_neon_Mask", "Outfit_shadow_Gloves"
# The jacket covers the arms, the joggers the legs, the high-tops the feet; the gloves are
# fingerless, so the hands stay.
HIDE = ["Body_ArmsUpper", "Body_ArmsLower", "Body_LegsUpper", "Body_LegsLower", "Body_Feet"]
# Where the pieces come from (MakeHuman community asset packs, all CC0), for the manifest's note.
SOURCES = ("male_casualsuit05 and shoes05 (MakeHuman system assets), donitz_monk_robe_hood_off (by Donitz, "
           "pack suits02), cortu_cargo_pants (by Cortu, pack pants01), joepal_medical_mouth_protection (by Joel "
           "Palmius, pack masks01), toigo_gloves_short (by MargaretToigo, pack gloves01): all CC0 1.0, "
           "static.makehumancommunity.org/assets/assetpacks")

# Colours (sRGB 0..1). The blacks are lifted off pure black so the outfit still reads in a dim
# match; the neon is the game's cyan pushed to blue.
JACKET_BLACK = np.array([0.085, 0.088, 0.098])
TEE_BLACK = np.array([0.072, 0.074, 0.082])
JOGGER_BLACK = np.array([0.105, 0.108, 0.118])
RIB_BLACK = np.array([0.060, 0.062, 0.070])
WHITE = np.array([0.90, 0.91, 0.92])
SILVER = np.array([0.66, 0.68, 0.72])
NEON = np.array([0.20, 0.72, 1.00])        # the glow's colour in the albedo (the emission adds light)
NEON_CORE = np.array([0.78, 0.95, 1.00])   # the hot centre of a lit line
GUNMETAL = np.array([0.30, 0.32, 0.36])
EMBLEM_FILL = np.array([0.025, 0.06, 0.13])   # the wolves' dark navy ground

AX_X, AX_Y, AX_Z = np.eye(3)
# The chest wolf: a crest on the hero's left chest (fit_crest), in the box of the biggest square of
# CREST_ZONE (x0, x1, y0, y1: rest pose, m, seen from the front) where one piece of the jacket is the
# front-most surface and faces the front (|normal z| > CREST_FACING), CREST_INSET inside it, CREST_MAX
# at most (the mark fills 91 % of its box); the clear margin the zip, stitches and wear keep from it.
CREST_ZONE = (0.03, 0.24, 1.15, 1.47)
CREST_FACING = 0.8
CREST_INSET = 0.004
CREST_MAX = 0.09
CHEST_CLEAR = 0.008
# The joggers (rest pose heights, m): the cargo pockets' centre, the left thigh's band, the
# hanging straps' angle round the thigh from the front (rad), their buckle and their end.
POCKET_Y = 0.70
BAND_Y = 0.845
STRAP_ANGLE = 0.55
STRAP_BUCKLE = 0.80
STRAP_END = 0.60
# the second strap, down the outside of the thigh over the cargo pocket (angle, buckle, end)
STRAP2_ANGLE = 1.95
STRAP2_BUCKLE = 0.86
STRAP2_END = 0.66
# The chain across the front of the thigh, where the lobby's camera sees it: hung from the front
# strap's buckle (its inner side) to a ring high on the inner front, sagging CHAIN_SAG below the
# line between them; (angle round the thigh, height) of its ends. Filled links CHAIN_PITCH apart,
# face-on ovals (CHAIN_LINK long, CHAIN_WIDTH wide) between links seen edge-on.
CHAIN_A = (STRAP_ANGLE - 0.2, STRAP_BUCKLE)
CHAIN_B = (-0.5, 0.875)
CHAIN_SAG = 0.13
CHAIN_PITCH = 0.022
CHAIN_LINK = 0.03
CHAIN_WIDTH = 0.019


# ---------------------------------------------------------------- UV bake

class Bake:
    """A mesh's UV-space G-buffer at size x size: per texel cov (covered by a triangle), tri, isl
    (UV island), pos and nrm (rest pose, glTF axes), w (barycentric) and the mesh arrays."""

    def __init__(self, glb, mesh_name, size, pad=8):
        m = glb.mesh(mesh_name)
        self.name = mesh_name
        self.size = size
        self.P = m["POSITION"].astype(np.float64)
        self.N = m["NORMAL"].astype(np.float64)
        self.UV = m["TEXCOORD_0"].astype(np.float64)
        self.J = m["JOINTS_0"].astype(np.int64)
        self.W = m["WEIGHTS_0"].astype(np.float64)
        self.F = m["indices"]
        self.bones = glb.bone_names()
        self._islands()
        self._raster()
        self._pad(pad)

    def _islands(self):
        parent = np.arange(len(self.P))

        def find(x):
            while parent[x] != x:
                parent[x] = parent[parent[x]]
                x = parent[x]
            return x
        for a, b, c in self.F:
            ra = find(a)
            parent[find(b)] = ra
            parent[find(c)] = ra
        roots = np.array([find(i) for i in range(len(self.P))])
        _, self.vert_isl = np.unique(roots, return_inverse=True)
        self.tri_isl = self.vert_isl[self.F[:, 0]]

    def _raster(self):
        s = self.size
        self.tri = np.full((s, s), -1, np.int64)
        self.w = np.zeros((s, s, 3))
        uv = self.UV * s
        for t, (a, b, c) in enumerate(self.F):
            pa, pb, pc = uv[a], uv[b], uv[c]
            x0 = max(int(math.floor(min(pa[0], pb[0], pc[0]) - 0.5)), 0)
            x1 = min(int(math.ceil(max(pa[0], pb[0], pc[0]) + 0.5)), s - 1)
            y0 = max(int(math.floor(min(pa[1], pb[1], pc[1]) - 0.5)), 0)
            y1 = min(int(math.ceil(max(pa[1], pb[1], pc[1]) + 0.5)), s - 1)
            if x1 < x0 or y1 < y0:
                continue
            xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            d = (pb[1] - pc[1]) * (pa[0] - pc[0]) + (pc[0] - pb[0]) * (pa[1] - pc[1])
            if abs(d) < 1e-12:
                continue
            w0 = ((pb[1] - pc[1]) * (xs - pc[0]) + (pc[0] - pb[0]) * (ys - pc[1])) / d
            w1 = ((pc[1] - pa[1]) * (xs - pc[0]) + (pa[0] - pc[0]) * (ys - pc[1])) / d
            w2 = 1.0 - w0 - w1
            eps = -1e-6
            inside = (w0 >= eps) & (w1 >= eps) & (w2 >= eps)
            if not inside.any():
                continue
            yy, xx = np.nonzero(inside)
            self.tri[y0 + yy, x0 + xx] = t
            self.w[y0 + yy, x0 + xx] = np.stack([w0[inside], w1[inside], w2[inside]], -1)
        self.cov = self.tri >= 0
        self._attrs()

    def _attrs(self):
        t = np.where(self.cov, self.tri, 0)
        f = self.F[t]                                  # (s, s, 3) vertex ids
        w = self.w[..., :, None]
        self.pos = (self.P[f] * w).sum(-2)
        n = (self.N[f] * w).sum(-2)
        self.nrm = n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-9)
        self.isl = np.where(self.cov, self.tri_isl[t], -1)

    def _pad(self, pad):
        """Texels outside the islands take their nearest covered texel's triangle (pad px)."""
        if pad <= 0:
            return
        dist, (iy, ix) = ndimage.distance_transform_edt(~self.cov, return_indices=True)
        grow = (~self.cov) & (dist <= pad)
        self.tri[grow] = self.tri[iy[grow], ix[grow]]
        self.w[grow] = self.w[iy[grow], ix[grow]]
        self.inside = self.cov.copy()            # the real islands (stitches, alpha)
        self.cov = self.tri >= 0
        self._attrs()

    def vertex_scalar(self, values):
        """A per-vertex scalar interpolated to the texels."""
        t = np.where(self.cov, self.tri, 0)
        return (values[self.F[t]] * self.w).sum(-1)

    def bone_weight(self, pred):
        """Per texel: the summed skin weight of the bones whose name passes pred."""
        sel = np.array([bool(pred(b)) for b in self.bones])
        vw = (self.W * sel[self.J]).sum(-1)
        return self.vertex_scalar(vw)

    def island_mask(self, ids):
        return np.isin(self.isl, list(ids)) & self.cov

    def edge_distance(self, segments):
        """3D distance (m) from every covered texel to the nearest of `segments` (k, 2, 3)."""
        out = np.full((self.size, self.size), np.inf)
        if len(segments) == 0:
            return out
        idx = np.nonzero(self.cov)
        p = self.pos[idx]
        a = segments[:, 0][None]
        ab = (segments[:, 1] - segments[:, 0])[None]
        best = np.full(len(p), np.inf)
        for s0 in range(0, len(p), 20000):
            q = p[s0:s0 + 20000, None, :]
            t = np.clip(((q - a) * ab).sum(-1) / np.maximum((ab * ab).sum(-1), 1e-12), 0.0, 1.0)
            d = np.linalg.norm(q - (a + ab * t[..., None]), axis=-1)
            best[s0:s0 + 20000] = d.min(1)
        out[idx] = best
        return out


def _open_edges(bake):
    """The open edges of the mesh welded by position: (welded vertex ids, {(wa, wb): (u, v, tri)})."""
    key = np.round(bake.P / 2e-4).astype(np.int64)
    _, wid = np.unique(key, axis=0, return_inverse=True)
    wid = wid.ravel()
    seen = {}
    for t, (a, b, c) in enumerate(bake.F):
        for u, v in ((a, b), (b, c), (c, a)):
            k = (min(wid[u], wid[v]), max(wid[u], wid[v]))
            seen[k] = None if k in seen else (u, v, t)
    return wid, {k: e for k, e in seen.items() if e is not None}


def boundary_segments(bake):
    """The open edges of a mesh welded by position: [(p0, p1, island)] per boundary edge."""
    _, edges = _open_edges(bake)
    return [(bake.P[u], bake.P[v], int(bake.tri_isl[t])) for u, v, t in edges.values()]


def boundary_loops(bake, islands):
    """The open edges of the given islands chained in order: a list of (n, 3) point arrays."""
    wid, edges = _open_edges(bake)
    adj, pos = {}, {}
    for (ka, kb), (u, v, t) in edges.items():
        if bake.tri_isl[t] not in islands:
            continue
        adj.setdefault(ka, []).append(kb)
        adj.setdefault(kb, []).append(ka)
        pos[wid[u]] = bake.P[u]
        pos[wid[v]] = bake.P[v]
    loops, done = [], set()
    for s in adj:
        if s in done:
            continue
        loop, prev, cur = [s], None, s
        done.add(s)
        while True:
            nxt = [n for n in adj[cur] if n != prev and n not in done]
            if not nxt:
                break
            prev, cur = cur, nxt[0]
            loop.append(cur)
            done.add(cur)
        loops.append(np.array([pos[i] for i in loop]))
    return loops


def opening_edge(loop, neck):
    """A collar's loop split at its two lowest points (the lapels' tips): the half nearer the neck
    (the opening: the hood's edge, not the edge lying on the shoulders), as segments (k, 2, 3)."""
    y = loop[:, 1]
    i0 = int(np.argmin(y))
    other = np.nonzero(np.sign(loop[:, 0]) != np.sign(loop[i0, 0]))[0]
    i1 = int(other[np.argmin(y[other])])
    a, b = sorted((i0, i1))
    halves = [loop[a:b + 1], np.concatenate([loop[b:], loop[:a + 1]])]
    r = [np.hypot(h[:, 0] - neck[0], h[:, 2] - neck[2]).mean() for h in halves]
    inner = halves[int(np.argmin(r))]
    return np.stack([inner[:-1], inner[1:]], 1)


def fit_crest(bake, cand, grid=0.004):
    """The crest's place: the biggest square of CREST_ZONE (seen from the front, x right, y up) where
    one island of `cand` is the front-most surface everywhere and faces the front. Returns (centre
    (3,), side m, island). The front-most texel of each grid cell wins (sorted by depth)."""
    x0, x1, y0, y1 = CREST_ZONE
    nx, ny = int(round((x1 - x0) / grid)), int(round((y1 - y0) / grid))
    m = bake.inside & (bake.pos[..., 2] > 0.0)
    p, isl, nz = bake.pos[m], bake.isl[m], np.abs(bake.nrm[m][:, 2])
    ix = np.floor((p[:, 0] - x0) / grid).astype(np.int64)
    iy = np.floor((y1 - p[:, 1]) / grid).astype(np.int64)
    sel = (ix >= 0) & (ix < nx) & (iy >= 0) & (iy < ny)
    p, isl, nz, cell = p[sel], isl[sel], nz[sel], (iy * nx + ix)[sel]
    order = np.lexsort((p[:, 2], cell))[::-1]          # per cell, the nearest to the viewer first
    cells, first = np.unique(cell[order], return_index=True)
    top = np.full(ny * nx, -1)
    facing = np.zeros(ny * nx)
    top[cells] = isl[order][first]
    facing[cells] = nz[order][first]
    top, facing = top.reshape(ny, nx), facing.reshape(ny, nx)
    best = None
    for i in sorted(cand):
        ok = ndimage.binary_closing((top == i) & (facing > CREST_FACING), iterations=1)
        d = ndimage.distance_transform_cdt(ok, metric="chessboard")
        r, c = np.unravel_index(int(np.argmax(d)), d.shape)
        side = (2 * int(d[r, c]) - 1) * grid
        if best is None or side > best[1]:
            cx, cy = x0 + (c + 0.5) * grid, y1 - (r + 0.5) * grid
            near = (isl == i) & (np.abs(p[:, 0] - cx) < grid * 2) & (np.abs(p[:, 1] - cy) < grid * 2)
            best = (np.array([cx, cy, p[near, 2].max() if near.any() else 0.15]), side, int(i))
    return best


def pick(segs, cond):
    sel = [np.stack([a, b]) for a, b, i in segs if cond(a, b, i)]
    return np.array(sel) if sel else np.zeros((0, 2, 3))


# ---------------------------------------------------------------- drawing helpers

def smooth_band(d, lo, hi, soft):
    """1 inside [lo, hi] (metres), soft edges of `soft` m (anti-aliased bands along edges)."""
    return np.clip((d - lo) / soft + 0.5, 0, 1) * np.clip((hi - d) / soft + 0.5, 0, 1)


def noise(size, scale, seed, octaves=3):
    """Smooth value noise in 0..1 (size x size), feature size `scale` px."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((size, size))
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        cells = max(2, int(size / (scale / (2 ** o))))
        g = rng.random((cells + 1, cells + 1))
        im = Image.fromarray((g * 255).astype(np.uint8)).resize((size, size), Image.BICUBIC)
        acc += np.asarray(im, float) / 255.0 * amp
        tot += amp
        amp *= 0.5
    return acc / tot


def luminance_detail(img_bytes, size, strength):
    """The source texture's fine grain as a multiplier around 1 (large shading removed)."""
    im = Image.open(io.BytesIO(img_bytes)).convert("L").resize((size, size), Image.LANCZOS)
    a = np.asarray(im, float) / 255.0
    blur = ndimage.gaussian_filter(a, size / 128.0)
    rel = (a + 0.02) / (blur + 0.02)
    return 1.0 + (np.clip(rel, 0.4, 1.8) - 1.0) * strength


def wolf_art(res, line=0.024, facet_lines=True):
    """The game's wolf mark (tools/media/make_icon.py) as neon line art: (lines, fill, eyes) as
    float arrays res x res in 0..1. The art spans x 0..1, y 0..1 of the box (y down)."""
    S = res * 4

    def tp(pts):
        return [(x * S, y * S) for x, y in pts]
    sil = [tuple(p) for p in wolf_silhouette()]
    lines = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(lines)
    lw = max(2, int(line * S))
    d.line(tp(sil + [sil[0]]), fill=255, width=lw, joint="curve")
    if facet_lines:
        # the inner facet seams that draw the face (brow, cheeks, muzzle), thinner
        keys = [("T0", "F1"), ("F1", "E3"), ("F1", "F2"), ("F2", "C3"), ("F2", "N1"), ("F0", "N0"), ("N1", "N2"),
                ("N2", "M1"), ("N1", "N3"), ("F3", "N2"), ("F2", "F3"), ("E1", "F1")]
        for side in (0, 1):
            for a, b in keys:
                pts = [WOLF.P[a], WOLF.P[b]]
                if side:
                    pts = WOLF.mirror(pts)
                d.line(tp(pts), fill=200, width=max(1, int(lw * 0.55)))
    fill = Image.new("L", (S, S), 0)
    fd = ImageDraw.Draw(fill)
    fd.polygon(tp(sil), fill=255)
    eyes = Image.new("L", (S, S), 0)
    ed = ImageDraw.Draw(eyes)
    for side in (0, 1):
        f = WOLF.mirror if side else (lambda p: p)
        ed.polygon(tp(f(WOLF.EYE)), fill=255)
        d.line(tp(f(WOLF.INNER_EAR) + [f(WOLF.INNER_EAR)[0]]), fill=230, width=max(1, int(lw * 0.6)))
    ed.polygon(tp(WOLF.NOSE), fill=255)
    out = []
    for im in (lines, fill, eyes):
        out.append(np.asarray(im.resize((res, res), Image.LANCZOS), float) / 255.0)
    return out


def wolf_silhouette():
    """The wolf mark's outline (closed polygon, (n, 2), x 0..1 right, y 0..1 down)."""
    sil_r = [WOLF.P[k] for k in WOLF.OUTLINE_R]
    return np.array(sil_r + WOLF.mirror(sil_r[::-1])[1:-1], float)


def polygon_distance(xy, poly, mask):
    """Distance from the points xy[mask] (2D) to the closed polygon's edges (inf elsewhere)."""
    out = np.full(xy.shape[:-1], np.inf)
    p = xy[mask]
    a = poly
    ab = np.roll(poly, -1, axis=0) - poly
    best = np.full(len(p), np.inf)
    for s0 in range(0, len(p), 50000):
        q = p[s0:s0 + 50000, None, :]
        t = np.clip(((q - a) * ab).sum(-1) / np.maximum((ab * ab).sum(-1), 1e-12), 0.0, 1.0)
        best[s0:s0 + 50000] = np.linalg.norm(q - (a + ab * t[..., None]), axis=-1).min(1)
    out[mask] = best
    return out


def sample(img, u, v):
    """Bilinear sample of a 2D float array (or HxWxC) at u, v in 0..1 (outside: 0)."""
    h, w = img.shape[:2]
    x = u * w - 0.5
    y = v * h - 0.5
    ok = (u >= 0) & (u <= 1) & (v >= 0) & (v <= 1)
    coords = [np.clip(y, 0, h - 1), np.clip(x, 0, w - 1)]
    if img.ndim == 2:
        r = ndimage.map_coordinates(img, coords, order=1, mode="nearest")
    else:
        r = np.stack([ndimage.map_coordinates(img[..., c], coords, order=1, mode="nearest") for c in range(img.shape[2])], -1)
    return np.where(ok if img.ndim == 2 else ok[..., None], r, 0)


def project(bake, centre, right, up, normal, width, height, facing=0.25):
    """(u, v, ok) of a planar decal: centre, its right / up axes and the normal it faces (texels
    whose surface is not across that direction get ok = False; either side of the surface counts:
    the cloth is one layer drawn double-sided and some panels' normals point inward). u runs along
    `right`, v down along -up."""
    rel = bake.pos - centre
    u = (rel @ right) / width + 0.5
    v = 0.5 - (rel @ up) / height
    ok = bake.cov & (np.abs(bake.nrm @ normal) > facing) & (u >= 0) & (u <= 1) & (v >= 0) & (v <= 1)
    return u, v, ok


def blend(base, col, a):
    a = np.clip(a, 0, 1)[..., None]
    return base * (1 - a) + np.asarray(col) * a


def rib(bake, axis_pos, pitch, depth):
    """Knit rib shading: stripes across the band (a multiplier around 1)."""
    return 1.0 + depth * np.sin(axis_pos / pitch * 2 * np.pi)


def stitches(bake, mask, inset_px, dash_px, seed=0):
    """A dashed stitch line `inset_px` inside the border of each island in mask (0..1)."""
    d = ndimage.distance_transform_edt(mask)
    line = np.clip(1.0 - np.abs(d - inset_px) / 0.9, 0, 1)
    yy, xx = np.mgrid[0:bake.size, 0:bake.size]
    dash = (np.sin((xx + yy) / dash_px * np.pi) > -0.2).astype(float)
    return line * dash * mask


def save_jpg(path, rgb, quality=88):
    Image.fromarray((np.clip(rgb, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").save(path, quality=quality, optimize=True)


def save_png(path, arr, mode):
    a = (np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8)
    Image.fromarray(a, mode).save(path, optimize=True)


def write_import(path):
    """Godot import settings like the other character textures: lossless, mipmaps."""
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
        old = open(imp).read()
        # keep Godot's uid / dest lines: rewrite only the [params] block
        head = old.split("[params]")[0]
        open(imp, "w").write(head + "\n".join(lines[lines.index("[params]"):]))
        return
    open(imp, "w").write("\n".join(lines))


# ---------------------------------------------------------------- the jacket (+ tee, joggers)

def paint_jacket(glb, heads):
    S = 1024
    b = Bake(glb, JACKET, S)
    segs = boundary_segments(b)
    # Islands by what they are (found from their rest-pose places, not hard-coded ids).
    cent = {}
    for i in np.unique(b.vert_isl):
        cent[i] = b.P[b.vert_isl == i].mean(0)

    def ids(cond):
        return [i for i, c in cent.items() if cond(c, b.P[b.vert_isl == i])]
    sleeves = ids(lambda c, p: abs(c[0]) > 0.3)
    jacket_shell = ids(lambda c, p: c[1] > 0.85 and abs(c[0]) <= 0.3 and i_is_jacket(p))
    collar = ids(lambda c, p: c[1] > 1.4 and abs(c[0]) > 0.04 and p[:, 1].min() > 1.25 and p[:, 1].min() < 1.3)
    tee = [i for i in ids(lambda c, p: c[1] > 0.85 and abs(c[0]) <= 0.3) if i not in jacket_shell and i not in collar]
    shell = set(jacket_shell) | set(sleeves) | set(collar)
    m_shell = b.island_mask(shell)
    m_tee = b.island_mask(tee)
    m_sleeve = b.island_mask(sleeves)
    m_collar = b.island_mask(collar)

    # The open edges: the jacket's (front edges + hem: one loop), the cuffs, the collar's opening
    # (its edge round the neck, not its edge lying on the shoulders); the tee's hem.
    shell_segs = [s for s in segs if s[2] in shell and s[2] not in collar and s[2] not in sleeves]
    hem_y = min(min(a[1], bb[1]) for a, bb, _ in shell_segs)
    hem = pick(shell_segs, lambda a, bb, i: max(a[1], bb[1]) < hem_y + 0.035)
    zip_e = pick(shell_segs, lambda a, bb, i: min(a[1], bb[1]) >= hem_y + 0.035 and a[2] > 0.02 and bb[2] > 0.02)
    cuffs = pick(segs, lambda a, bb, i: i in sleeves)
    opening = np.concatenate([opening_edge(lp, heads["neck_01"]) for lp in boundary_loops(b, set(collar))])
    tee_hem = pick(segs, lambda a, bb, i: i in tee and max(a[1], bb[1]) < 1.0)
    d_hem = b.edge_distance(hem)
    d_zip = b.edge_distance(zip_e)
    d_cuff = b.edge_distance(cuffs)
    d_open = b.edge_distance(opening)
    d_teehem = b.edge_distance(tee_hem)

    # The chest wolf, placed first: nothing else (zip, stitches, wear) crosses it. A crest on the
    # hero's left chest, drawn on one piece of the jacket only, where that piece faces the front
    # unbroken (above the pocket flap, beside the lapel): whole from every side, never cut by an edge.
    res = 768
    lines, fill, eyes = wolf_art(res)
    front_shell = [i for i in jacket_shell if cent[i][0] > 0.0 and cent[i][2] > 0.0]
    crest_c, crest_side, crest_isl = fit_crest(b, front_shell)
    crest_box = min(CREST_MAX, crest_side - 2 * CREST_INSET)
    if crest_box < 0.06:
        raise SystemExit("the chest crest has no room on the left chest (%.3f m): check CREST_ZONE" % crest_side)
    print("chest crest: %.3f m at x %.3f y %.3f on island %d" % (crest_box, crest_c[0], crest_c[1], crest_isl))
    u, v, ok = project(b, crest_c, AX_X, AX_Y, AX_Z, crest_box, crest_box, 0.3)
    front = (b.pos[..., 2] > 0.05) & ~m_sleeve & b.cov
    ok &= front & (b.isl == crest_isl)
    ln, fl, ey = (sample(a, u, v) * ok for a in (lines, fill, eyes))
    # every front texel's distance (m, in the front plane) to the wolf's silhouette: the zip, the
    # stitches and the wear keep clear of it
    sil = wolf_silhouette()
    poly = np.stack([crest_c[0] + (sil[:, 0] - 0.5) * crest_box, crest_c[1] + (0.5 - sil[:, 1]) * crest_box], 1)
    d_em = np.where(fl > 0.5, 0.0, np.where(front, polygon_distance(b.pos[..., :2], poly, front), np.inf))
    clear = np.clip((d_em - CHEST_CLEAR) / 0.002, 0, 1)

    grain = luminance_detail(glb.image("neon_Jacket"), S, 0.55)
    fine = noise(S, 6, 11, 2)
    broad = noise(S, 90, 12, 3)
    col = np.zeros((S, S, 3))
    # base fabrics
    shell_c = JACKET_BLACK * (0.86 + 0.28 * broad)[..., None] * grain[..., None]
    col = np.where(m_shell[..., None], shell_c, col)
    tee_c = TEE_BLACK * (0.92 + 0.16 * fine)[..., None]
    col = np.where(m_tee[..., None], tee_c, col)
    # light wear: the jacket's edges a little lighter
    wear = np.clip(1 - np.minimum(np.minimum(d_hem, d_cuff), d_zip) / 0.025, 0, 1) * (noise(S, 14, 13) > 0.55)
    col = col * (1 + 0.35 * wear * m_shell * clear)[..., None]

    # --- the jacket: a gunmetal zip on the front edges, the piping beside it
    zip_teeth = smooth_band(d_zip, 0.0, 0.006, 0.0015) * m_shell * (b.pos[..., 1] > hem_y + 0.04) * clear
    teeth = (np.sin(b.pos[..., 1] / 0.0042 * 2 * np.pi) > -0.1) * 0.35 + 0.65
    col = blend(col, GUNMETAL * teeth[..., None], zip_teeth)
    pipe_zip = smooth_band(d_zip, 0.009, 0.0145, 0.002) * m_shell
    # hem: a ribbed waistband with a glowing line along its top and a lit edge
    band = smooth_band(d_hem, -1, 0.05, 0.003) * m_shell
    col = blend(col, RIB_BLACK * rib(b, b.pos[..., 0] + b.pos[..., 2], 0.006, 0.18)[..., None], band)
    pipe_hem = (smooth_band(d_hem, 0.046, 0.052, 0.0018) + smooth_band(d_hem, 0.0, 0.0045, 0.0015)) * m_shell
    # cuffs: ribbed, a glowing ring
    cband = smooth_band(d_cuff, -1, 0.045, 0.003) * m_sleeve
    col = blend(col, RIB_BLACK * rib(b, b.pos[..., 1] * 0.7 + b.pos[..., 2], 0.005, 0.2)[..., None], cband)
    pipe_cuff = (smooth_band(d_cuff, 0.038, 0.045, 0.0018) + smooth_band(d_cuff, 0.0, 0.004, 0.0015)) * m_sleeve
    # the collar (under the hood's rim round the neck): ribbed black, its opening lit
    col = blend(col, RIB_BLACK * 1.15, m_collar * 0.6)
    pipe_collar = smooth_band(d_open, 0.003, 0.0085, 0.0018) * m_collar
    # sleeves: a thin glowing line down the outer side, shoulder to cuff
    pipe_sleeve = np.zeros((S, S))
    for side in (1, -1):
        sh = heads["upperarm_l" if side > 0 else "upperarm_r"]
        el = heads["lowerarm_l" if side > 0 else "lowerarm_r"]
        wr = heads["hand_l" if side > 0 else "hand_r"]
        for a0, a1 in ((sh, el), (el, wr)):
            ax = (a1 - a0) / np.linalg.norm(a1 - a0)
            out = np.cross(ax, np.array([0.0, 0.0, 1.0])) * -side      # away from the body
            out = out / np.linalg.norm(out)
            rel = b.pos - a0
            t = rel @ ax
            seg_len = np.linalg.norm(a1 - a0)
            radial = rel - t[..., None] * ax
            rn = radial / np.maximum(np.linalg.norm(radial, axis=-1, keepdims=True), 1e-9)
            ang = np.arccos(np.clip(rn @ out, -1, 1))
            r = np.linalg.norm(radial, axis=-1)
            arc = ang * r
            on = (t > -0.01) & (t < seg_len + 0.01) & (d_cuff > 0.05)
            pipe_sleeve = np.maximum(pipe_sleeve, smooth_band(arc, -1, 0.0028, 0.0015) * on * m_sleeve * (side * b.pos[..., 0] > 0))
    # stitching along the panels' seams (the UV islands' borders), slightly lighter
    st = stitches(b, b.inside & m_shell, 3.2, 3.0)
    col = col * (1 + 0.9 * np.clip(st, 0, 1) * clear)[..., None]

    # --- the tee: black jersey, a white hem showing at the waist under the jacket
    white = smooth_band(d_teehem, -1, 0.06, 0.004) * m_tee
    col = blend(col, WHITE * (0.94 + 0.06 * fine)[..., None], white)

    # --- the chest crest: a dark navy patch, neon lines, lit eyes
    col = blend(col, EMBLEM_FILL, fl * 0.92)
    col = blend(col, NEON, ln)
    col = blend(col, NEON_CORE, np.clip(ey * 1.2, 0, 1))
    chest_glow = np.maximum.reduce([ln, ey, fl * 0.12])
    # --- the back wolf: bigger, the right way round for a viewer behind (right = -x)
    c_back = np.array([0.0, 1.27, -0.12])
    u, v, ok = project(b, c_back, -AX_X, AX_Y, -AX_Z, 0.27, 0.27, 0.3)
    ok &= (b.pos[..., 2] < 0.0) & m_shell & ~m_sleeve
    ln_b, fl_b, ey_b = (sample(a, u, v) * ok for a in (lines, fill, eyes))
    col = blend(col, EMBLEM_FILL, fl_b * 0.75)
    col = blend(col, NEON, ln_b)
    col = blend(col, NEON_CORE, np.clip(ey_b * 1.2, 0, 1))
    back_glow = np.maximum.reduce([ln_b, ey_b, fl_b * 0.1])
    # --- a small wolf high on the left sleeve (outer side, facing out and forward)
    sh, el = heads["upperarm_l"], heads["lowerarm_l"]
    ax = (sh - el) / np.linalg.norm(sh - el)
    outward = np.cross(ax, AX_Z)                 # away from the body (+x, up)
    outward /= np.linalg.norm(outward)
    nrm = outward * 0.75 + np.array([0.0, 0.0, 0.66])
    nrm /= np.linalg.norm(nrm)
    right = np.cross(ax, nrm)
    right /= np.linalg.norm(right)
    c_sl = sh + (el - sh) * 0.36 + nrm * 0.05
    u, v, ok = project(b, c_sl, right, ax, nrm, 0.075, 0.075, 0.45)
    ok &= m_sleeve & (b.pos[..., 0] > 0) & (((b.pos - (sh + el) * 0.5) @ nrm) > 0)    # the near side only
    ln_s, fl_s, ey_s = (sample(a, u, v) * ok for a in (lines, fill, eyes))
    col = blend(col, EMBLEM_FILL, fl_s * 0.8)
    col = blend(col, NEON, ln_s)
    col = blend(col, NEON_CORE, ey_s)
    sleeve_glow = np.maximum(ln_s, ey_s)

    piping = np.clip(pipe_zip + pipe_hem + pipe_cuff + pipe_collar + pipe_sleeve, 0, 1) * (fl < 0.5)
    col = blend(col, NEON, piping)
    glow = np.clip(np.maximum.reduce([piping, chest_glow, back_glow * 0.9, sleeve_glow]), 0, 1)
    glow = np.maximum(glow, ndimage.gaussian_filter(glow, 1.2) * 0.6)
    regions = {"shell": m_shell, "tee": m_tee, "sleeves": m_sleeve}
    return b, col, glow, regions


def i_is_jacket(p):
    """A jacket panel (back or front with pockets), not the tee: it reaches the hem (y < 0.93)
    or is a pocket on the front (z > 0.1, x off centre)."""
    c = p.mean(0)
    return p[:, 1].min() < 0.94 or (abs(c[0]) > 0.07 and c[2] > 0.1 and (p[:, 1].max() - p[:, 1].min()) < 0.12)


def leg_frame(b, heads, s):
    """Per texel, round the thigh of side s (+1 left, -1 right): (theta, r): the angle round the
    leg (0 = the front, +pi/2 = the outer side) and the distance from the hip-to-knee axis."""
    a0 = heads["thigh_l" if s > 0 else "thigh_r"]
    a1 = heads["calf_l" if s > 0 else "calf_r"]
    ax = (a1 - a0) / np.linalg.norm(a1 - a0)
    fwd = AX_Z - (AX_Z @ ax) * ax
    fwd /= np.linalg.norm(fwd)
    out = AX_X * s
    out = out - (out @ ax) * ax - (out @ fwd) * fwd
    out /= np.linalg.norm(out)
    rel = b.pos - a0
    radial = rel - (rel @ ax)[..., None] * ax
    return np.arctan2(radial @ out, radial @ fwd), np.linalg.norm(radial, axis=-1)


def paint_joggers(glb, heads):
    """Black cargo joggers (the cargo pants eased at the thighs and tapered by the pipeline): ribbed
    cuffs on the high-tops with a lit ring, knee seams, a cargo pocket on the outer thigh, a strap
    hanging down the front of the thigh from under the jacket (black webbing, glowing edges, a
    buckle, eyelets, a metal tip) and a shorter one down the outside over the pocket, a buckled band
    round the thigh, a chain of silver links hanging across the front of the thigh from the front
    strap's buckle (chain()), stitched back pockets.
    The two legs share one texture (the pants' UVs are mirrored): it is painted on the leg whose
    texels the bake keeps and the other leg wears it mirrored, so every motif is on both legs."""
    S = 1024
    b = Bake(glb, JOGGERS, S)
    cuffs = pick(boundary_segments(b), lambda a, bb, i: max(a[1], bb[1]) < 0.3)
    d_ankle = b.edge_distance(cuffs)
    leg_side = np.where(b.cov, np.sign(b.pos[..., 0]), 0)
    m_legs = leg_side != 0
    # the leg whose texels the bake kept (the other one shares them, mirrored): the one-off motifs
    # (the band, the chain) are drawn on it
    kept = 1 if (leg_side == 1).sum() >= (leg_side == -1).sum() else -1
    grain = luminance_detail(glb.image("shadow_Pants"), S, 0.5)
    fine = noise(S, 5, 21, 2)
    broad = noise(S, 70, 22, 3)
    col = np.empty((S, S, 3))
    col[:] = JOGGER_BLACK
    col *= ((0.84 + 0.22 * broad + 0.08 * fine) * grain)[..., None]
    glow = np.zeros((S, S))
    x, y, z = b.pos[..., 0], b.pos[..., 1], b.pos[..., 2]
    # the cuffs: a ribbed band (it folds inside at the bottom), a lit ring along its top
    cuff = smooth_band(d_ankle, -1, 0.055, 0.004)
    col = blend(col, RIB_BLACK * rib(b, x + z, 0.005, 0.22)[..., None], cuff)
    ring = smooth_band(d_ankle, 0.052, 0.058, 0.0016)
    col = blend(col, NEON, ring)
    glow = np.maximum(glow, ring * 0.9)
    for s in (1, -1):
        on = leg_side == s
        k = heads["calf_l" if s > 0 else "calf_r"]
        # knee seams: two curved lines across the front of the knee
        for dy in (0.045, -0.035):
            curve = np.abs((y - (k[1] + dy)) - 6.0 * (x - k[0]) ** 2)
            line = np.clip(1 - curve / 0.0022, 0, 1) * (z > k[2] + 0.02) * (np.abs(x - k[0]) < 0.065) * on
            col = col * (1 + 0.8 * line)[..., None]
        th, r = leg_frame(b, heads, s)
        # the cargo pocket on the outer thigh: a panel, its flap, stitched edges
        pa = (th - np.pi / 2) * r / 0.07          # across the pocket, -1..1
        py = (y - POCKET_Y) / 0.075               # up the pocket, -1..1
        pocket = on & (np.abs(pa) < 1) & (np.abs(py) < 1)
        col = blend(col, JOGGER_BLACK * 0.8, pocket * 0.9)
        edge = on & (((np.abs(np.abs(pa) - 0.93) < 0.05) & (np.abs(py) < 1))
                     | ((np.abs(np.abs(py) - 0.94) < 0.05) & (np.abs(pa) < 1)))
        col = col * (1 + 0.9 * edge)[..., None]
        flap = on & (np.abs(pa) < 1.05) & (py > 0.45) & (py < 1.1)
        col = blend(col, JOGGER_BLACK * 0.6, flap * 0.95)
        col = col * (1 + 0.7 * (on & (np.abs(pa) < 1.0) & (np.abs(py - 0.53) < 0.03)))[..., None]
        if s == kept:
            # a buckled band round the outer half of the thigh (no glow: the straps carry it)
            bt = on & (np.abs(y - BAND_Y) < 0.011) & (th > 0.25) & (th < 2.7)
            col = blend(col, RIB_BLACK * 0.75 * (1 + 0.1 * np.sin(th * r / 0.003 * 2 * np.pi))[..., None], bt)
            col = col * (1 + 0.6 * (bt & (np.abs(np.abs(y - BAND_Y) - 0.0085) < 0.0014)))[..., None]
            bk = on & (np.abs(y - BAND_Y) < 0.016) & (np.abs((th - 1.35) * r) < 0.017)
            bh = on & (np.abs(y - BAND_Y) < 0.0075) & (np.abs((th - 1.35) * r) < 0.009)
            col = blend(col, SILVER, bk & ~bh)
            col = blend(col, RIB_BLACK * 0.5, bh)
        # the hanging strap down the front of the thigh
        hw = 0.014                                # half its width
        sa = (th - STRAP_ANGLE) * r / hw          # across the strap, -1..1
        along = on & (y < 0.95) & (y > STRAP_END)
        strap = along & (np.abs(sa) < 1)
        weave = 1 + 0.12 * np.sin(y / 0.003 * 2 * np.pi)
        col = blend(col, RIB_BLACK * 0.75 * weave[..., None], strap)
        sedge = along & (np.abs(np.abs(sa) - 0.8) < 0.16)
        col = blend(col, NEON, sedge)
        glow = np.maximum(glow, sedge * 0.95)
        buckle = on & (np.abs(sa) < 1.45) & (np.abs(y - STRAP_BUCKLE) < 0.015)
        hole = on & (np.abs(sa) < 0.8) & (np.abs(y - STRAP_BUCKLE) < 0.0065)
        col = blend(col, SILVER, buckle & ~hole)
        col = blend(col, RIB_BLACK * 0.5, hole)
        for ey_ in (STRAP_BUCKLE - 0.06, STRAP_BUCKLE - 0.095, STRAP_BUCKLE - 0.13):
            col = blend(col, SILVER, on & ((sa * hw) ** 2 + (y - ey_) ** 2 < 0.0034 ** 2))
        col = blend(col, SILVER * 0.9, on & (np.abs(sa) < 1.0) & (y < STRAP_END + 0.016) & (y > STRAP_END - 0.002))
        # the second strap down the outside of the thigh, over the cargo pocket
        sa2 = (th - STRAP2_ANGLE) * r / 0.011
        along2 = on & (y < 0.93) & (y > STRAP2_END)
        col = blend(col, RIB_BLACK * 0.75 * weave[..., None], along2 & (np.abs(sa2) < 1))
        sedge2 = along2 & (np.abs(np.abs(sa2) - 0.8) < 0.16)
        col = blend(col, NEON, sedge2)
        glow = np.maximum(glow, sedge2 * 0.95)
        buckle2 = on & (np.abs(sa2) < 1.45) & (np.abs(y - STRAP2_BUCKLE) < 0.013)
        hole2 = on & (np.abs(sa2) < 0.8) & (np.abs(y - STRAP2_BUCKLE) < 0.0055)
        col = blend(col, SILVER, buckle2 & ~hole2)
        col = blend(col, RIB_BLACK * 0.5, hole2)
        col = blend(col, SILVER * 0.9, on & (np.abs(sa2) < 1.0) & (y < STRAP2_END + 0.014) & (y > STRAP2_END - 0.002))
        if s == kept:
            chain_c, chain_g = chain(th, r, y, on)
            col = col * (1 - 0.5 * chain_g[0])[..., None]            # its shadow on the cloth
            col = blend(col, chain_c, chain_g[1])
            glow = np.maximum(glow, chain_g[1] * 0.3)                 # it catches the neon
    # back pockets: stitched outlines on the seat
    for s in (1, -1):
        px = s * 0.085
        bx = (x - px) / 0.06
        by_ = (y - 0.90) / 0.065
        back = m_legs & (z < -0.04) & (b.nrm[..., 2] < -0.3)
        pk = back & ((np.abs(np.abs(bx) - 1) < 0.045) & (np.abs(by_) < 1) | (np.abs(by_ + 1) < 0.045) & (np.abs(bx) < 1)
                     | (np.abs(by_ - 0.72) < 0.04) & (np.abs(bx) < 1))
        col = col * (1 + 0.8 * pk)[..., None]
    st = stitches(b, b.inside, 3.2, 3.0)
    col = col * (1 + 0.9 * np.clip(st, 0, 1))[..., None]
    glow = np.maximum(glow, ndimage.gaussian_filter(glow, 1.2) * 0.6)
    return b, col, glow


def chain(th, r, y, on, n=600):
    """The chain on one thigh (leg_frame's th, r and the height y per texel): (colour, (shadow,
    cover)): silver links (the face-on ones lit along their top rim, the cloth showing through
    their hole), a soft shadow under them. Every texel takes its nearest point on the chain's curve (in metres on the
    cloth: angle x radius across, height up), so the links follow the thigh."""
    f = np.linspace(0.0, 1.0, n)
    (ta, ya), (tb, yb) = CHAIN_A, CHAIN_B
    tp = ta + (tb - ta) * f
    yp = ya + (yb - ya) * f - CHAIN_SAG * (1.0 - (2.0 * f - 1.0) ** 2)
    zone = on & (th > min(ta, tb) - 0.5) & (th < max(ta, tb) + 0.5) & (y > yp.min() - 0.05) & (y < max(ya, yb) + 0.05)
    rr = float(np.median(r[zone])) if zone.any() else 0.08
    seg = np.hypot(np.diff(tp) * rr, np.diff(yp))
    sp = np.concatenate([[0.0], np.cumsum(seg)])               # arc length along the chain (m)
    tan = np.stack([np.gradient(tp) * rr, np.gradient(yp)], -1)
    tan /= np.linalg.norm(tan, axis=-1, keepdims=True)
    up = np.stack([-tan[:, 1], tan[:, 0]], -1)
    up *= np.sign(up[:, 1:2] + 1e-9)                            # the side away from the ground
    idx = np.nonzero(zone)
    tq, rq, yq = th[idx], r[idx], y[idx]
    best = np.full(len(tq), np.inf)
    arg = np.zeros(len(tq), np.int64)
    for i0 in range(0, n, 100):
        dh = (tq[:, None] - tp[None, i0:i0 + 100]) * rq[:, None]
        dv = yq[:, None] - yp[None, i0:i0 + 100]
        d2 = dh * dh + dv * dv
        k = np.argmin(d2, 1)
        m = d2[np.arange(len(tq)), k] < best
        best[m] = d2[np.arange(len(tq)), k][m]
        arg[m] = i0 + k[m]
    dh = (tq - tp[arg]) * rq
    dv = yq - yp[arg]
    across = dh * up[arg, 0] + dv * up[arg, 1]
    along_all = sp[arg] + dh * tan[arg, 0] + dv * tan[arg, 1]
    inside = (along_all > CHAIN_PITCH * 0.5) & (along_all < sp[-1] - CHAIN_PITCH * 0.5)
    k = np.floor(along_all / CHAIN_PITCH + 0.5)
    along = along_all - k * CHAIN_PITCH
    a, w = CHAIN_LINK * 0.5, CHAIN_WIDTH * 0.5
    oval = (along / a) ** 2 + (across / w) ** 2
    hole = (along / (a * 0.55)) ** 2 + (across / (w * 0.38)) ** 2
    face = (k % 2 == 0) & (oval < 1.0) & (hole >= 1.0) & inside    # (the cloth shows through its hole)
    edge = (k % 2 == 1) & (np.abs(along) < a * 0.92) & (np.abs(across) < w * 0.32) & inside
    # the shadow: the same shapes a few mm lower, softened
    sh_across = across + 0.004 * up[arg, 1]
    sh = ((((along / a) ** 2 + (sh_across / w) ** 2) < 1.15) | ((np.abs(along) < a) & (np.abs(sh_across) < w * 0.45))) & inside
    lit = np.clip(0.5 + 0.5 * across / w, 0, 1)                 # 0 at the bottom rim, 1 at the top
    shade = np.where(face, 0.62 + 0.7 * lit ** 2, 0.8 + 0.25 * lit)
    colq = SILVER[None, :] * shade[:, None]
    cover = (face | edge).astype(float)
    S = th.shape[0]
    col = np.zeros((S, S, 3))
    cov = np.zeros((S, S))
    shadow = np.zeros((S, S))
    col[idx] = colq
    cov[idx] = cover
    shadow[idx] = sh.astype(float)
    shadow = ndimage.gaussian_filter(shadow, 1.0) * (1 - cov)
    # rings where it hangs: at the buckle and on the cloth
    for (tt, yy) in (CHAIN_A, CHAIN_B):
        ring = on & np.isfinite(r) & ((((th - tt) * r) ** 2 + (y - yy) ** 2) < 0.0075 ** 2) \
            & ((((th - tt) * r) ** 2 + (y - yy) ** 2) > 0.0042 ** 2)
        col = np.where(ring[..., None], SILVER * 1.1, col)
        cov = np.maximum(cov, ring)
    return col, (shadow, cov)


# ---------------------------------------------------------------- the hood

def paint_hood(glb, heads):
    """The hood lying behind the neck: black cloth, a dark lining, its rim piped in neon. The rim is
    the hood's top edge all round the neck (the crumpled cloth has folds everywhere, so the rim is
    found by place: at each angle round the neck, the hood's highest points)."""
    S = 512
    b = Bake(glb, HOOD, S, pad=6)
    neck = heads["neck_01"]
    rel = b.pos - neck
    theta = np.arctan2(rel[..., 0], rel[..., 2])            # 0: the front, +-pi: the back
    nb = 48
    bins = np.floor((theta + np.pi) / (2 * np.pi) * nb).astype(int) % nb
    y = b.pos[..., 1]
    top = np.full(nb, -np.inf)
    np.maximum.at(top, bins[b.cov], y[b.cov])
    ok = np.isfinite(top)
    sm = top.copy()
    for i in range(nb):                                      # a little smoothing round the ring
        w = [(i + k) % nb for k in (-2, -1, 0, 1, 2) if ok[(i + k) % nb]]
        if ok[i]:
            sm[i] = np.median(top[w])
    d = np.where(b.cov & ok[bins], sm[bins] - y, np.inf)     # how far under the top edge (m)
    hollow = neck + np.array([0.0, 0.02, -0.06])
    inner = ((b.pos - hollow) * b.nrm).sum(-1) < 0
    col = np.empty((S, S, 3))
    col[:] = JACKET_BLACK
    col *= ((0.86 + 0.26 * noise(S, 40, 51, 3) + 0.06 * noise(S, 4, 52, 2)))[..., None]
    col = np.where(inner[..., None], RIB_BLACK * 1.25, col)
    pipe = smooth_band(d, -1, 0.013, 0.003)
    col = blend(col, NEON, pipe)
    glow = np.maximum(pipe, ndimage.gaussian_filter(pipe, 1.0) * 0.6)
    return b, col, glow


# ---------------------------------------------------------------- the mask

def paint_mask(glb):
    S = 256
    b = Bake(glb, MASK, S, pad=6)
    col = np.zeros((S, S, 3))
    col[:] = np.array([0.05, 0.052, 0.06])
    col *= (0.9 + 0.2 * noise(S, 4, 31, 2))[..., None]
    # the wolf muzzle in line art, drawn on the mask's front (x -0.07..0.07, y 1.545..1.69)
    art = mask_art(512)
    u, v, ok = project(b, np.array([0.0, 1.615, 0.17]), np.array([1.0, 0, 0]), np.array([0, 1.0, 0]),
                       np.array([0, 0, 1.0]), 0.135, 0.135, 0.05)
    ok &= b.pos[..., 2] > 0.06
    ln = sample(art, u, v) * ok
    col = blend(col, NEON, ln)
    # the straps (ear loops): black with a thin lit edge where they leave the mask
    glow = np.maximum(ln, ndimage.gaussian_filter(ln, 1.0) * 0.6)
    return b, col, glow


def mask_art(res):
    """Our wolf muzzle: the nose pad, the bridge and the snout's outline, the lips' W with two
    fangs, whisker dots. Unit box over the mask's front, y down."""
    S = res * 4
    im = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(im)

    def p(x, y):
        return (x * S, y * S)
    w = int(0.022 * S)
    # nose pad (an inverted rounded triangle) high on the bridge
    d.polygon([p(0.40, 0.26), p(0.60, 0.26), p(0.555, 0.335), p(0.50, 0.36), p(0.445, 0.335)], fill=255)
    # the bridge: two lines rising from the nose to the top edge
    d.line([p(0.43, 0.26), p(0.40, 0.08)], fill=255, width=int(w * 0.8))
    d.line([p(0.57, 0.26), p(0.60, 0.08)], fill=255, width=int(w * 0.8))
    # philtrum down to the lips
    d.line([p(0.50, 0.36), p(0.50, 0.49)], fill=255, width=w)
    # the lips: a wide W, corners turned up
    d.line([p(0.17, 0.43), p(0.28, 0.52), p(0.40, 0.535), p(0.50, 0.49), p(0.60, 0.535), p(0.72, 0.52), p(0.83, 0.43)],
           fill=255, width=w, joint="curve")
    # fangs from the upper lip
    for s in (-1, 1):
        x0 = 0.5 + s * 0.135
        d.polygon([p(x0 - 0.035, 0.528), p(x0 + 0.035, 0.528), p(x0 + s * 0.012, 0.66)], fill=255)
    # small teeth between them
    for x0 in (0.44, 0.50, 0.56):
        d.polygon([p(x0 - 0.018, 0.515), p(x0 + 0.018, 0.515), p(x0, 0.575)], fill=200)
    # the snout's outline from the bridge out to the cheeks
    d.line([p(0.40, 0.10), p(0.24, 0.24), p(0.12, 0.40)], fill=255, width=int(w * 0.8), joint="curve")
    d.line([p(0.60, 0.10), p(0.76, 0.24), p(0.88, 0.40)], fill=255, width=int(w * 0.8), joint="curve")
    # the chin's chevron
    d.line([p(0.34, 0.72), p(0.50, 0.80), p(0.66, 0.72)], fill=230, width=int(w * 0.75), joint="curve")
    # whisker dots
    for s in (-1, 1):
        for (x0, y0) in ((0.30, 0.36), (0.25, 0.40), (0.33, 0.42)):
            cx = 0.5 + s * (0.5 - x0)
            r = 0.014
            d.ellipse([p(cx - r, y0 - r), p(cx + r, y0 + r)], fill=220)
    return np.asarray(im.resize((res, res), Image.LANCZOS), float) / 255.0


# ---------------------------------------------------------------- gloves and shoes

def paint_gloves(glb, heads):
    S = 512
    b = Bake(glb, GLOVES, S, pad=6)
    col = np.zeros((S, S, 3))
    col[:] = np.array([0.07, 0.072, 0.08])
    col *= (0.88 + 0.24 * noise(S, 5, 41, 2))[..., None]
    alpha = np.ones((S, S))
    # fingerless: cut where the middle and end segments of the fingers weigh most (from the
    # second knuckle out), with a short rolled edge
    tips = b.bone_weight(lambda n: n.split("_")[0] in ("index", "middle", "ring", "pinky", "thumb")
                         and n.split("_")[1] in ("02", "03"))
    alpha = np.where(tips > 0.5, 0.0, 1.0)
    roll = (tips > 0.32) & (tips <= 0.5)
    col = blend(col, RIB_BLACK * 0.8, roll)
    # wrist band: a glowing strap round the cuff with a silver stud
    glow = np.zeros((S, S))
    for side, hand, fore in ((1, "hand_l", "lowerarm_l"), (-1, "hand_r", "lowerarm_r")):
        h, f = heads[hand], heads[fore]
        ax = (h - f) / np.linalg.norm(h - f)
        t = (b.pos - h) @ ax                 # metres past the wrist toward the fingers
        on = b.cov & (side * b.pos[..., 0] > 0)
        # (the glove's cuff opens 1.3 cm up the forearm from the wrist)
        band = on & (t < 0.024)
        col = blend(col, RIB_BLACK, band)
        lines = on & ((np.abs(t + 0.0085) < 0.0026) | (np.abs(t - 0.0175) < 0.0026))
        col = blend(col, NEON, lines)
        glow = np.maximum(glow, lines * 1.0)
    glow = np.maximum(glow, ndimage.gaussian_filter(glow, 1.0) * 0.6)
    return b, col, glow, alpha


def paint_shoes(glb):
    """Black and white high-tops (the sneakers' sock grown by the pipeline into a padded shaft flush
    with the shoe's collar; the joggers' cuffs cover its top): a black upper and shaft; a white toe
    cap, white side panels along the bottom of the shoe rising toward the heel and a white heel
    counter; white laces criss-crossed between silver eyelets on a dark tongue up the front; on
    each outer ankle a black disc with the game's wolf mark in neon (the mark faces front, so it
    reads the same on both feet, whose UVs are mirrored); a white rim over a midsole lit blue all
    round (the outfit's signature from afar), a dark outsole with lit tread."""
    S = 512
    b = Bake(glb, SHOES, S, pad=6)
    base = luminance_detail(glb.image("neon_Shoes"), S, 0.6)
    x, y, z = b.pos[..., 0], b.pos[..., 1], b.pos[..., 2]
    nx, nz = b.nrm[..., 0], b.nrm[..., 2]
    side = np.sign(x)
    # each foot's centre line: the shaft's centre at its top (y 0.235), the foot's lower down
    cx = side * np.interp(y, [0.07, 0.235], [0.202, 0.187])
    black = np.array([0.075, 0.078, 0.088])
    col = np.empty((S, S, 3))
    col[:] = black                                                # black upper and shaft
    col *= base[..., None]
    white = WHITE * base[..., None]
    # white toe cap; white side panels along the bottom (their top edge rises from the toe cap to
    # the heel, a soft curve); a white heel counter
    col = blend(col, white, (z > 0.15) & (y < 0.075) & (y > 0.026))
    panel_top = np.interp(z, [-0.06, 0.02, 0.15], [0.072, 0.062, 0.045])
    sides = (np.abs(nx) > 0.3) & (y > 0.026)
    col = blend(col, white, sides * smooth_band(panel_top - y, 0.0, 1.0, 0.0015))
    col = blend(col, white, (nz < -0.45) & (y < 0.085) & (y > 0.026))
    # the tongue up the front of the foot and the shaft, laces criss-crossed between eyelets
    u = (x - cx) / 0.013                                          # across the lacing, eyelets at +-1.2
    v = (y - 0.072) / 0.0125                                      # up it, an eyelet row per unit
    front = (nz > 0.35) & (y > 0.068) & (y < 0.2)
    col = blend(col, np.array([0.05, 0.052, 0.06]), front & (np.abs(u) < 1.45))
    col = col * (1 + 0.5 * (front & (np.abs(np.abs(u) - 1.45) < 0.08)))[..., None]   # the tongue's edge
    lace = np.zeros_like(u)
    for k_ in (1, -1):
        dv = np.abs(((v - (1 + k_ * u) / 2) + 0.5) % 1 - 0.5)
        lace = np.maximum(lace, np.clip(1 - dv / 0.14, 0, 1) * (np.abs(u) < 1.15))
    lace *= front & (v > 0.0) & (v < 10.2)
    col = blend(col, WHITE * 0.95 * (0.82 + 0.18 * np.clip(lace * 1.6, 0, 1))[..., None], np.clip(lace * 2.2, 0, 1))
    eye_d = np.hypot((np.abs(u) - 1.2) * 0.013, (v - np.round(v)) * 0.0125)
    eyelets = front & (v > -0.2) & (v < 10.4) & (np.abs(u) < 1.4)
    col = blend(col, SILVER, eyelets & (eye_d < 0.0022) & (eye_d > 0.0009))
    # the outer ankle: a black disc, a lit ring round it, the wolf mark in neon inside
    lines, _, eyes = wolf_art(256, line=0.05, facet_lines=False)
    disc_glow = np.zeros((S, S))
    for s in (1, -1):
        on = (side == s) & (s * nx > 0.45)
        c_ = np.array([s * 0.25, 0.135, 0.004])
        pr = np.hypot(y - c_[1], z - c_[2])
        col = blend(col, black * 0.7, on & (pr < 0.02))
        ring = on & (np.abs(pr - 0.0195) < 0.0016)
        col = blend(col, NEON, ring)
        u_, v_, ok = project(b, c_, np.array([0.0, 0.0, -s]), AX_Y, np.array([s, 0.0, 0.0]), 0.03, 0.03, 0.3)
        ok &= on & (pr < 0.018)
        mark = np.maximum(sample(lines, u_, v_), sample(eyes, u_, v_)) * ok
        col = blend(col, NEON, mark)
        disc_glow = np.maximum(disc_glow, np.maximum(mark, ring * 0.8))
    # a white rim over the midsole, the midsole lit blue, a dark outsole with lit tread
    rim = (y <= 0.031) & (y > 0.0245)
    col = blend(col, WHITE * 0.95, rim)
    mid = (y <= 0.0245) & (y > 0.005)
    lit = NEON * 0.85 + NEON_CORE * 0.15 * np.clip(1 - np.abs(y - 0.015) / 0.008, 0, 1)[..., None]
    col = blend(col, lit, mid)
    sole = y <= 0.005
    col = blend(col, np.array([0.06, 0.065, 0.075]), sole)
    tread = sole & (np.sin(z / 0.012 * 2 * np.pi) > 0.6)
    col = blend(col, NEON * 0.85, tread)
    glow = np.clip(np.maximum.reduce([mid * 1.0, tread * 0.7, disc_glow]), 0, 1)
    glow = np.maximum(glow, ndimage.gaussian_filter(glow, 1.0) * 0.6)
    return b, col, glow


# ---------------------------------------------------------------- manifest

def update_manifest(skins):
    path = os.path.join(CHAR, "manifest.json")
    m = json.load(open(path))
    tri = {x["name"]: x["triangles"] for x in m["meshes"]}
    meshes = [JACKET, HOOD, JOGGERS, SHOES, MASK, GLOVES]
    base = m.get("triangles_body_head_hair_face", 0)
    entry = {
        "id": BUNDLE, "display_name": NAME, "meshes": meshes, "hide": HIDE, "skins": skins,
        "outfit_triangles": sum(tri[n] for n in meshes),
        "total_triangles_with_full_body_hair": base + sum(tri[n] for n in meshes),
        "visible_triangles_when_hide_applied": base + sum(tri[n] for n in meshes) - sum(tri.get(h, 0) for h in HIDE),
        "made_by": "its meshes: the character pipeline (tools/character/char_config.py, build_stage_b.py); "
                   "its textures: tools/character/make_wolf_bundle.py (UV-space painting)",
    }
    m["bundles"] = [x for x in m["bundles"] if x.get("id") != BUNDLE] + [entry]
    note = ("NIGHT ALPHA (wolf) = its own pieces from the pipeline (stage B): male_casualsuit05 without its "
            "jeans (jacket and tee), the monk's hood lying off the head shortened and laid on the back, the cortu "
            "cargo pants tapered into joggers whose cuffs end over the high-tops, shoes05 with its sock widened "
            "into high-top shafts; plus the NEON STRIKER mask and the SHADOW OPS gloves. Textures painted by "
            "tools/character/make_wolf_bundle.py over the MakeHuman CC0 fabric grain: black zip jacket with neon "
            "piping, the game's wolf mark on chest, back and sleeve, black tee with a white hem, the hood's rim "
            "piped, cargo joggers with straps, buckles and a chain, a wolf-muzzle mask, fingerless gloves "
            "(alpha), black and white high-tops with lit soles; glow (emission) masks for the neon parts. "
            "Sources: " + SOURCES + ".")
    m["notes"] = [n for n in m.get("notes", []) if not n.startswith("NIGHT ALPHA")] + [note]
    with open(path, "w") as f:
        json.dump(m, f, indent=1)
    print("updated", path)


# ---------------------------------------------------------------- preview

def preview_layout(b, col, glow, name):
    if not PREVIEW:
        return
    os.makedirs(PREVIEW, exist_ok=True)
    rgb = np.clip(col, 0, 1)
    g = np.clip(glow, 0, 1)[..., None] * np.array([0.3, 0.8, 1.0])
    out = np.clip(rgb + g, 0, 1)
    Image.fromarray((out * 255).astype(np.uint8)).save(os.path.join(PREVIEW, "layout_%s.png" % name))


def main():
    glb = Glb(GLB)
    heads = glb.bone_heads()
    os.makedirs(OUT, exist_ok=True)
    skins = {}

    def put(mesh, key, albedo, glow, alpha=None, roughness=0.75, ext="jpg"):
        a_name = "character_%s_%s.%s" % (BUNDLE, key, ext)
        g_name = "character_%s_%s_glow.png" % (BUNDLE, key)
        a_path = os.path.join(OUT, a_name)
        g_path = os.path.join(OUT, g_name)
        if alpha is None:
            save_jpg(a_path, albedo)
        else:
            save_png(a_path, np.concatenate([np.clip(albedo, 0, 1), alpha[..., None]], -1), "RGBA")
        save_png(g_path, glow, "L")
        if OUT == CHAR:
            write_import(a_path)
            write_import(g_path)
        skins[mesh] = {"albedo": a_name, "glow": g_name, "roughness": roughness}
        if alpha is not None:
            skins[mesh]["alpha_cut"] = True
        print("wrote", a_name, g_name)

    b, col, glow, _ = paint_jacket(glb, heads)
    preview_layout(b, col, glow, "jacket")
    put(JACKET, "Jacket", col, glow, roughness=0.72)
    b, col, glow = paint_hood(glb, heads)
    preview_layout(b, col, glow, "hood")
    put(HOOD, "Hood", col, glow, roughness=0.8)
    b, col, glow = paint_joggers(glb, heads)
    preview_layout(b, col, glow, "joggers")
    put(JOGGERS, "Joggers", col, glow, roughness=0.85)
    b, col, glow = paint_mask(glb)
    preview_layout(b, col, glow, "mask")
    put(MASK, "Mask", col, glow, roughness=0.8)
    b, col, glow, alpha = paint_gloves(glb, heads)
    preview_layout(b, col * alpha[..., None], glow, "gloves")
    put(GLOVES, "Gloves", col, glow, alpha=alpha, roughness=0.65, ext="png")
    b, col, glow = paint_shoes(glb)
    preview_layout(b, col, glow, "shoes")
    put(SHOES, "Shoes", col, glow, roughness=0.55)
    if OUT == CHAR:
        update_manifest(skins)


if __name__ == "__main__":
    main()
