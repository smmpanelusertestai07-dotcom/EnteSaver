#!/usr/bin/env python3
"""Our own paint over the maps of the characters made in Meshy (assets/character/meshy/, made by
tools/character/meshy_fit.py), where Meshy copied what must not ship or left an artefact:
- MARKS: a sportswear brand's check on the shoes' side panels (NIGHT ALPHA's grey check and VOID
  PHANTOM's purple one on the white panels, both shoes, both sides). shoe_marks finds them as what a
  light side panel encloses, each shoe seen from either side (side_views); paint fills their texels
  with the panel around them (fill: a smooth fill from the panel's texels at the mark's edge), the
  normal and roughness maps too, so no outline is left in the light;
- PATCHES (per body): parts of a body painted over with the cloth around them: GOLD STRIKE's mirrored
  pseudo-letters down its left thigh (fill again, from the thigh's black round them) and the blurred
  picture on its left chest (a part of the map of its own: all of it, and the gutter round it, the
  colour of the jacket round it on the body). Each is a box on the map, the bones of the body part
  it is on (another part in the box is left alone) and the cloth's colour test.
The fitter runs it on every body it writes (meshy_fit.py), so a body fitted again keeps it; run
alone it paints the maps in place. A painted map has nothing left to paint: the same output every run.
Pure Python (numpy, Pillow, scipy).

usage: python3 tools/character/meshy_paint.py [KEY ...] [--check] [--dir DIR]
  KEY      the bodies (default: every body in DIR's manifest.json)
  --check  paint nothing: list the marks and patches left; exit 1 if there is one

The game's own test of the painted maps: tests/meshy_char_unit.gd (the marks' and the patches' texels).
"""
import argparse
import json
import os
import sys

import numpy as np
from PIL import Image
from scipy import ndimage
from scipy.spatial import cKDTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gltf_read import Glb  # noqa: E402

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
DIR = os.path.join(ROOT, "assets", "character", "meshy")

# --- the shoes' side panels
SHOES = (("foot_l", "ball_l"), ("foot_r", "ball_r"))
# A texel is on a side of a shoe when its normal faces that way this much (the x of the unit normal).
SIDE_FACING = 0.35
# The side view's grid (m) and how many cells a gap in it may be (the texels are 1 to 2 mm apart).
CELL_M = 0.002
GAP_CELLS = 2
MARGIN_CELLS = 6
# A light texel (the panel's white): bright and grey enough.
LIGHT_VALUE = 0.68
LIGHT_SAT = 0.28
# A mark: a part of the shoe that is not light, MARK_M2 big (m^2; the checks are 4 to 10 cm^2, the
# shoes' colour blocks 20 cm^2 and more), with light round most of it, split from the shoe's other
# colours where they meet at a thin neck: (an opening of so many cells, the share of light round the
# part it leaves). NIGHT ALPHA's grey checks touch the panel's edge at the tail (3 cells); VOID
# PHANTOM's purple ones come apart from the purple blocks at 2, where the blocks are 0.6 to 0.8 light
# round, the checks 0.87 and up.
MARK_M2 = (0.0003, 0.0015)
MARK_OPENINGS = ((3, 0.7), (2, 0.85))
# How far round a mark its paint reaches into the panel (cells: its soft edge), and how many texels
# more the normal and roughness maps are filled (the check's embossed outline).
MARK_GROW = 2
AUX_GROW = 2
# A grey mark (NIGHT ALPHA's: its median saturation at most GREY_SAT) also takes the cells of its own
# grey next to it, up to TAIL_CELLS away: the tail the opening cut off where it meets the panel's
# black edge (value from the mark's 5th percentile less TAIL_VALUE_DOWN up to TAIL_VALUE_MAX). And the
# texels up to MARK_TEXEL_GROW round a mark's that are neither light nor black (value over
# BLACK_VALUE) nor coloured join it: a view keeps one texel a cell, so its edge misses some.
GREY_SAT = 0.25
TAIL_CELLS = 10
TAIL_VALUE_DOWN = 0.04
TAIL_VALUE_MAX = 0.5
MARK_TEXEL_GROW = 2
BLACK_VALUE = 0.15
# Rounds of the fill (the widest mark is about 30 texels across).
FILL_ROUNDS = 300

# --- patches: body key -> [(what, the box on the map (x0, y0, x1, y1: texels of a PATCH_MAP map),
# the bones of the body part it is on (the texels of its triangles at least half on them), the
# cloth's colour test, how)]. The cloth test keeps a texel as it is when it passes: "dark" (value at
# most DARK_VALUE, a grey: max - min at most DARK_CHROMA; the letters' yellow halo is not). How:
# "in part" paints the texels in the box that fail the test, and PATCH_GROW texels round them (the
# halo), with the part's cloth round them (fill); "whole part" paints every texel of the part in the
# box, and the gutter up to GUTTER_PX round it that is nearer it than any other part (its padding: no
# old colour bleeds into the mipmaps), with the median colour of the cloth within AROUND_M of it on
# the body (other parts of the map: the part is the picture and nothing else).
DARK_VALUE = 0.24
DARK_CHROMA = 0.1
PATCH_MAP = 2048
PATCH_GROW = 3
GUTTER_PX = 8
AROUND_M = 0.03
PATCHES = {
    "yellow": [
        ("the mirrored pseudo-letters down the left thigh", (1362, 1362, 1449, 1485), ("thigh_l",), "dark", "in part"),
        ("the blurred picture on the left chest", (1765, 0, 1868, 68), ("spine_03", "clavicle_l", "upperarm_l"),
         "dark", "whole part"),
    ],
}


def unit_rows(v):
    return v / np.maximum(np.linalg.norm(v, axis=1, keepdims=True), 1e-12)


class Body:
    """A fitted body's mesh: positions (our rest pose), normals, UVs, triangles, skin weights by bone."""

    def __init__(self, pos, nor, uv, tris, joints, weights, names):
        self.pos = np.asarray(pos, np.float64)
        self.nor = unit_rows(np.asarray(nor, np.float64))
        self.uv = np.asarray(uv, np.float64)
        self.tris = np.asarray(tris, np.int64).reshape(-1, 3)
        joints = np.asarray(joints, np.int64)
        weights = np.asarray(weights, np.float64)
        self.w = np.zeros((len(self.pos), len(names)))
        for k in range(joints.shape[1]):
            np.add.at(self.w, (np.arange(len(self.pos)), joints[:, k]), weights[:, k])
        self.names = list(names)

    @classmethod
    def from_glb(cls, glb_path):
        g = Glb(glb_path)
        js = g.js
        prim = js["meshes"][0]["primitives"][0]
        at = prim["attributes"]
        return cls(g.accessor(at["POSITION"]), g.accessor(at["NORMAL"]), g.accessor(at["TEXCOORD_0"]),
                   g.accessor(prim["indices"]), g.accessor(at["JOINTS_0"]), g.accessor(at["WEIGHTS_0"]),
                   [js["nodes"][j]["name"] for j in js["skins"][0]["joints"]])

    def weight(self, bones):
        return self.w[:, [self.names.index(b) for b in bones]].sum(1)

    def texels(self, tri_sel, size):
        """Every texel (centre) of a size x size map that the chosen triangles cover: its pixel
        (x, y), its place and normal on the body (barycentric) and its triangle."""
        out_px, out_p, out_n, out_t = [], [], [], []
        for t in np.nonzero(tri_sel)[0]:
            tri = self.tris[t]
            uvp = self.uv[tri] * size
            lo = np.floor(uvp.min(0)).astype(int)
            hi = np.ceil(uvp.max(0)).astype(int)
            xs, ys = np.meshgrid(np.arange(lo[0], hi[0] + 1), np.arange(lo[1], hi[1] + 1))
            c = np.stack([xs.ravel() + 0.5, ys.ravel() + 0.5], 1)
            a = uvp[0]
            m = np.array([uvp[1] - a, uvp[2] - a]).T
            det = np.linalg.det(m)
            if abs(det) < 1e-9:
                continue
            l12 = np.linalg.solve(m, (c - a).T).T
            bary = np.column_stack([1.0 - l12.sum(1), l12])
            ok = (bary >= -1e-6).all(1)
            if not ok.any():
                continue
            bary = bary[ok]
            out_px.append(np.floor(c[ok]).astype(np.int64))
            out_p.append(bary @ self.pos[tri])
            out_n.append(bary @ self.nor[tri])
            out_t.append(np.full(len(bary), t))
        if not out_px:
            return np.zeros((0, 2), np.int64), np.zeros((0, 3)), np.zeros((0, 3)), np.zeros(0, np.int64)
        px = np.clip(np.concatenate(out_px), 0, size - 1)
        return px, np.concatenate(out_p), unit_rows(np.concatenate(out_n)), np.concatenate(out_t)


def light(rgb):
    """Light and greyish texels (rgb in 0..255, (n, 3))."""
    c = rgb.astype(np.float64) / 255.0
    v = c.max(1)
    s = np.where(v > 1e-6, (v - c.min(1)) / np.maximum(v, 1e-6), 0.0)
    return (v >= LIGHT_VALUE) & (s <= LIGHT_SAT)


def side_views(body, img):
    """Each shoe seen from either side: [(name, texel index arrays per cell, the view's grids)].
    A view's cells hold the outermost texel facing it (the panel, not the lining behind)."""
    size = img.shape[0]
    views = []
    for s, bones in enumerate(SHOES):
        tri_sel = body.weight(bones)[body.tris].mean(1) >= 0.5
        px, p, n, _ = body.texels(tri_sel, size)
        for sgn in (1.0, -1.0):
            sel = np.nonzero(n[:, 0] * sgn > SIDE_FACING)[0]
            if len(sel) == 0:
                continue
            q = p[sel]
            z0, y0 = q[:, 2].min(), q[:, 1].min()
            cu = ((q[:, 2] - z0) / CELL_M).astype(np.int64) + MARGIN_CELLS     # (room round the shoe)
            cv = ((q[:, 1] - y0) / CELL_M).astype(np.int64) + MARGIN_CELLS
            w, h = int(cu.max()) + 1 + MARGIN_CELLS, int(cv.max()) + 1 + MARGIN_CELLS
            cell = cv * w + cu
            order = np.lexsort((-q[:, 0] * sgn, cell))        # per cell, the outermost first
            first = np.ones(len(order), bool)
            first[1:] = cell[order][1:] != cell[order][:-1]
            top = sel[order[first]]
            grid_idx = np.full(w * h, -1, np.int64)
            grid_idx[cell[order[first]]] = top
            views.append({"name": "%s %s" % ("left" if s == 0 else "right", "+X" if sgn > 0 else "-X"),
                          "px": px, "texel": sel, "cell": cell, "grid": grid_idx.reshape(h, w), "w": w, "h": h})
    return views


def view_marks(view, img):
    """The marks a view shows: ([a boolean grid each], every cell to paint, the light cells). A mark
    is a part of the shoe that is not light and that a light panel all but encloses: the shoe's other
    colours split from it where they meet at a thin neck (MARK_OPENINGS), the part MARK_M2 big with
    light round most of it; its tail, lost to the opening, grows back from it over cells of no other
    part (cells to paint, even the few it leaves apart)."""
    grid = view["grid"]
    seen = grid >= 0
    rgb = np.zeros(grid.shape + (3,), np.uint8)
    px = view["px"]
    rgb[seen] = img[px[grid[seen], 1], px[grid[seen], 0]]
    is_light = np.zeros(grid.shape, bool)
    is_light[seen] = light(rgb[seen])
    # cells the view has no texel for, inside the shoe: as their neighbours (a gap in the sampling)
    covered = ndimage.binary_closing(seen, iterations=GAP_CELLS) | seen
    gap = covered & ~seen
    is_light |= gap & ndimage.binary_dilation(is_light, iterations=GAP_CELLS)
    other = covered & ~is_light
    disk = ndimage.generate_binary_structure(2, 1)
    found = np.zeros(grid.shape, bool)
    for cells, enough in MARK_OPENINGS:
        parts = ndimage.binary_opening(other, structure=disk, iterations=cells)
        lab, n = ndimage.label(parts)
        for k in range(1, n + 1):
            m = lab == k
            area = m.sum() * CELL_M * CELL_M
            ring = ndimage.binary_dilation(m, iterations=2) & ~m          # (outside the shoe: not light)
            enclosed = (ring & is_light).sum() / max(1, ring.sum())
            if not (MARK_M2[0] <= area <= MARK_M2[1]) or enclosed < enough:
                continue
            rest = ndimage.binary_dilation(parts & ~m, iterations=1)
            found |= m | (ndimage.binary_dilation(m, iterations=cells + 2) & other & ~rest)
    lab, n = ndimage.label(found)
    marks = [lab == k for k in range(1, n + 1) if (lab == k).sum() * CELL_M * CELL_M >= MARK_M2[0] * 0.5]
    # a grey mark's tail: the cells of its own grey next to it (the panel's edge is black)
    val, sat = value_sat(rgb)
    for i, m in enumerate(marks):
        core = m & seen & (val < TAIL_VALUE_MAX)
        if not core.any() or np.median(sat[core]) > GREY_SAT:
            continue
        like = seen & ~is_light & (val >= np.percentile(val[core], 5) - TAIL_VALUE_DOWN) & (val <= TAIL_VALUE_MAX) \
            & (sat <= GREY_SAT)
        g = m
        for _ in range(TAIL_CELLS):
            g = ndimage.binary_dilation(g) & (like | m)
        marks[i] = g
        found |= g
    return marks, found, is_light


def value_sat(rgb):
    """Value and saturation (0..1) of rgb (0..255, any shape (..., 3))."""
    c = rgb.astype(np.float64) / 255.0
    v = c.max(-1)
    return v, np.where(v > 1e-6, (v - c.min(-1)) / np.maximum(v, 1e-6), 0.0)


def shoe_marks(body, img):
    """[(view name, area m^2)] of the marks on a body's shoes (img: its base colour map, an array)."""
    out = []
    for v in side_views(body, img):
        marks, _, _ = view_marks(v, img)
        out += [(v["name"], float(m.sum() * CELL_M * CELL_M)) for m in marks]
    return out


def fill(img, mask, source):
    """img with the texels of mask filled smoothly from the texels of source next to them (a
    harmonic fill: each masked texel the mean of its masked or source neighbours, many rounds),
    every channel, each patch of the mask on its own. Texels outside both are not used (another
    island, the map's gutter)."""
    if not mask.any():
        return img
    out = img.astype(np.float64)
    lab, _ = ndimage.label(mask)
    for sl in ndimage.find_objects(lab):
        pad = 4
        y0, y1 = max(sl[0].start - pad, 0), min(sl[0].stop + pad, img.shape[0])
        x0, x1 = max(sl[1].start - pad, 0), min(sl[1].stop + pad, img.shape[1])
        m = mask[y0:y1, x0:x1]
        src = source[y0:y1, x0:x1] & ~m
        sub = out[y0:y1, x0:x1]
        ring = ndimage.binary_dilation(m, iterations=2) & src
        sub[m] = np.median(sub[ring], axis=0) if ring.any() else sub[~m].mean(0)
        wgt = (src | m).astype(np.float64)
        wgt[0, :] = wgt[-1, :] = 0.0               # (np.roll wraps round: the box's edge gives nothing)
        wgt[:, 0] = wgt[:, -1] = 0.0
        for _ in range(FILL_ROUNDS):
            acc = np.zeros_like(sub)
            cnt = np.zeros(m.shape)
            for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                acc += np.roll(sub * wgt[..., None], (dy, dx), (0, 1))
                cnt += np.roll(wgt, (dy, dx), (0, 1))
            upd = m & (cnt > 0)
            sub[upd] = acc[upd] / cnt[upd][:, None]
        out[y0:y1, x0:x1] = sub
    return np.clip(np.rint(out), 0, 255).astype(np.uint8)


def mark_texels(body, img):
    """Masks (the base colour map's size) of the texels to paint over a body's shoe marks and of the
    light panel round them, and the marks found [(view, m^2)]."""
    big = img.shape[0]
    mask = np.zeros((big, big), bool)
    panel = np.zeros((big, big), bool)
    found = []
    for v in side_views(body, img):
        marks, cells, is_light = view_marks(v, img)
        found += [(v["name"], float(m.sum() * CELL_M * CELL_M)) for m in marks]
        if not cells.any():
            continue
        grown = cells | (ndimage.binary_dilation(cells, iterations=MARK_GROW) & is_light)   # (its soft edge)
        ring = ndimage.binary_dilation(grown, iterations=3) & ~grown
        hit = grown.reshape(-1)[v["cell"]]
        near = ring.reshape(-1)[v["cell"]]
        px = v["px"][v["texel"]]
        mask[px[hit, 1], px[hit, 0]] = True
        panel[px[near, 1], px[near, 0]] = True
    is_light = light(img.reshape(-1, 3)).reshape(big, big)
    if mask.any():
        val, sat = value_sat(img)
        mask |= ndimage.binary_dilation(mask, iterations=MARK_TEXEL_GROW) & ~is_light & (val > BLACK_VALUE) \
            & (sat <= GREY_SAT)
    panel &= is_light & ~mask
    return mask, panel, found


def patch_texels(key, body, img):
    """The texels of a body's PATCHES (the base colour map's size): those to fill and the cloth's
    round them ("in part"), those to paint one colour ([(mask, rgb)], "whole part"), and
    [(what, texels)]."""
    size = img.shape[0]
    mask = np.zeros((size, size), bool)
    cloth = np.zeros((size, size), bool)
    flat = []
    done = []
    uvp = body.uv[body.tris] * size
    for what, box, bones, test, how in PATCHES.get(key, []):
        x0, y0, x1, y1 = (int(round(v * size / PATCH_MAP)) for v in box)
        cen = uvp.mean(1)
        part = ((cen[:, 0] >= x0) & (cen[:, 0] <= x1) & (cen[:, 1] >= y0) & (cen[:, 1] <= y1)
                & (body.weight(bones)[body.tris].mean(1) >= 0.5))
        px, p, _, _ = body.texels(part, size)
        inb = (px[:, 0] >= x0) & (px[:, 0] <= x1) & (px[:, 1] >= y0) & (px[:, 1] <= y1)
        px, p = px[inb], p[inb]
        ok = cloth_ok(img[px[:, 1], px[:, 0]], test)
        m = np.zeros((size, size), bool)
        if how == "in part":
            on = np.zeros((size, size), bool)
            on[px[:, 1], px[:, 0]] = True
            on |= ndimage.binary_closing(on, iterations=1)      # (texels between its triangles too)
            m[px[~ok, 1], px[~ok, 0]] = True
            m = ndimage.binary_dilation(m, iterations=PATCH_GROW) & on
            c = on & ~m
            mask |= m
            cloth |= c
        elif how == "whole part":
            if ok.all():
                done.append((what, 0))
                continue
            m[px[:, 1], px[:, 0]] = True
            # the gutter round it: texels no triangle covers, nearer it than any other part
            g0, g1 = max(x0 - GUTTER_PX - 2, 0), min(x1 + GUTTER_PX + 3, size)
            h0, h1 = max(y0 - GUTTER_PX - 2, 0), min(y1 + GUTTER_PX + 3, size)
            near = ((uvp[:, :, 0].max(1) >= g0) & (uvp[:, :, 0].min(1) <= g1)
                    & (uvp[:, :, 1].max(1) >= h0) & (uvp[:, :, 1].min(1) <= h1))
            cpx, _, _, _ = body.texels(near, size)
            covered = np.zeros((size, size), bool)
            covered[cpx[:, 1], cpx[:, 0]] = True
            win = (slice(h0, h1), slice(g0, g1))
            ours = m[win]
            d_ours = ndimage.distance_transform_edt(~ours)
            others = covered[win] & ~ours
            d_others = ndimage.distance_transform_edt(~others) if others.any() else np.full(ours.shape, np.inf)
            m[win] |= ~covered[win] & (d_ours <= GUTTER_PX) & (d_ours < d_others)
            # the cloth round it on the body: texels of the other triangles near it in 3D
            tree = cKDTree(p)
            lo, hi = p.min(0) - AROUND_M, p.max(0) + AROUND_M
            close = ((body.pos >= lo) & (body.pos <= hi)).all(1)[body.tris].any(1) & ~part
            qx, q, _, _ = body.texels(close, size)
            d, _ = tree.query(q)
            rgb = img[qx[:, 1], qx[:, 0]]
            keep = (d <= AROUND_M) & cloth_ok(rgb, test)
            if not keep.any():
                raise SystemExit("%s: no cloth round %s" % (key, what))
            flat.append((m, np.median(rgb[keep].astype(np.float64), axis=0)))
        else:
            raise ValueError(how)
        done.append((what, int(m.sum())))
    return mask, cloth & ~mask, flat, [(w, n) for w, n in done if n > 0]


def cloth_ok(rgb, test):
    c = rgb.astype(np.float64) / 255.0
    if test == "dark":
        return (c.max(1) <= DARK_VALUE) & (c.max(1) - c.min(1) <= DARK_CHROMA)
    raise ValueError(test)


def scaled(a, size):
    """A mask at another map's size (a texel of it is in when any texel under it is)."""
    if a.shape[0] == size:
        return a
    return np.asarray(Image.fromarray(a.astype(np.uint8) * 255).resize((size, size), Image.BOX)) > 0


def paint_maps(key, body, maps):
    """Paints a body's maps ({kind: PIL image}: "albedo", and "normal" and "orm" when it has them):
    ({kind: the painted image}, [what was painted]). Where the albedo is painted, the normal and
    roughness maps are filled too (over AUX_GROW more texels: the check's embossed outline), from
    the texels round it, so no outline is left in the light."""
    alb = np.asarray(maps["albedo"].convert("RGB"))
    mask, panel, found = mark_texels(body, alb)
    pmask, cloth, flat, patches = patch_texels(key, body, alb)
    did = ["a mark on the %s side of a shoe (%.1f cm2)" % (n, a * 1e4) for n, a in found]
    did += ["%s (%d texels)" % (w, n) for w, n in patches]
    out = {}
    for kind, im in maps.items():
        arr = np.asarray(im.convert("RGB"))
        size = arr.shape[0]
        if kind == "albedo":
            arr = fill(fill(arr, mask, panel), pmask, cloth)
            for m, rgb in flat:
                arr = arr.copy()
                arr[m] = np.clip(np.rint(rgb), 0, 255).astype(np.uint8)
        else:
            for m in [mask, pmask] + [f[0] for f in flat]:
                m = ndimage.binary_dilation(scaled(m, size), iterations=AUX_GROW)
                arr = fill(arr, m, ~m)
        out[kind] = Image.fromarray(arr)
    return out, did


def paint(key, dir_=DIR):
    """Paints a body's maps in place (a body fitted before this step; the fitter paints them before it
    first saves them); returns what it painted."""
    entry = next((c for c in json.load(open(os.path.join(dir_, "manifest.json")))["characters"] if c["key"] == key), None)
    if entry is None:
        raise SystemExit("no body " + key)
    files = entry["textures"]
    maps = {kind: Image.open(os.path.join(dir_, name)) for kind, name in files.items()}
    painted, did = paint_maps(key, Body.from_glb(os.path.join(dir_, key + ".glb")), maps)
    if did:
        for kind, name in files.items():
            save_map(painted[kind], kind, os.path.join(dir_, name))
    return did


def save_map(im, kind, path):
    """As the fitter saves its maps (meshy_fit.write_textures)."""
    if kind == "albedo":
        im.save(path, quality=92, optimize=True, progressive=False)
    elif kind == "orm":
        im.save(path, quality=92, optimize=True, subsampling=0)
    else:
        im.save(path, optimize=True)


def manifest_keys(dir_):
    return [c["key"] for c in json.load(open(os.path.join(dir_, "manifest.json"))).get("characters", [])]


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\nusage:")[0],
                                 formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("keys", nargs="*")
    ap.add_argument("--check", action="store_true")
    ap.add_argument("--dir", default=DIR)
    a = ap.parse_args()
    keys = a.keys or manifest_keys(a.dir)
    bad = 0
    for k in keys:
        if a.check:
            img = np.asarray(Image.open(os.path.join(a.dir, k + "_albedo.jpg")).convert("RGB"))
            body = Body.from_glb(os.path.join(a.dir, k + ".glb"))
            marks = shoe_marks(body, img)
            for n, area in marks:
                print("%s: a mark on the %s side of a shoe (%.1f cm2)" % (k, n, area * 1e4))
            left = patch_texels(k, body, img)[3]
            for w, n in left:
                print("%s: %s still to paint (%d texels)" % (k, w, n))
            bad += len(marks) + len(left)
            if not marks and not left:
                print("%s: no mark on the shoes, nothing left to paint" % k)
        else:
            for line in paint(k, a.dir):
                print("%s: painted %s" % (k, line))
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
