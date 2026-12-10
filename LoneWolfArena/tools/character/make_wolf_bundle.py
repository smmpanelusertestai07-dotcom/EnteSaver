"""The legendary outfit NIGHT ALPHA (bundle id "wolf"): the textures of its pieces, painted here in UV
space, piece by piece as the owner's concept of it. Its own meshes come from the character pipeline
(tools/character/char_config.py, stage B): a knit top made into a cropped zip jacket worn open with its
sleeves pushed up, a tee under it, a hood lying behind the neck, cargo pants tapered into joggers,
sneakers grown into high-tops, a fitted mask from the nose bridge to under the chin, and the gear (a
belt, buckled straps down and round the thighs, a cargo pocket, a chain over the hip, a band round each
wrist and a watch); it also wears the SHADOW OPS gloves (char_config.SHARED_PARTS), with a texture of
its own.

How: every mesh is baked into a UV-space G-buffer (for each texel the triangle's rest-pose position
and normal, its UV island, its bone weights; padded past the islands' borders so mipmaps never bleed
black). The jacket's cut edges are found on the mesh (its open edges are the inner ends of the
facings stage B turns inside; the edge one sees is the ring of vertices next to them) and every
texel knows its 3D distance to them: the piping on the zip edges, the ribbed hem and cuffs follow
them. The motifs are drawn by 3D position, so they run on across UV seams and islands without a
break: the tee's big wolf head (the game's own wolf mark from tools/media/make_icon.py drawn as neon
line art) reads the right way round from the front, the back wolf from behind; nothing is mirrored
or stretched. The gear is painted by the UV rectangles stage B laid it out in (CFG.WOLF_GEAR_UV).

Writes into assets/character/ (with Godot .import settings like the other outfits' textures:
lossless, mipmaps):
  character_wolf_Jacket.jpg      1024  the jacket and the hood (one atlas: stage B packs both)
  character_wolf_Jacket_glow.png 1024  their glow (emission mask, the neon blue: grey = strength)
  character_wolf_Tee.jpg          512  the tee: the big wolf head, the white undershirt, a chain
  character_wolf_Tee_glow.png     512
  character_wolf_Gear.jpg         512  belt and buckle, straps and their buckles, the thigh straps,
                                       the cargo pocket, chain, wrist bands, watch
  character_wolf_Gear_glow.png    512
  character_wolf_Joggers.jpg     1024  cargo joggers: cargo pockets, knee seams, ribbed cuffs
  character_wolf_Joggers_glow.png 1024
  character_wolf_Mask.jpg         256  the face mask: a centre seam, a zigzag grin of fangs in neon
  character_wolf_Mask_glow.png    256
  character_wolf_Gloves.png       512  fingerless gloves (alpha cuts the fingers free)
  character_wolf_Gloves_glow.png  512
  character_wolf_Shoes.jpg        512  black and white high-tops, lit soles
  character_wolf_Shoes_glow.png   512
and adds (or replaces) the "wolf" bundle in assets/character/manifest.json: its meshes, the body
parts it hides (char_config.BUNDLE_HIDE), and "skins": the textures that replace each mesh's own
while it is worn (read by scripts/character_model.gd). The lobby's aura art (the flame wolf head) is
made by tools/media/make_aura.py.

usage: python3 tools/character/make_wolf_bundle.py [--out DIR] [--preview DIR]
  --out DIR      write the textures there instead of assets/character (the manifest is left alone)
  --preview DIR  also write UV-layout previews for checking
Needs numpy, Pillow and scipy (as tools/media/make_icon.py). Deterministic."""
from __future__ import annotations

import io
import json
import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(ROOT, "tools", "media"))
from gltf_read import Glb  # noqa: E402
import char_config as CFG  # noqa: E402  (BUNDLE_HIDE, WOLF_GEAR_UV)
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

# The bundle: the meshes it wears (its own and the SHADOW OPS gloves), the body parts it hides.
JACKET, TEE, HOOD, JOGGERS, SHOES, GEAR = ("Outfit_wolf_Jacket", "Outfit_wolf_Tee", "Outfit_wolf_Hood",
                                           "Outfit_wolf_Joggers", "Outfit_wolf_Shoes", "Outfit_wolf_Gear")
MASK, GLOVES = "Outfit_wolf_Mask", "Outfit_shadow_Gloves"
# The jacket covers the upper arms, the joggers the legs, the high-tops the feet; the sleeves are
# pushed up (the forearms show) and the gloves are fingerless, so the hands stay.
HIDE = CFG.BUNDLE_HIDE[BUNDLE]
# Where the pieces come from (MakeHuman community asset packs, all CC0), for the manifest's note.
SOURCES = ("toigo_fisherman_sweater and toigo_basic_tucked_t-shirt (by MRT, pack shirts01), shoes05 (MakeHuman "
           "system assets), donitz_monk_robe_hood_off (by Donitz, pack suits02), cortu_cargo_pants (by Cortu, pack "
           "pants01), joepal_medical_mouth_protection (by Joel Palmius, pack masks01: the mask's ear loops), "
           "toigo_gloves_short (by MargaretToigo, pack gloves01): all CC0 1.0, "
           "static.makehumancommunity.org/assets/assetpacks; the gear and the mask's front panel are made by stage B "
           "itself")

# Colours (sRGB 0..1). The blacks are lifted off pure black so the outfit still reads in a dim
# match; the neon is the game's cyan pushed to blue.
JACKET_BLACK = np.array([0.075, 0.078, 0.088])
TEE_BLACK = np.array([0.062, 0.064, 0.072])
JOGGER_BLACK = np.array([0.095, 0.098, 0.108])
RIB_BLACK = np.array([0.050, 0.052, 0.060])
WHITE = np.array([0.90, 0.91, 0.92])
SILVER = np.array([0.66, 0.68, 0.72])
NEON = np.array([0.20, 0.72, 1.00])        # the glow's colour in the albedo (the emission adds light)
NEON_CORE = np.array([0.78, 0.95, 1.00])   # the hot centre of a lit line
GUNMETAL = np.array([0.30, 0.32, 0.36])
EMBLEM_FILL = np.array([0.025, 0.06, 0.13])   # the wolves' dark navy ground

AX_X, AX_Y, AX_Z = np.eye(3)
# The tee's wolf head: centre (rest pose, m) and its box (the mark fills 91 % of it), between the
# open jacket's edges; the claw mark under it.
TEE_WOLF_C = np.array([0.0, 1.300, 0.16])
TEE_WOLF_BOX = 0.19
TEE_CLAW_C = np.array([0.0, 1.170, 0.16])
# The tee's black part ends at TEE_WHITE_Y: under it the white undershirt shows down to the belt.
TEE_WHITE_Y = 1.115
# The jacket's badges (centre x, y on the chest): the wolf on the left chest, the claw on the right.
BADGE_Y = 1.375
BADGE_X = 0.125
BADGE_SIZE = 0.052
# The joggers (rest pose heights, m): the cargo pockets' centre.
POCKET_Y = 0.70
# The high-tops: the padded white rim's lower edge (rest pose height, m); the joggers' cuffs
# (build_stage_b.CUFF_Z, 0.185) cover the shaft over it.
SHOE_RIM_Y = 0.165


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


# ---------------------------------------------------------------- the jacket and the hood (one atlas)

COLLAR_Y = 1.465                           # above it the jacket is its own ribbed collar (no facing)


def cut_edges(b):
    """The jacket's cut edges as one sees them, segments (k, 2, 3): stage B turned each cut edge in as
    a facing, so the mesh's open edges are the facings' inner ends, and the edge one sees is the ring
    of vertices next to them. Also the open edges themselves (the collar's rim has no facing)."""
    wid, edges = _open_edges(b)
    bnd = {k for e in edges for k in e}
    pos = {}
    for i, w in enumerate(wid):
        pos.setdefault(int(w), b.P[i])
    adj, pairs = {}, set()
    for f in b.F:
        for u, v in ((f[0], f[1]), (f[1], f[2]), (f[2], f[0])):
            wu, wv = int(wid[u]), int(wid[v])
            if wu == wv:
                continue
            adj.setdefault(wu, set()).add(wv)
            adj.setdefault(wv, set()).add(wu)
            pairs.add((min(wu, wv), max(wu, wv)))
    near = {w for k in bnd for w in adj.get(k, ()) if w not in bnd}
    seen = np.array([[pos[u], pos[v]] for u, v in pairs if u in near and v in near])
    opened = np.array([[pos[int(u)], pos[int(v)]] for u, v in edges])
    return seen, opened


def segment_distance_2d(xy, a, b):
    """Distance (m) of points xy (..., 2) to the segment a-b in their plane."""
    ab = np.asarray(b, float) - a
    t = np.clip(((xy - a) @ ab) / max(ab @ ab, 1e-12), 0, 1)
    return np.linalg.norm(xy - (a + t[..., None] * ab), axis=-1)


def claw_art(res, line=0.07):
    """Our claw badge: a rounded square outline and three slanted claw marks (unit box, y down)."""
    S = res * 4
    im = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(im)
    w = int(line * S)
    d.rounded_rectangle([w * 0.6, w * 0.6, S - w * 0.6, S - w * 0.6], radius=int(S * 0.2), outline=255, width=w)
    for k in (-1, 0, 1):
        x0 = 0.5 + k * 0.17
        d.line([(S * (x0 + 0.09), S * 0.24), (S * (x0 - 0.09), S * 0.76)], fill=255, width=int(w * 1.1))
    return np.asarray(im.resize((res, res), Image.LANCZOS), float) / 255.0


def paint_jacket(glb, heads, S):
    """Black leather-look zip jacket: neon piping on the zip edges with silver teeth beside it, a ribbed
    hem with two lit lines and a lit tab, ribbed cuffs on the pushed-up sleeves, two lit stripes down
    each upper sleeve, lit welt pockets, a wolf badge on the left chest and a claw badge on the right,
    small chains hanging at the collar, the big wolf on the back, a ribbed collar with a lit rim."""
    b = Bake(glb, JACKET, S)
    seen, opened = cut_edges(b)
    mid = seen.mean(1)
    body = np.abs(mid[:, 0]) <= 0.3
    hem_y = seen[body][:, :, 1].min()
    cuffs = seen[~body]
    hem = seen[body & (seen[:, :, 1].max(1) < hem_y + 0.025)]
    zips = seen[body & (seen[:, :, 1].max(1) >= hem_y + 0.025) & (mid[:, 1] < COLLAR_Y) & (mid[:, 2] > 0)]
    rim = opened[opened.mean(1)[:, 1] > COLLAR_Y]
    d_hem, d_zip, d_cuff, d_rim = (b.edge_distance(e) for e in (hem, zips, cuffs, rim))
    x, y, z = b.pos[..., 0], b.pos[..., 1], b.pos[..., 2]
    sleeve = b.bone_weight(lambda n: n.startswith(("upperarm", "lowerarm"))) > 0.5
    collar = y > COLLAR_Y
    front = (z > 0.02) & ~sleeve
    col = np.empty((S, S, 3))
    col[:] = JACKET_BLACK
    col *= ((0.84 + 0.3 * noise(S, 80, 62, 3)) * (0.94 + 0.12 * noise(S, 3, 61, 2)))[..., None]
    glow = np.zeros((S, S))
    st = stitches(b, b.inside, 3.0, 3.0)
    col = col * (1 + 0.8 * np.clip(st, 0, 1) * ~collar)[..., None]

    def lit(mask, strength=1.0, colour=NEON):
        nonlocal col, glow
        col = blend(col, colour, mask)
        glow = np.maximum(glow, np.clip(mask, 0, 1) * strength)

    # the ribbed hem: a lit line along its top and its edge, a lit tab with two studs (right front)
    band = smooth_band(d_hem, -1, 0.038, 0.002) * ~sleeve
    col = blend(col, RIB_BLACK * rib(b, x + z, 0.0055, 0.22)[..., None], band)
    lit((smooth_band(d_hem, 0.0, 0.0035, 0.0012) + smooth_band(d_hem, 0.031, 0.036, 0.0012)) * ~sleeve)
    tab = (np.abs(x + 0.115) < 0.021) & (d_hem < 0.03) & front
    tab_in = (np.abs(x + 0.115) < 0.016) & (d_hem < 0.025) & (d_hem > 0.005) & front
    col = blend(col, RIB_BLACK * 0.8, tab)
    lit(tab & ~tab_in, 0.9)
    for sx in (-0.123, -0.107):
        col = blend(col, SILVER, front & (np.hypot(x - sx, d_hem - 0.015) < 0.0032))
    # the zip edges: the piping, the teeth beside it
    zip_on = (y > hem_y + 0.035) & ~collar
    lit(smooth_band(d_zip, -1, 0.0065, 0.0012) * zip_on)
    teeth = (np.sin(y / 0.0052 * 2 * np.pi) > 0.0) & (d_zip > 0.0075) & (d_zip < 0.0105) & zip_on
    col = blend(col, SILVER * 0.85, teeth)
    # small chains hanging at the collar on both fronts, a tab at their end
    chain_y = (y < COLLAR_Y - 0.005) & (y > 1.365)
    links = (np.sin((y - 1.365) / 0.0068 * 2 * np.pi) > -0.35)
    col = blend(col, SILVER, chain_y & links & (np.abs(d_zip - 0.0175) < 0.0016) & front)
    col = blend(col, SILVER * 0.9, (y < 1.368) & (y > 1.338) & (np.abs(d_zip - 0.0175) < 0.0052) & front)
    # the cuffs of the pushed-up sleeves: ribbed, lit at the edge and along the top
    cband = smooth_band(d_cuff, -1, 0.034, 0.002) * sleeve
    col = blend(col, RIB_BLACK * rib(b, y + z, 0.005, 0.22)[..., None], cband)
    lit((smooth_band(d_cuff, 0.0, 0.0035, 0.0012) + smooth_band(d_cuff, 0.029, 0.034, 0.0012)) * sleeve)
    # two lit stripes down the outer side of each upper sleeve, shoulder to elbow
    for side in (1, -1):
        sh = heads["upperarm_l" if side > 0 else "upperarm_r"]
        el = heads["lowerarm_l" if side > 0 else "lowerarm_r"]
        ax = (el - sh) / np.linalg.norm(el - sh)
        out = np.cross(ax, AX_Z) * -side
        out /= np.linalg.norm(out)
        rel = b.pos - sh
        t = rel @ ax
        radial = rel - t[..., None] * ax
        r = np.linalg.norm(radial, axis=-1)
        ang = np.arccos(np.clip((radial / np.maximum(r, 1e-9)[..., None]) @ out, -1, 1))
        on = (t > 0.03) & (t < np.linalg.norm(el - sh) - 0.01) & sleeve & (side * x > 0)
        lit(smooth_band(ang * r, 0.0045, 0.0085, 0.0012) * on)
    # lit welt pockets, slanted, on the lower fronts
    for side in (1, -1):
        dw = segment_distance_2d(b.pos[..., :2], np.array([side * 0.158, 1.088]), np.array([side * 0.128, 1.192]))
        lit(smooth_band(dw, -1, 0.0032, 0.001) * (side * x > 0) * (z > 0.0) * (b.nrm[..., 2] > 0.15) * ~sleeve)
    # the badges: the wolf on the left chest, the claw on the right
    lines, fill, eyes = wolf_art(256, line=0.055, facet_lines=False)
    u, v, ok = project(b, np.array([BADGE_X, BADGE_Y, 0.15]), AX_X, AX_Y, AX_Z, BADGE_SIZE, BADGE_SIZE, 0.3)
    ok &= front & (x > 0.06)
    col = blend(col, EMBLEM_FILL, sample(fill, u, v) * ok * 0.9)
    lit(np.maximum(sample(lines, u, v), sample(eyes, u, v)) * ok)
    claw = claw_art(256)
    u, v, ok = project(b, np.array([-BADGE_X, BADGE_Y, 0.15]), AX_X, AX_Y, AX_Z, BADGE_SIZE * 0.85,
                       BADGE_SIZE * 0.85, 0.3)
    ok &= front & (x < -0.06)
    lit(sample(claw, u, v) * ok)
    # the big wolf on the back, the right way round for a viewer behind (right = -x)
    lines, fill, eyes = wolf_art(768)
    u, v, ok = project(b, np.array([0.0, 1.27, -0.12]), -AX_X, AX_Y, -AX_Z, 0.25, 0.25, 0.3)
    ok &= (z < 0.0) & ~sleeve & ~collar
    col = blend(col, EMBLEM_FILL, sample(fill, u, v) * ok * 0.75)
    lit(sample(lines, u, v) * ok, 0.9)
    lit(np.clip(sample(eyes, u, v) * ok * 1.2, 0, 1), 1.0, NEON_CORE)
    # the collar: ribbed black, its rim lit
    col = np.where(collar[..., None], RIB_BLACK * rib(b, x + z, 0.005, 0.2)[..., None] * 1.15, col)
    lit(smooth_band(d_rim, -1, 0.004, 0.0012) * collar)
    glow = np.maximum(glow, ndimage.gaussian_filter(glow, 1.2) * 0.6)
    return b, col, glow


def paint_hood(glb, heads, S):
    """The hood lying behind the neck: black cloth, a dark lining, its rim piped in neon. The rim is
    the hood's top edge all round the neck (the crumpled cloth has folds everywhere, so the rim is
    found by place: at each angle round the neck, the hood's highest points)."""
    b = Bake(glb, HOOD, S)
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


def paint_jacket_atlas(glb, heads):
    """The jacket's and the hood's texture: each texel from the piece whose UV island it is in; in the
    gutters between islands, from the nearer piece's padding."""
    S = 1024
    bj, cj, gj = paint_jacket(glb, heads, S)
    bh, ch, gh = paint_hood(glb, heads, S)
    use_hood = ndimage.distance_transform_edt(~bh.inside) < ndimage.distance_transform_edt(~bj.inside)
    return bj, np.where(use_hood[..., None], ch, cj), np.where(use_hood, gh, gj)


# ---------------------------------------------------------------- the tee

def paint_tee(glb):
    """Black jersey with the big wolf head (the game's wolf mark in neon lines, its eyes lit) and a
    claw mark under it; under the tee's own hem the white undershirt, down to the belt; a thin silver
    chain round the neck with a fang pendant."""
    S = 512
    b = Bake(glb, TEE, S, pad=6)
    x, y, z = b.pos[..., 0], b.pos[..., 1], b.pos[..., 2]
    col = np.empty((S, S, 3))
    col[:] = TEE_BLACK
    col *= (0.9 + 0.18 * noise(S, 6, 71, 2))[..., None]
    glow = np.zeros((S, S))
    # the white undershirt under the black tee's hem (a straight hem, level all round), the hem's
    # shadow on it
    hem = np.full_like(y, TEE_WHITE_Y)
    white = smooth_band(hem - y, 0.0, 1.0, 0.0015)
    col = blend(col, WHITE * (0.93 + 0.07 * noise(S, 4, 72, 2))[..., None], white)
    col = col * (1 - 0.45 * smooth_band(hem - y, 0.0, 0.007, 0.003))[..., None]
    front = (z > 0.02) & (b.nrm[..., 2] > 0.2)
    # the wolf head
    lines, fill, eyes = wolf_art(768, line=0.03)
    u, v, ok = project(b, TEE_WOLF_C, AX_X, AX_Y, AX_Z, TEE_WOLF_BOX, TEE_WOLF_BOX, 0.3)
    ok &= front
    ln, fl, ey = (sample(a, u, v) * ok for a in (lines, fill, eyes))
    col = blend(col, EMBLEM_FILL, fl * 0.85)
    col = blend(col, NEON, ln)
    col = blend(col, NEON_CORE, np.clip(ey * 1.2, 0, 1))
    glow = np.maximum.reduce([glow, ln, ey, fl * 0.1])
    # the claw mark under it
    claw = claw_art(256)
    u, v, ok = project(b, TEE_CLAW_C, AX_X, AX_Y, AX_Z, 0.05, 0.05, 0.3)
    cl = sample(claw, u, v) * ok * front
    col = blend(col, NEON, cl)
    glow = np.maximum(glow, cl * 0.9)
    # the chain round the neck and its fang pendant
    yc = 1.418 + 0.088 * (x / 0.062) ** 2
    near = front & (np.abs(x) < 0.064)
    k = np.floor(x / 0.0045)
    link = near & (np.abs(y - yc) < np.where(k % 2 == 0, 0.0017, 0.0010))
    col = blend(col, TEE_BLACK * 0.4, near & (np.abs(y - yc + 0.0025) < 0.0015))      # its shadow
    col = blend(col, SILVER * (1.0 + 0.25 * np.sin(x / 0.0045 * np.pi))[..., None], link)
    fang = front & (np.abs(x) < 0.0075 * np.clip((y - 1.392) / 0.026, 0, 1)) & (y < 1.418) & (y > 1.392)
    col = blend(col, SILVER * 1.1, fang)
    col = blend(col, NEON, front & (np.hypot(x, y - 1.411) < 0.0022))
    glow = np.maximum(glow, front & (np.hypot(x, y - 1.411) < 0.0022))
    st = stitches(b, b.inside, 2.5, 2.5)
    col = col * (1 + 0.5 * np.clip(st, 0, 1))[..., None]
    glow = np.maximum(glow, ndimage.gaussian_filter(glow.astype(float), 1.0) * 0.6)
    return b, col, glow


# ---------------------------------------------------------------- the gear

def paint_gear():
    """The gear's texture, by the UV rectangles stage B laid its parts out in (CFG.WOLF_GEAR_UV)."""
    S = 512
    col = np.zeros((S, S, 3))
    glow = np.zeros((S, S))
    used = np.zeros((S, S), bool)
    rows, cols_ = np.mgrid[0:S, 0:S]
    v_img = 1.0 - (rows + 0.5) / S
    u_img = (cols_ + 0.5) / S

    def rect(name):
        u0, v0, u1, v1 = CFG.WOLF_GEAR_UV[name]
        m = (u_img >= u0) & (u_img <= u1) & (v_img >= v0) & (v_img <= v1)
        return m, (u_img - u0) / (u1 - u0), (v_img - v0) / (v1 - v0), (u1 - u0, v1 - v0)

    def put(m, c, g=0.0):
        nonlocal col, glow, used
        col = np.where(m[..., None], c, col)
        glow = np.where(m, g, glow)
        used |= m

    grain = (0.9 + 0.2 * noise(S, 3, 81, 2))[..., None]
    # the belt: black leather, stitched along both edges, three holes behind the buckle
    m, uu, vv, (du, dv) = rect("belt")
    c = np.empty((S, S, 3))
    c[:] = np.array([0.055, 0.057, 0.064])
    c = c * grain
    stitch = ((np.abs(vv - 0.16) < 0.04) | (np.abs(vv - 0.84) < 0.04)) & (np.sin(uu * 240 * np.pi) > 0)
    c = blend(c, np.array([0.30, 0.31, 0.34]), stitch)
    for hu in (0.955, 0.972, 0.989):
        c = blend(c, np.array([0.01, 0.01, 0.012]), (np.abs(uu - hu) < 0.0035) & (np.abs(vv - 0.5) < 0.13))
    put(m, c)
    m, uu, vv, _ = rect("belt_edge")
    put(m, np.array([0.04, 0.042, 0.048]))
    # the buckle: a silver frame, black inside, our wolf mark lit
    m, uu, vv, _ = rect("buckle")
    frame = (np.minimum.reduce([uu, 1 - uu, vv, 1 - vv]) < 0.14)
    lines, fill, eyes = wolf_art(256, line=0.06, facet_lines=False)
    au, av = (uu - 0.5) / 0.62 + 0.5, (0.5 - vv) / 0.62 + 0.5
    mark = np.maximum(sample(lines, au, av), sample(eyes, au, av)) * (~frame)
    c = np.where(frame[..., None], SILVER * (0.9 + 0.2 * vv)[..., None], np.array([0.03, 0.032, 0.036]))
    c = blend(c, NEON, mark)
    put(m, c, 0.0)
    glow = np.where(m, mark, glow)
    m, _, vv, _ = rect("buckle_side")
    put(m, GUNMETAL * 1.2)
    # the wrist bands: black, a lit stripe round the middle in segments
    for side in ("l", "r"):
        m, uu, vv, _ = rect("band_" + side)
        seg = (np.abs(vv - 0.5) < 0.2) & (((uu * 14) % 1.0) < 0.86)
        c = np.empty((S, S, 3))
        c[:] = np.array([0.04, 0.042, 0.048])
        c = blend(c, NEON * 0.9 + NEON_CORE * 0.1, seg)
        put(m, c)
        glow = np.where(m, seg * 1.0, glow)
    m, _, _, _ = rect("band_edge")
    put(m, np.array([0.05, 0.052, 0.058]))
    # the watch: a silver bezel, a lit ring, two hands
    m, uu, vv, _ = rect("watch")
    r = np.hypot(uu - 0.5, vv - 0.5)
    c = np.empty((S, S, 3))
    c[:] = np.array([0.03, 0.032, 0.036])
    c = blend(c, SILVER * 0.8, (r > 0.40) & (r < 0.5))
    ring = (r > 0.31) & (r < 0.37)
    c = blend(c, NEON, ring)
    hands = ((np.abs(uu - 0.5) < 0.03) & (vv > 0.5) & (vv < 0.78)) | ((np.abs(vv - 0.5) < 0.03) & (uu > 0.5) & (uu < 0.7))
    c = blend(c, NEON_CORE, hands)
    put(m, c)
    glow = np.where(m, ring * 1.0 + hands * 0.8, glow)
    m, _, _, _ = rect("watch_side")
    put(m, GUNMETAL)
    # the straps (their rectangle holds STRAP_V_LEN m of strap, v0 at the free end): black webbing,
    # a metal tip; the wide one studded between lit edges, the tab with one lit line down its middle,
    # the long ones lit along both edges
    for k, look in enumerate(("studs", "line", "edges")):
        m, uu, vv, (du, dv) = rect("strap%d" % k)
        c = np.empty((S, S, 3))
        c[:] = RIB_BLACK * 1.25
        c = c * (1 + 0.12 * np.sin(vv * 160 * np.pi))[..., None]
        if look == "line":
            lit = np.abs(uu - 0.5) < 0.09
        else:
            lit = (np.abs(uu - 0.12) < 0.07) | (np.abs(uu - 0.88) < 0.07)
        c = blend(c, NEON, lit)
        studs = np.zeros_like(uu, bool)
        if look == "studs":
            for sv in np.arange(0.07, 1.0, 0.075):
                studs |= np.hypot((uu - 0.5) * du, (vv - sv) * dv) < 0.0105
            c = blend(c, NEON_CORE * 0.7 + NEON * 0.3, studs)
        tip = vv < 0.035
        c = blend(c, SILVER * 0.85, tip)
        put(m, c)
        glow = np.where(m, np.maximum(lit * 0.95, studs * 1.0) * ~tip, glow)
    # the straps round the left thigh: webbing with a lit line round the middle
    m, uu, vv, _ = rect("legband")
    c = np.empty((S, S, 3))
    c[:] = RIB_BLACK * 1.25
    lit = np.abs(vv - 0.5) < 0.16
    c = blend(c, NEON, lit)
    put(m, c)
    glow = np.where(m, lit * 0.9, glow)
    # the strap buckles: a silver frame round a lit bar
    m, uu, vv, _ = rect("sbuckle")
    frame = np.minimum.reduce([uu, 1 - uu, vv, 1 - vv]) < 0.2
    bar = (np.abs(vv - 0.5) < 0.12) & (np.abs(uu - 0.5) < 0.3)
    c = np.where(frame[..., None], SILVER * (0.85 + 0.25 * vv)[..., None], np.array([0.03, 0.032, 0.036]))
    c = blend(c, NEON_CORE * 0.4 + NEON * 0.6, bar)
    put(m, c)
    glow = np.where(m, bar * 0.9, glow)
    m, _, _, _ = rect("metal")
    put(m, GUNMETAL * 1.3)
    # the cargo pocket: the joggers' black, stitched round, a small lit tag; its flap stitched, lit
    # along its lower edge, a silver snap
    for part in ("pocket", "flap"):
        m, uu, vv, (du, dv) = rect(part)
        c = np.empty((S, S, 3))
        c[:] = JOGGER_BLACK * 0.92
        c = c * grain
        inset = np.minimum(np.minimum(uu, 1 - uu) * du, np.minimum(vv, 1 - vv) * dv)
        st = (np.abs(inset - 0.012) < 0.0025) & (np.sin((uu * du + vv * dv) * 900) > 0)
        c = blend(c, np.array([0.34, 0.35, 0.38]), st)
        g_ = np.zeros_like(uu)
        if part == "pocket":
            tag = (np.abs(uu - 0.3) < 0.14) & (np.abs(vv - 0.72) < 0.05)
            c = blend(c, NEON, tag)
            g_ = tag * 1.0
        else:
            lit = (vv > 0.1) & (vv < 0.2) & (uu > 0.06) & (uu < 0.94)
            snap = np.hypot((uu - 0.5) * du, (vv - 0.48) * dv) < 0.016
            c = blend(c, NEON, lit)
            c = blend(c, SILVER, snap)
            g_ = lit * 0.95
        put(m, c)
        glow = np.where(m, g_, glow)
    m, _, _, _ = rect("pocket_side")
    put(m, JOGGER_BLACK * 0.6)
    # the chain: silver links, round and flat in turn
    m, uu, vv, (du, dv) = rect("chain")
    n_links = 30
    t = vv * n_links
    k_ = np.floor(t)
    f = t - k_
    ring_ = np.where(k_ % 2 == 0, np.abs(np.sin(f * np.pi)) > 0.35, np.abs(uu - 0.5) < 0.5)
    c = np.where(ring_[..., None], SILVER * (0.75 + 0.35 * np.abs(np.sin(uu * 4 * np.pi)))[..., None],
                 np.array([0.12, 0.125, 0.135]))
    put(m, c)
    # the gutters: each texel outside the parts takes its nearest part's colour (no black at mip levels)
    _, (iy, ix) = ndimage.distance_transform_edt(~used, return_indices=True)
    col = col[iy, ix]
    glow = glow[iy, ix]
    glow = np.maximum(glow, ndimage.gaussian_filter(glow, 1.0) * 0.5)
    return col, glow


# ---------------------------------------------------------------- the joggers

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
    """Black cargo joggers (the cargo pants eased at the thighs and tapered by the pipeline; the
    straps, the belt and the chain are the gear's): ribbed cuffs gathered on the high-tops with a lit
    ring, knee seams, a cargo pocket with its flap on each outer thigh, stitched back pockets. The two
    legs share one texture (the pants' UVs are mirrored), so every motif is on both legs."""
    S = 1024
    b = Bake(glb, JOGGERS, S)
    cuffs = pick(boundary_segments(b), lambda a, bb, i: max(a[1], bb[1]) < 0.3)
    d_ankle = b.edge_distance(cuffs)
    leg_side = np.where(b.cov, np.sign(b.pos[..., 0]), 0)
    m_legs = leg_side != 0
    grain = luminance_detail(glb.image("shadow_Pants"), S, 0.5)
    col = np.empty((S, S, 3))
    col[:] = JOGGER_BLACK
    col *= ((0.84 + 0.22 * noise(S, 70, 22, 3) + 0.08 * noise(S, 5, 21, 2)) * grain)[..., None]
    glow = np.zeros((S, S))
    x, y, z = b.pos[..., 0], b.pos[..., 1], b.pos[..., 2]
    # the cuffs: a ribbed band gathered on the shoes (it folds inside at the bottom), a lit ring
    cuff = smooth_band(d_ankle, -1, 0.055, 0.004)
    col = blend(col, RIB_BLACK * rib(b, x + z, 0.005, 0.22)[..., None], cuff)
    ring = smooth_band(d_ankle, 0.052, 0.058, 0.0016)
    col = blend(col, NEON, ring)
    glow = np.maximum(glow, ring * 0.9)
    # the gathers over the cuff: soft folds
    gath = smooth_band(d_ankle, 0.055, 0.11, 0.01) * (1 + 0.5 * np.sin((x + z) / 0.012 * 2 * np.pi))
    col = col * (1 - 0.12 * np.clip(gath, 0, 1.5))[..., None]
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


# ---------------------------------------------------------------- the mask

# NIGHT ALPHA's own mask (stage B: a fitted panel from the nose bridge to under the chin, its middle
# a seam; the ear loops in a strip under the panel's UVs): the art's box on its front (rest pose,
# glTF: centre, width = height, m), the grin across its lower half.
MASK_ART_C = np.array([0.0, 1.595, 0.17])
MASK_ART_SIZE = 0.15


def paint_mask(glb):
    """Black cloth, its centre seam stitched; a grin of fangs in neon across the lower half (over the
    mouth); the ear loops plain black."""
    S = 256
    b = Bake(glb, MASK, S, pad=6)
    col = np.zeros((S, S, 3))
    col[:] = np.array([0.05, 0.052, 0.06])
    col *= (0.9 + 0.2 * noise(S, 4, 31, 2))[..., None]
    x = b.pos[..., 0]
    front = b.cov & (b.pos[..., 2] > 0.06)
    # the seam down the middle: a dark fold with a stitched highlight each side
    col = col * (1 - 0.45 * np.clip(1 - np.abs(x) / 0.0012, 0, 1) * front)[..., None]
    stitch = front & (np.abs(np.abs(x) - 0.0032) < 0.0007) & (np.sin(b.pos[..., 1] / 0.004 * 2 * np.pi) > 0)
    col = col * (1 + 0.9 * stitch)[..., None]
    art = mask_art(512)
    u, v, ok = project(b, MASK_ART_C, AX_X, AX_Y, AX_Z, MASK_ART_SIZE, MASK_ART_SIZE, 0.05)
    ln = sample(art, u, v) * ok * front
    col = blend(col, NEON, ln)
    col = blend(col, NEON_CORE, np.clip(ln * 1.6 - 0.9, 0, 1))
    glow = np.maximum(ln, ndimage.gaussian_filter(ln, 1.0) * 0.6)
    return b, col, glow


def mask_art(res):
    """Our grin of fangs: a wide smile (its corners turned up) outlined in neon, a zigzag of sharp
    teeth from corner to corner between its lips, the two canines longest. Unit box over the mask's
    front (MASK_ART_C, MASK_ART_SIZE), u across from his right, v down: the mouth's middle at v 0.6
    (rest height 1.58 m)."""
    S = res * 4
    im = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(im)

    def p(x, y):
        return (x * S, y * S)
    w = int(0.028 * S)
    us = np.linspace(0.13, 0.87, 41)
    t = (us - 0.5) / 0.37                                   # -1..1 across
    upper = 0.47 + 0.05 * (1 - t * t)                       # the upper lip: its corners up
    lower = 0.47 + 0.23 * (1 - t * t) ** 0.8                # the lower lip: a deep smile
    d.line([p(u, v) for u, v in zip(us, upper)], fill=255, width=w, joint="curve")
    d.line([p(u, v) for u, v in zip(us, lower)], fill=255, width=w, joint="curve")
    # the teeth: from the corners, alternately down from the upper lip and up from the lower one
    tips = np.linspace(0.13, 0.87, 10)
    zz = []
    for k, u in enumerate(tips):
        tt = (u - 0.5) / 0.37
        up_v = 0.47 + 0.05 * (1 - tt * tt)
        lo_v = 0.47 + 0.23 * (1 - tt * tt) ** 0.8
        zz.append(p(u, up_v if k % 2 == 0 else lo_v))
    d.line(zz, fill=255, width=int(w * 0.85), joint="curve")
    for k in (3, 6):                                         # the canines: filled fangs from the upper lip
        u = (tips[k - 1] + tips[k]) / 2
        tt = (u - 0.5) / 0.37
        top = 0.47 + 0.05 * (1 - tt * tt)
        d.polygon([p(u - 0.035, top), p(u + 0.035, top), p(u, top + 0.15)], fill=255)
    for q in (0.13, 0.87):
        r = w / S * 0.5
        d.ellipse([p(q - r, 0.47 - r), p(q + r, 0.47 + r)], fill=255)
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
    # the cuff (under the gear's wrist band) ribbed; on the back of each hand a lit hexagon, a lit
    # line over the knuckles (the back of the hand: away from the palm, palm = the hand's axis x its
    # thumb side for the left hand)
    glow = np.zeros((S, S))
    for side, sfx in ((1, "l"), (-1, "r")):
        h, f = heads["hand_" + sfx], heads["lowerarm_" + sfx]
        ax = (h - f) / np.linalg.norm(h - f)
        t = (b.pos - h) @ ax                 # metres past the wrist toward the fingers
        on = b.cov & (side * b.pos[..., 0] > 0)
        col = blend(col, RIB_BLACK, on & (t < 0.024))
        mid = heads["middle_01_" + sfx]
        a_h = (mid - h) / np.linalg.norm(mid - h)
        thumb_side = heads["index_01_" + sfx] - heads["pinky_01_" + sfx]
        palm = np.cross(a_h, thumb_side / np.linalg.norm(thumb_side)) * side
        back = -palm - a_h * float(-palm @ a_h)
        back /= np.linalg.norm(back)
        across = np.cross(back, a_h)
        c = h + a_h * 0.045
        rel = b.pos - c
        pu, pv = rel @ across, rel @ a_h
        top = on & ((b.nrm @ back) > 0.35) & ((rel @ back) > -0.01)
        hexd = np.maximum.reduce([np.abs(pu) * 0.866 + np.abs(pv) * 0.5, np.abs(pv)])
        hexl = top & (np.abs(hexd - 0.0105) < 0.0018)
        col = blend(col, NEON, hexl)
        knuck = top & (np.abs(pv - 0.072) < 0.0022) & (np.abs(pu) < 0.03)
        col = blend(col, NEON, knuck)
        glow = np.maximum(glow, np.maximum(hexl, knuck) * 1.0)
    glow = np.maximum(glow, ndimage.gaussian_filter(glow, 1.0) * 0.6)
    return b, col, glow, alpha


def paint_shoes(glb):
    """Black high-tops with white accents as in the concept (the sneakers' sock grown by the pipeline
    into a padded shaft flush with the shoe's collar; the joggers' cuffs gathered on its top): a
    black toe box, vamp, sides and shaft; round the shaft's top, just under the cuffs, a padded white
    rim (SHOE_RIM_Y up) with a lit seam under it; a white panel low on the foot's back half, round the
    heel (our own cut: its front edge slanted back with two fang notches, its top rising toward the
    heel), a black heel tab on it; white laces criss-crossed between silver eyelets on a black tongue
    up the front; on
    each outer ankle a black disc with the game's wolf mark in neon (the mark faces front, so it reads
    the same on both feet, whose UVs are mirrored); a thick white midsole over a sole lit blue all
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
    # the white panel low on the foot's back half, round the heel (our own cut: its front edge slanted
    # back with two fang notches, its top rising toward the heel, under the shoe's own collar), its
    # edges stitched; a black heel tab on it
    notch = 0.007 * np.abs(((y - 0.046) / 0.022) % 1.0 - 0.5) * 2
    z_front = 0.085 - (y - 0.04) * 0.55 - notch                   # its front edge, slanted back
    y_top = 0.07 + np.clip(0.05 - z, 0.0, 0.12) * 0.16            # its top edge, rising toward the heel
    panel = (y > 0.04) & (y < y_top) & (z < z_front)
    col = blend(col, white, panel)
    edge = (y > 0.04) & (((np.abs(z - z_front) < 0.0018) & (y < y_top)) | ((np.abs(y - y_top) < 0.0015) & (z < z_front)))
    col = col * (1 - 0.35 * edge)[..., None]
    col = blend(col, black * base[..., None], (nz < -0.5) & (y < 0.105) & (y > 0.04) & (np.abs(x - cx) < 0.01))
    # the tongue up the front of the foot and the shaft, laces criss-crossed between eyelets (up to
    # the rim)
    u = (x - cx) / 0.013                                          # across the lacing, eyelets at +-1.2
    v = (y - 0.072) / 0.0125                                      # up it, an eyelet row per unit
    front = (nz > 0.35) & (y > 0.068) & (y < SHOE_RIM_Y)
    col = blend(col, np.array([0.045, 0.047, 0.054]) * base[..., None], front & (np.abs(u) < 1.45))
    col = col * (1 + 0.5 * (front & (np.abs(np.abs(u) - 1.45) < 0.08)))[..., None]   # the tongue's edge
    lace = np.zeros_like(u)
    for k_ in (1, -1):
        dv = np.abs(((v - (1 + k_ * u) / 2) + 0.5) % 1 - 0.5)
        lace = np.maximum(lace, np.clip(1 - dv / 0.14, 0, 1) * (np.abs(u) < 1.15))
    v_top = (SHOE_RIM_Y - 0.006 - 0.072) / 0.0125
    lace *= front & (v > 0.0) & (v < v_top)
    col = blend(col, WHITE * 0.95 * (0.82 + 0.18 * np.clip(lace * 1.6, 0, 1))[..., None], np.clip(lace * 2.2, 0, 1))
    eye_d = np.hypot((np.abs(u) - 1.2) * 0.013, (v - np.round(v)) * 0.0125)
    eyelets = front & (v > -0.2) & (v < v_top + 0.2) & (np.abs(u) < 1.4)
    col = blend(col, SILVER, eyelets & (eye_d < 0.0022) & (eye_d > 0.0009))
    # the padded white rim round the shaft's top (the cuffs cover it a little higher up; its lower
    # edge rolled, so shaded), the lit seam under it
    rim_ = smooth_band(y - SHOE_RIM_Y, 0.0, 1.0, 0.0012)
    roll = 0.8 + 0.2 * smooth_band(y - SHOE_RIM_Y, 0.004, 1.0, 0.003)
    col = blend(col, white * roll[..., None], rim_)
    seam = np.abs(y - SHOE_RIM_Y + 0.0035) < 0.0015
    col = blend(col, NEON, seam)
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
    # a thick white midsole over the sole lit blue, a dark outsole with lit tread
    midsole = (y <= 0.040) & (y > 0.0245)
    col = blend(col, WHITE * 0.95 * (0.9 + 0.1 * base)[..., None], midsole)
    mid = (y <= 0.0245) & (y > 0.005)
    lit = NEON * 0.85 + NEON_CORE * 0.15 * np.clip(1 - np.abs(y - 0.015) / 0.008, 0, 1)[..., None]
    col = blend(col, lit, mid)
    sole = y <= 0.005
    col = blend(col, np.array([0.06, 0.065, 0.075]), sole)
    tread = sole & (np.sin(z / 0.012 * 2 * np.pi) > 0.6)
    col = blend(col, NEON * 0.85, tread)
    glow = np.clip(np.maximum.reduce([mid * 1.0, tread * 0.7, disc_glow, seam * 0.8]), 0, 1)
    glow = np.maximum(glow, ndimage.gaussian_filter(glow, 1.0) * 0.6)
    return b, col, glow


# ---------------------------------------------------------------- manifest

def update_manifest(skins):
    path = os.path.join(CHAR, "manifest.json")
    m = json.load(open(path))
    tri = {x["name"]: x["triangles"] for x in m["meshes"]}
    meshes = [JACKET, TEE, HOOD, JOGGERS, SHOES, GEAR, MASK, GLOVES]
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
    note = ("NIGHT ALPHA (wolf) = its own pieces from the pipeline (stage B), as the owner's concept: the fisherman "
            "sweater made into a cropped zip jacket worn open (sleeves cut at mid-forearm and bunched, the body cut at "
            "the belt line, the front cut open, the cut edges turned in as facings), the tucked t-shirt under it "
            "(drawn down under the belt, what the jacket hides culled), the monk's hood lying off the head shortened "
            "and laid on the back, the cortu cargo pants tapered into joggers (their waistband cut under the belt, "
            "their cuffs gathered on the high-tops in fold rings), shoes05 with its sock widened into high-top "
            "shafts, a fitted mask made by stage B (a panel from the nose bridge to under the chin with a centre seam, "
            "on the NEON STRIKER mask's ear loops), and the gear made by stage B (belt and buckle, five straps down "
            "the thighs with their buckles, two round the left thigh, a cargo pocket with its flap, a chain, wrist "
            "bands, a watch); plus the SHADOW OPS gloves. Textures painted by tools/character/make_wolf_bundle.py: "
            "black jacket "
            "with neon piping, ribbed hem and cuffs, sleeve stripes, welt pockets, a wolf and a claw badge, the "
            "game's wolf mark on the back; the hood in the jacket's atlas, its rim piped; a black tee with the big "
            "wolf head, a claw mark, a white undershirt below and a chain with a fang; joggers with cargo pockets "
            "and lit cuffs; the gear's straps with lit edges, a lit line or studs, lit wrist bands; a mask with a "
            "zigzag grin of fangs; fingerless gloves (alpha) with lit hexagons; black high-tops with a padded white "
            "rim, white side panels and laces, a white midsole over lit soles; glow "
            "(emission) masks for the neon parts. Sources: " + SOURCES + ".")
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

    b, col, glow = paint_jacket_atlas(glb, heads)
    preview_layout(b, col, glow, "jacket_hood")
    put(JACKET, "Jacket", col, glow, roughness=0.55)
    skins[HOOD] = dict(skins[JACKET], roughness=0.7)          # (the same atlas)
    b, col, glow = paint_tee(glb)
    preview_layout(b, col, glow, "tee")
    put(TEE, "Tee", col, glow, roughness=0.8)
    col, glow = paint_gear()
    preview_layout(None, col, glow, "gear")
    put(GEAR, "Gear", col, glow, roughness=0.45)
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
