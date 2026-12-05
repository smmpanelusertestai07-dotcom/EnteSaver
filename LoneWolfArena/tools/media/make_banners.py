#!/usr/bin/env python3
"""Profile banners (name cards) for LONE WOLF ARENA, drawn procedurally with numpy + Pillow at 2x
and box-downsampled. Deterministic (fixed seeds): every run gives the same pictures.

  banner_1  EMBER RIDGE   low-poly mountain ridges backlit by a low sun, haze and embers
  banner_2  GOLD RUSH     slanted gold light streaks and sparks over a dark ground
  banner_3  HIVE          a hex grid whose cells light up amber toward the right
  banner_4  CONTOUR       a topographic map: amber contour lines, a map grid, a drop marker
  banner_5  SHARDS        a low-poly steel surface split by a molten amber seam
  banner_6  SCOPE         range rings, ticks and a radar sweep with contacts (navy and gold)
  banner_7  NIGHT ALPHA   the legendary outfit's card: its neon-blue flame wolf (make_aura.py)
                          over a glowing podium rim, blue flames, smoke, light beams and embers
  banner_8  BLOOD MOON    a wolf howling on a crag against a huge crimson moon, pines in mist
  banner_9  THUNDERHEAD   a storm's billowing clouds lit violet by a lightning strike over a
                          harbour (container stacks, cranes), rain
  banner_10 AURORA        northern lights folding over snowy mountains, mirrored by a lake
  banner_11 OVERDRIVE     a slotted neon sun setting behind wireframe mountains, a grid floor,
                          light trails
  banner_12 CHAMPION      the game's low-poly wolf head (make_icon.py) in gold inside a laurel
                          wreath, a burst of rays and confetti on royal blue

The profile page draws the avatar and the name over the left third and the name along the top,
so every banner keeps the left side darker and calmer, keeps the band under the name free of
bright light and puts its motif on the right and lower down (white names must stay readable:
check a new banner with the longest name in the login card, PROFILE's card and a room's strip).
600x200 px each, written to assets/ui/banners/banner_<n>.png with their Godot .import (2D art:
lossy WebP at quality 0.86, mipmaps for the smaller picker, never VRAM-compressed: ~10-25 KB
each in the game instead of ~120 KB lossless), then run `godot --headless --path . --import`.
A banner whose pixels did not change is not rewritten.
usage: python3 tools/media/make_banners.py [out_dir] [--preview sheet.png]"""
from __future__ import annotations

import math
import os
import re
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import make_aura  # noqa: E402  (the legendary outfit's flame wolf, for NIGHT ALPHA)
import make_icon  # noqa: E402  (the game's low-poly wolf head, for CHAMPION)
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "assets", "ui", "banners")
W, H = 600, 200
SS = 2                                    # supersampling factor
GOLD = np.array([255, 194, 14], np.float32)       # the UI accent (#FFC20E)
AMBER = np.array([240, 150, 44], np.float32)
EMBER = np.array([255, 110, 30], np.float32)
NAMES = ["EMBER RIDGE", "GOLD RUSH", "HIVE", "CONTOUR", "SHARDS", "SCOPE", "NIGHT ALPHA", "BLOOD MOON", "THUNDERHEAD",
         "AURORA", "OVERDRIVE", "CHAMPION"]


# ---------------------------------------------------------------- helpers (1x pixel units)
def grid():
    yy, xx = np.mgrid[0:H * SS, 0:W * SS].astype(np.float32) + 0.5
    return xx / SS, yy / SS


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def blur(a, sigma):
    """Gaussian blur, sigma in 1x pixels; colour images are blurred per channel."""
    s = sigma * SS
    return ndimage.gaussian_filter(a, (s, s, 0) if a.ndim == 3 else s)


def vgrad(stops, t):
    """Piecewise-linear colour ramp: stops = [(pos, (r, g, b)), ...], t any shape -> t.shape + (3,)."""
    pos = np.array([p for p, _ in stops], np.float32)
    cols = np.array([c for _, c in stops], np.float32)
    t = np.clip(t, pos[0], pos[-1])
    out = np.empty(t.shape + (3,), np.float32)
    for ch in range(3):
        out[..., ch] = np.interp(t, pos, cols[:, ch])
    return out


def noise(rng, cells_x, cells_y):
    """Smooth value noise over the canvas, roughly in [-1, 1]."""
    g = rng.standard_normal((cells_y + 3, cells_x + 3)).astype(np.float32)
    z = ndimage.zoom(g, ((H * SS + 2) / (cells_y + 3), (W * SS + 2) / (cells_x + 3)), order=3)
    z = z[1:H * SS + 1, 1:W * SS + 1]
    return z / (np.abs(z).max() + 1e-6)


def sample(field, x, y):
    """Value of a canvas-sized field at 1x coordinates (clamped)."""
    i = int(np.clip(y * SS, 0, H * SS - 1))
    j = int(np.clip(x * SS, 0, W * SS - 1))
    return float(field[i, j])


def layer():
    return Image.new("L", (W * SS, H * SS), 0)


def to_f(im):
    return np.asarray(im).astype(np.float32) / 255.0


def sc(pts):
    return [(x * SS, y * SS) for x, y in pts]


def add(col, mask, color, k=1.0):
    col += (mask * k)[..., None] * np.asarray(color, np.float32)
    return col


def mix(col, mask, color):
    m = np.clip(mask, 0, 1)[..., None]
    return col * (1 - m) + np.asarray(color, np.float32) * m


def finish(col, seed):
    """Readability and framing (the left third and the bottom edge a little darker, a soft
    vignette), 2x box downsample, a 1-LSB triangular dither against banding."""
    xs, ys = grid()
    u, v = xs / W, ys / H
    k = 0.6 + 0.4 * smoothstep(0.02, 0.5, u)
    k *= 1.0 - 0.22 * smoothstep(0.6, 1.0, v)
    r = np.hypot(u - 0.55, (v - 0.5) * 1.4)
    k *= 1.0 - 0.3 * smoothstep(0.5, 1.05, r)
    col = col * k[..., None]
    col = col.reshape(H, SS, W, SS, 3).mean(axis=(1, 3))
    rng = np.random.default_rng(seed)
    col += rng.random((H, W, 1)) - rng.random((H, W, 1))
    return Image.fromarray(np.clip(col + 0.5, 0, 255).astype(np.uint8), "RGB")


# ---------------------------------------------------------------- 1 EMBER RIDGE
def ember_ridge(rng):
    xs, ys = grid()
    sun = (0.8 * W, 0.6 * H)
    col = vgrad([(0.0, (12, 12, 28)), (0.38, (40, 20, 50)), (0.62, (160, 66, 34)), (1.0, (60, 24, 30))], ys / H)
    d = np.hypot((xs - sun[0]) / W * 3.0, (ys - sun[1]) / H)
    add(col, np.exp(-(d / 0.42) ** 2), (255, 128, 48), 0.5)
    add(col, np.exp(-(d / 0.06) ** 2), (255, 224, 170), 1.0)
    add(col, np.exp(-((ys - sun[1]) / 1.6) ** 2) * np.exp(-((xs - sun[0]) / 150) ** 2), (255, 200, 140), 0.6)
    # far -> near ridge layers: (base y, amplitude, vertices, colour, light mix, rim strength)
    layers = [(0.52, 26, 15, (92, 48, 74), 0.32, 0.5), (0.62, 30, 13, (60, 32, 58), 0.24, 0.65),
              (0.74, 34, 11, (34, 20, 40), 0.16, 0.85), (0.88, 30, 9, (16, 12, 22), 0.08, 1.0)]
    rim = np.zeros((H * SS, W * SS), np.float32)
    for li, (base, amp, nv, c, light, rim_k) in enumerate(layers):
        x_pts = np.linspace(-30, W + 30, nv + 1) + rng.uniform(-14, 14, nv + 1)
        y_pts = base * H + amp * (rng.uniform(-1, 1, nv + 1) + 0.6 * np.sin(np.arange(nv + 1) * 1.7 + li))
        if li == 0:                       # a taller far peak just left of the sun
            k = int(np.argmin(np.abs(x_pts - 0.68 * W)))
            y_pts[k] -= 34
        top = list(zip(x_pts, y_pts))
        low = [(x + rng.uniform(-10, 10), y + rng.uniform(26, 44)) for x, y in top]
        img = Image.new("RGB", (W * SS, H * SS), (0, 0, 0))
        msk = layer()
        dr, dm = ImageDraw.Draw(img), ImageDraw.Draw(msk)
        base_c = np.array(c, np.float32)
        warm = np.array([255, 150, 80], np.float32)

        def facet(pts, lit):
            shade = base_c * (0.75 + 0.5 * lit) + (warm - base_c) * light * lit
            shade = shade * (1 + rng.uniform(-0.05, 0.05))
            dr.polygon(sc(pts), fill=tuple(int(v) for v in np.clip(shade, 0, 255)))
            dm.polygon(sc(pts), fill=255)

        for i in range(nv):
            (x0, y0), (x1, y1) = top[i], top[i + 1]
            slope = (y1 - y0) / (abs(x1 - x0) + 1e-6) * (1 if (x0 + x1) / 2 < sun[0] else -1)
            facing = float(np.clip(slope * 1.4 + 0.5, 0, 1))         # the slope turned to the sun
            near_sun = math.exp(-(((x0 + x1) / 2 - sun[0]) / (0.45 * W)) ** 2)
            facet([top[i], top[i + 1], low[i]], facing * (0.4 + 0.6 * near_sun))
            facet([top[i + 1], low[i + 1], low[i]], 0.35 * facing * near_sun)
        dr.polygon(sc(low + [(W + 40, H + 10), (-40, H + 10)]), fill=tuple(int(v * 0.8) for v in base_c))
        dm.polygon(sc(low + [(W + 40, H + 10), (-40, H + 10)]), fill=255)
        m = to_f(msk)
        col = col * (1 - m[..., None]) + np.asarray(img).astype(np.float32) * m[..., None]
        line = layer()
        ImageDraw.Draw(line).line(sc(top), fill=255, width=max(1, int(1.4 * SS)))
        near = np.exp(-((xs - sun[0]) / (0.5 * W)) ** 2)
        rim = np.maximum(rim * (1 - m), to_f(line) * near * rim_k)
    add(col, rim, (255, 170, 90), 0.9)
    add(col, blur(rim, 3.0), (255, 120, 50), 0.6)
    emb = layer()
    de = ImageDraw.Draw(emb)
    for _ in range(46):
        x = W * (0.35 + 0.65 * rng.random() ** 0.7)
        y = H * rng.uniform(0.08, 0.8)
        r = rng.uniform(0.5, 1.5)
        de.ellipse(sc([(x - r, y - r), (x + r, y + r)]), fill=int(255 * rng.uniform(0.4, 1.0)))
    e = to_f(emb)
    add(col, e, (255, 180, 90), 1.0)
    add(col, blur(e, 2.5), (255, 110, 30), 1.6)
    return col


# ---------------------------------------------------------------- 2 GOLD RUSH
def gold_rush(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    col = vgrad([(0.0, (14, 13, 13)), (0.55, (26, 21, 17)), (1.0, (40, 28, 18))], u)
    add(col, np.exp(-(np.hypot((u - 0.74) * 2.4, v - 0.45) / 0.45) ** 2), (255, 140, 40), 0.22)
    ang = math.radians(-24)
    ux, uy = math.cos(ang), math.sin(ang)
    light = np.zeros_like(col)
    for i in range(52):
        wide = i < 7
        cx = W * (0.18 + 0.9 * rng.beta(2.4, 1.2))
        cy = H * rng.uniform(-0.15, 1.15)
        length = rng.uniform(140, 420) if wide else rng.uniform(50, 300)
        width = rng.uniform(5, 13) if wide else rng.uniform(0.45, 2.2) ** 1.4
        dx, dy = xs - cx, ys - cy
        s = dx * ux + dy * uy
        dd = -dx * uy + dy * ux
        along = smoothstep(-length / 2, length * 0.25, s) * (1 - smoothstep(length * 0.38, length / 2, s))
        prof = np.exp(-(dd / width) ** 2) * along
        c = [GOLD, AMBER, np.array([255, 236, 190], np.float32), EMBER][int(rng.integers(4)) if not wide else 1]
        light += prof[..., None] * c * ((0.14 if wide else rng.uniform(0.35, 1.0)) * smoothstep(0.1, 0.5, cx / W))
    col += light + blur(light, 4.0) * 0.8
    for _ in range(3):                    # flares with a short horizontal streak
        fx, fy = W * rng.uniform(0.62, 0.95), H * rng.uniform(0.2, 0.8)
        d = np.hypot(xs - fx, ys - fy)
        add(col, np.exp(-(d / 3.0) ** 2), (255, 244, 210), 1.0)
        add(col, np.exp(-(d / 18.0) ** 2), (255, 170, 60), 0.35)
        add(col, np.exp(-((ys - fy) / 0.9) ** 2) * np.exp(-((xs - fx) / 70) ** 2), (255, 200, 120), 0.7)
    sp = layer()
    ds = ImageDraw.Draw(sp)
    for _ in range(70):
        x, y, r = W * (0.3 + 0.7 * rng.random() ** 0.6), H * rng.random(), rng.uniform(0.4, 1.1)
        ds.ellipse(sc([(x - r, y - r), (x + r, y + r)]), fill=int(255 * rng.uniform(0.3, 1.0)))
    s = to_f(sp)
    add(col, s, (255, 214, 140), 1.0)
    add(col, blur(s, 2.0), (255, 140, 40), 1.2)
    return col


# ---------------------------------------------------------------- 3 HIVE
def hive(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    col = vgrad([(0.0, (14, 14, 19)), (1.0, (26, 22, 22))], u * 0.7 + v * 0.3)
    add(col, np.exp(-(np.hypot((u - 0.8) * 2.0, v - 0.5) / 0.5) ** 2), (255, 130, 30), 0.12)
    field = 0.62 * smoothstep(0.25, 1.0, u) + 0.38 * (noise(rng, 7, 3) * 0.5 + 0.5)
    R = 19.0                                   # pointy-top hexagons, circumradius in px
    fill_img = Image.new("RGB", (W * SS, H * SS), (0, 0, 0))
    edge, hot_edge = layer(), layer()
    df, de, dh = ImageDraw.Draw(fill_img), ImageDraw.Draw(edge), ImageDraw.Draw(hot_edge)
    cells = [(colm * math.sqrt(3) * R + (math.sqrt(3) * R / 2 if row % 2 else 0), row * 1.5 * R)
             for row in range(-1, int(H / (1.5 * R)) + 2) for colm in range(-1, int(W / (math.sqrt(3) * R)) + 2)]
    right = [i for i, (cx, cy) in enumerate(cells) if 0.5 * W < cx < W - 10 and 10 < cy < H - 10]
    hot = set(int(i) for i in rng.choice(right, 6, replace=False))
    for idx, (cx, cy) in enumerate(cells):
        pts = [(cx + (R - 1.6) * math.cos(math.radians(60 * k - 30)), cy + (R - 1.6) * math.sin(math.radians(60 * k - 30)))
               for k in range(6)]
        de.polygon(sc(pts), outline=60)
        lit = float(smoothstep(0.52, 0.95, sample(field, cx, cy) + rng.uniform(-0.08, 0.08)))
        if idx in hot:
            lit = 1.0
            dh.polygon(sc(pts), outline=255, width=SS)
        if lit > 0.02:
            c = AMBER * (1 - lit) + GOLD * lit
            df.polygon(sc(pts), fill=tuple(int(x) for x in c * (0.08 + 0.42 * lit ** 1.5)))
            if lit > 0.35:
                dh.polygon(sc(pts), outline=int(255 * lit), width=1)
    fl = np.asarray(fill_img).astype(np.float32)
    col += fl + blur(fl, 6.0) * 0.9
    add(col, to_f(edge), (190, 176, 150), 0.5)
    he = to_f(hot_edge)
    add(col, he, (255, 210, 110), 0.9)
    add(col, blur(he, 3.0), (255, 150, 30), 1.4)
    sweep = np.exp(-((u * 0.8 + v * 0.35 - 0.78) / 0.035) ** 2)
    add(col, sweep * (0.25 + to_f(edge) * 2.0), (255, 220, 160), 0.18)
    return col


# ---------------------------------------------------------------- 4 CONTOUR
def contour(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    col = vgrad([(0.0, (9, 22, 30)), (1.0, (5, 11, 19))], v * 0.6 + (1 - u) * 0.4)
    peak = (0.74 * W, 0.44 * H)
    h = 1.0 * np.exp(-(((xs - peak[0]) / 95) ** 2 + ((ys - peak[1]) / 70) ** 2))
    h += 0.55 * np.exp(-(((xs - 0.95 * W) / 70) ** 2 + ((ys - 0.95 * H) / 60) ** 2))
    h += 0.45 * np.exp(-(((xs - 0.45 * W) / 120) ** 2 + ((ys - 0.15 * H) / 50) ** 2))
    h += 0.22 * noise(rng, 9, 3) + 0.08 * noise(rng, 22, 8)
    add(col, np.exp(-(np.hypot(xs - peak[0], (ys - peak[1]) * 1.3) / 140) ** 2), (30, 70, 80), 0.6)
    n_lv = 26.0
    hn = h * n_lv
    gy, gx = np.gradient(hn, 1.0 / SS)
    g = np.hypot(gx, gy) + 1e-4
    frac = hn - np.floor(hn)
    dist = np.minimum(frac, 1 - frac) / g                     # px to the nearest contour
    index = (np.round(hn).astype(int) % 5) == 0
    width = np.where(index, 0.9, 0.55)
    lines = np.exp(-(dist / width) ** 2)
    near = np.exp(-(np.hypot(xs - peak[0], ys - peak[1]) / 210) ** 2)
    strength = np.where(index, 0.8, 0.42) * (0.35 + 0.65 * near) * (0.45 + 0.55 * smoothstep(0.1, 0.55, u))
    add(col, lines * strength, (240, 160, 64), 1.0)
    add(col, blur(lines * strength * near, 2.0), (255, 140, 40), 0.5)
    gl = np.zeros_like(u)
    for gxp in np.arange(50, W, 50):
        gl = np.maximum(gl, np.exp(-((xs - gxp) / 0.45) ** 2))
    for gyp in np.arange(50, H, 50):
        gl = np.maximum(gl, np.exp(-((ys - gyp) / 0.45) ** 2))
    add(col, gl, (110, 180, 196), 0.09)
    route = layer()
    dr = ImageDraw.Draw(route)
    pts = [(0.3 * W + t * (peak[0] - 0.3 * W - 14), 0.86 * H + t * (peak[1] - 0.86 * H) - 34 * math.sin(math.pi * t))
           for t in np.linspace(0, 1, 40)]
    for i in range(0, len(pts) - 1, 2):
        dr.line(sc([pts[i], pts[i + 1]]), fill=255, width=SS)
    add(col, to_f(route) * smoothstep(0.25, 0.5, u), (235, 240, 240), 0.45)
    mk = layer()
    dm = ImageDraw.Draw(mk)
    px, py = peak
    dm.ellipse(sc([(px - 9, py - 9), (px + 9, py + 9)]), outline=255, width=int(1.6 * SS))
    for a in range(4):
        ca, sa = math.cos(a * math.pi / 2), math.sin(a * math.pi / 2)
        dm.line(sc([(px + ca * 12, py + sa * 12), (px + ca * 17, py + sa * 17)]), fill=255, width=int(1.6 * SS))
    dm.ellipse(sc([(px - 2, py - 2), (px + 2, py + 2)]), fill=255)
    m = to_f(mk)
    add(col, m, GOLD, 1.0)
    add(col, blur(m, 4.0), (255, 160, 30), 1.6)
    return col


# ---------------------------------------------------------------- 5 SHARDS
def shards(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    cell = 34.0
    nx, ny = int(W / cell) + 3, int(H / cell) + 3
    gx = (np.arange(nx)[None, :] - 1) * cell + rng.uniform(-0.36, 0.36, (ny, nx)) * cell
    gy = (np.arange(ny)[:, None] - 1) * cell + rng.uniform(-0.36, 0.36, (ny, nx)) * cell
    hz = noise(rng, 6, 2)
    gz = np.array([[sample(hz, gx[j, i], gy[j, i]) for i in range(nx)] for j in range(ny)]) * 26 + rng.uniform(-9, 9, (ny, nx))
    light = np.array([0.45, -0.55, 0.7])
    light /= np.linalg.norm(light)

    def band(x, y):                      # distance (px) to the seam that rises across the right half
        y_line = H * (1.05 - 1.25 * (x / W - 0.3))
        return abs(y - y_line) * 0.78

    img = Image.new("RGB", (W * SS, H * SS), (0, 0, 0))
    seams = layer()
    di, dsm = ImageDraw.Draw(img), ImageDraw.Draw(seams)
    for j in range(ny - 1):
        for i in range(nx - 1):
            a, b, c, d = (i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)
            tris = [(a, b, c), (a, c, d)] if rng.random() < 0.5 else [(a, b, d), (b, c, d)]
            for tri in tris:
                p = np.array([[gx[q[1], q[0]], gy[q[1], q[0]], gz[q[1], q[0]]] for q in tri])
                nrm = np.cross(p[1] - p[0], p[2] - p[0])
                nrm = nrm / (np.linalg.norm(nrm) + 1e-6)
                if nrm[2] < 0:
                    nrm = -nrm
                lam = max(0.0, float(nrm @ light))
                cxm, cym = p[:, 0].mean(), p[:, 1].mean()
                base = np.array([16, 22, 32]) + (np.array([58, 70, 92]) - np.array([16, 22, 32])) * lam ** 1.6
                base = base * (0.75 + 0.45 * smoothstep(0.0, 1.0, cxm / W))
                e = math.exp(-(band(cxm, cym) / 26) ** 2) * float(smoothstep(0.32, 0.75, cxm / W))
                c = base * (1 - e) + (EMBER * (1 - e) + GOLD * e) * e * (0.55 + 0.45 * lam)
                pts = sc([(q[0], q[1]) for q in p[:, :2]])
                di.polygon(pts, fill=tuple(int(x) for x in np.clip(c, 0, 255)))
                dsm.line(pts + [pts[0]], fill=int(40 + 215 * e), width=1)
    col = np.asarray(img).astype(np.float32)
    s = to_f(seams)
    hot = s * (s > 0.3)
    col *= (1 - 0.35 * s * (s < 0.3))[..., None]           # dark seams between cool plates
    add(col, hot, (255, 214, 120), 0.8)
    add(col, blur(hot, 3.0), (255, 120, 30), 1.8)
    add(col, np.exp(-(np.hypot((u - 0.85) * 2.2, v - 0.3) / 0.5) ** 2), (120, 150, 190), 0.12)
    return col


# ---------------------------------------------------------------- 6 SCOPE
def scope(rng):
    xs, ys = grid()
    c0 = (0.76 * W, 0.52 * H)
    r = np.hypot(xs - c0[0], ys - c0[1])
    col = vgrad([(0.0, (26, 38, 62)), (120.0, (14, 20, 36)), (420.0, (7, 9, 16))], r)
    th = np.arctan2(ys - c0[1], xs - c0[0])
    rings = np.zeros_like(r)
    for k, rr in enumerate((34, 68, 102, 136, 170, 204, 238)):
        w = 0.9 if rr == 102 else 0.5
        rings = np.maximum(rings, np.exp(-((r - rr) / w) ** 2) * (1.0 if rr == 102 else 0.55))
    add(col, rings, (230, 196, 120), 0.42)
    tk = layer()
    dt = ImageDraw.Draw(tk)
    for deg in range(0, 360, 6):
        a = math.radians(deg)
        ln = 10 if deg % 30 == 0 else 4
        dt.line(sc([(c0[0] + math.cos(a) * 136, c0[1] + math.sin(a) * 136),
                    (c0[0] + math.cos(a) * (136 + ln), c0[1] + math.sin(a) * (136 + ln))]), fill=255, width=SS)
    for a in range(4):
        ca, sa = math.cos(a * math.pi / 2), math.sin(a * math.pi / 2)
        dt.line(sc([(c0[0] + ca * 12, c0[1] + sa * 12), (c0[0] + ca * 260, c0[1] + sa * 260)]), fill=150, width=SS)
    add(col, to_f(tk), (230, 196, 120), 0.45)
    lead = math.radians(-38)
    dth = (lead - th) % (2 * math.pi)                       # angle behind the sweep's leading edge
    trail = np.exp(-dth / 0.7) * (dth < math.radians(100)) * smoothstep(250, 30, r) * smoothstep(4, 16, r)
    add(col, trail, (255, 160, 40), 0.75)
    signed = (th - lead + math.pi) % (2 * math.pi) - math.pi
    edge = np.exp(-((signed * r) / 1.1) ** 2) * (r < 245) * (r > 10)
    add(col, edge, (255, 214, 130), 0.9)
    add(col, blur(edge, 3.0), (255, 150, 40), 0.8)
    blips = layer()
    db = ImageDraw.Draw(blips)
    targets = []
    for _ in range(5):
        a = lead + rng.uniform(0.05, 1.1)
        rr = rng.uniform(40, 225)
        bx, by = c0[0] + math.cos(-a + 2 * lead) * rr, c0[1] + math.sin(-a + 2 * lead) * rr
        targets.append((bx, by))
        q = rng.uniform(1.4, 2.4)
        db.ellipse(sc([(bx - q, by - q), (bx + q, by + q)]), fill=255)
    bx, by = targets[0]
    db.ellipse(sc([(bx - 8, by - 8), (bx + 8, by + 8)]), outline=255, width=SS)
    b = to_f(blips)
    add(col, b, (255, 226, 150), 1.0)
    add(col, blur(b, 3.0), (255, 120, 40), 1.7)
    return col


# ---------------------------------------------------------------- 7 NIGHT ALPHA
def flame_tint(i):
    """A flame intensity (0..1) in the lobby aura's colours (scripts/lobby_aura.gd): a violet deep
    blue, the outfit's neon blue, a white-hot core; 0..255 per channel."""
    deep = np.array([34, 22, 150], np.float32)
    mid = np.array([30, 130, 255], np.float32)
    core = np.array([214, 246, 255], np.float32)
    a = np.clip((i - 0.12) / 0.45, 0, 1)[..., None]
    b = np.clip((i - 0.68) / 0.3, 0, 1)[..., None]
    return (deep * (1 - a) + mid * a) * (1 - b) + core * b


def place(img, x0, y0, w, h, xs, ys, order=1):
    """An image (rows x cols, 0..1) laid on the canvas with its top-left at (x0, y0), w x h px (1x
    units): its value at every canvas pixel (0 outside)."""
    rows, cols = img.shape[:2]
    return ndimage.map_coordinates(img, [(ys - y0) / h * rows, (xs - x0) / w * cols], order=order, mode="constant")


def night_alpha(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    col = vgrad([(0.0, (4, 5, 12)), (1.0, (9, 12, 28))], u * 0.7 + v * 0.3)
    add(col, np.exp(-(np.hypot((u - 0.8) * 2.0, v - 0.5) / 0.55) ** 2), (20, 40, 140), 0.75)
    # far: light falling from the upper right in soft beams through drifting smoke
    ang = np.arctan2(ys + 0.5 * H, xs - 0.86 * W)
    beams = (np.sin(ang * 23.0 + 1.3) * 0.5 + 0.5) ** 6 * 0.6 + (np.sin(ang * 9.0) * 0.5 + 0.5) ** 4 * 0.4
    beams *= smoothstep(0.3, 0.85, u) * (1 - smoothstep(0.2, 1.0, v))
    n = noise(rng, 10, 4) * 0.6 + noise(rng, 26, 8) * 0.4
    smoke = np.clip(n * 0.8 + 0.3, 0, 1) ** 2
    add(col, beams * (0.4 + 0.6 * smoke), (50, 110, 230), 0.25)
    add(col, smoke * smoothstep(0.05, 0.9, u), (24, 50, 140), 0.35)
    # wisps of smoke curling off toward the left: thin ridges where a warped noise crosses zero
    wx = xs + 40 * noise(rng, 6, 3)
    wy = ys + 22 * noise(rng, 6, 3)
    ridge = np.sin(wy / H * 9.0 + np.sin(wx / W * 5.0) * 1.6 + 2.0 * noise(rng, 8, 3))
    wisps = np.exp(-(ridge / 0.12) ** 2) * (0.5 + 0.5 * smoke) * smoothstep(0.08, 0.75, u) * (1 - smoothstep(0.8, 1.0, v))
    add(col, blur(wisps, 1.2), (30, 70, 170), 0.22)
    # a round platform's front rim lit neon blue (the lobby's podium while the outfit is worn), the
    # floor inside it lit from above
    cx, cy, rx, ry = 0.82 * W, 1.03 * H, 0.34 * W, 0.16 * H
    rim = layer()
    ImageDraw.Draw(rim).arc(sc([(cx - rx, cy - ry), (cx + rx, cy + ry)]), 180, 360, fill=255, width=int(1.6 * SS))
    rm = to_f(rim) * smoothstep(cx - rx * 0.98, cx - rx * 0.55, xs)
    floor = np.clip(1 - ((xs - cx) / rx) ** 2 - ((ys - cy) / ry) ** 2, 0, 1)
    add(col, floor ** 0.6, (16, 44, 130), 0.55)
    # the aura's flames rising off the platform (make_aura.body_flames), behind the wolf
    fl = make_aura.body_flames()
    f = np.zeros_like(u)
    for fx, fw, fh in ((0.6, 0.2, 0.95), (0.71, 0.26, 1.2), (0.86, 0.24, 1.05)):
        f = np.maximum(f, place(fl, fx * W, cy - ry * 0.4 - fh * H, fw * W, fh * H, xs, ys))
    col += flame_tint(np.clip(f * 1.3, 0, 1)) * (np.clip(f * 1.5, 0, 1) ** 1.1)[..., None]
    # the flame wolf (tools/media/make_aura.py), mirrored to face left, into the card: a spirit,
    # its middle dim, its rim, eye and fangs white-hot
    wolf = make_aura.wolf_head(512)[:, ::-1]
    i = np.clip(place(wolf, 0.655 * W, -0.03 * H, 1.13 * H, 1.13 * H, xs, ys), 0, 1)
    col = col * (1 - 0.5 * smoothstep(0.1, 0.5, i))[..., None] + flame_tint(i) * (1.45 * i ** 1.6)[..., None]
    add(col, rm, (205, 242, 255), 1.0)
    add(col, blur(rm, 3.0), (30, 120, 255), 2.4)
    # embers at three depths: far small sparks, near soft discs
    sparks, discs = layer(), layer()
    ds, dd = ImageDraw.Draw(sparks), ImageDraw.Draw(discs)
    for _ in range(40):
        x = W * (0.45 + 0.55 * rng.random() ** 0.7)
        y = H * rng.uniform(0.04, 0.9)
        r = rng.uniform(0.5, 1.3)
        ds.ellipse(sc([(x - r, y - r), (x + r, y + r)]), fill=int(255 * rng.uniform(0.45, 1.0)))
    for _ in range(9):
        x = W * rng.uniform(0.55, 1.0)
        y = H * rng.uniform(0.1, 0.9)
        r = rng.uniform(2.5, 6.0)
        dd.ellipse(sc([(x - r, y - r), (x + r, y + r)]), fill=int(255 * rng.uniform(0.25, 0.5)))
    sp = to_f(sparks)
    add(col, sp, (200, 240, 255), 1.0)
    add(col, blur(sp, 2.2), (30, 130, 255), 1.5)
    add(col, blur(to_f(discs), 1.6), (60, 140, 255), 0.5)
    return col


# ---------------------------------------------------------------- 8 BLOOD MOON
# A wolf sitting, facing right, its head raised to howl: one outline, clockwise from the nose tip,
# in a unit box (y down, the ground at 1). tools/media/make_avatars.py draws it too.
HOWL = [
    (0.700, 0.000), (0.660, 0.030), (0.622, 0.068),   # the nose tip, the muzzle's ridge
    (0.592, 0.098), (0.566, 0.112), (0.548, 0.118),   # the stop, the brow, the ear's front base
    (0.470, 0.098), (0.512, 0.158),                   # the ear (laid back)
    (0.488, 0.188), (0.472, 0.205), (0.462, 0.238),   # the back of the head, the nape
    (0.446, 0.252), (0.440, 0.290), (0.418, 0.312),   # the mane
    (0.412, 0.350), (0.392, 0.380), (0.380, 0.430),
    (0.352, 0.510), (0.318, 0.590), (0.280, 0.660),   # the back
    (0.240, 0.730), (0.215, 0.800), (0.212, 0.870),   # the haunch
    (0.232, 0.925), (0.200, 0.928), (0.150, 0.925),   # the tail along the ground
    (0.100, 0.932), (0.058, 0.946), (0.030, 0.968),
    (0.040, 0.985), (0.090, 0.992), (0.170, 0.992),
    (0.260, 0.996), (0.330, 1.000),                   # under the haunch
    (0.505, 1.000), (0.508, 0.990), (0.480, 0.975),   # the hind paw
    (0.468, 0.940), (0.490, 0.900), (0.530, 0.860),   # the hind leg
    (0.560, 0.800), (0.575, 0.760),                   # the belly
    (0.585, 0.860), (0.590, 0.960), (0.586, 1.000),   # the foreleg's back
    (0.680, 1.000), (0.684, 0.988), (0.655, 0.968),   # the front paw
    (0.642, 0.900), (0.640, 0.780), (0.648, 0.680),   # the foreleg's front
    (0.664, 0.600), (0.672, 0.530), (0.668, 0.460),   # the chest
    (0.684, 0.428), (0.660, 0.410), (0.676, 0.370),   # the ruff under the throat
    (0.652, 0.350), (0.668, 0.312), (0.646, 0.290),
    (0.654, 0.250), (0.640, 0.215),                   # the throat
    (0.652, 0.180), (0.676, 0.118), (0.700, 0.072),   # the jaw
    (0.676, 0.062), (0.708, 0.030),                   # the open mouth, the upper lip
]


def howl_outline():
    """HOWL with its head a little bigger (scaled round the skull, blended into the neck)."""
    out = []
    for x, y in HOWL:
        k = 1.0 + 0.16 * float(smoothstep(0.32, 0.14, y))
        out.append((0.6 + (x - 0.6) * k, 0.16 + (y - 0.16) * k))
    return out


def pines(rng, base, hmin, hmax, step, xr=(-10.0, W + 10.0)):
    """A row of pines (four stacked tiers each) standing on y = base (1x units), their heights in
    clumps (smooth noise), as a canvas mask that also fills everything below the row."""
    im = layer()
    d = ImageDraw.Draw(im)
    clump = rng.standard_normal(16)
    x = xr[0]
    while x < xr[1]:
        c = float(np.interp(x, np.linspace(xr[0], xr[1], 16), clump))
        h = (hmin + (hmax - hmin) * rng.uniform(0.3, 1.0) * (0.55 + 0.45 * math.tanh(c))) * rng.uniform(0.85, 1.15)
        w2 = h * rng.uniform(0.18, 0.26)
        by = base + rng.uniform(-1.5, 1.5)
        for k in range(4):
            ty = by - h * k / 4.0
            tw = w2 * (1 - k / 4.6)
            d.polygon(sc([(x - tw, ty), (x + rng.uniform(-0.6, 0.6), ty - h * 0.44), (x + tw, ty)]), fill=255)
        x += step * rng.uniform(0.6, 1.5) * (2.0 if rng.random() < 0.08 else 1.0)
    d.rectangle(sc([(xr[0], base), (xr[1], H + 10)]), fill=255)
    return to_f(im)


def blood_moon(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    col = vgrad([(0.0, (7, 2, 6)), (0.45, (24, 5, 12)), (0.78, (62, 10, 16)), (1.0, (40, 6, 12))], v)
    col *= (0.55 + 0.45 * smoothstep(0.0, 0.8, u))[..., None]
    # stars, thinning toward the horizon
    st = layer()
    dst = ImageDraw.Draw(st)
    for _ in range(90):
        x, y = W * rng.random(), H * rng.random() ** 1.6 * 0.7
        r = rng.uniform(0.35, 0.9)
        dst.ellipse(sc([(x - r, y - r), (x + r, y + r)]), fill=int(255 * rng.uniform(0.2, 0.8)))
    add(col, to_f(st) * smoothstep(0.15, 0.6, u), (255, 220, 210), 0.8)
    # the moon: a crimson disc, its limb darker, dark seas, craters, a wide red halo
    mx, my, mr = 0.815 * W, 0.4 * H, 0.37 * H
    d = np.hypot(xs - mx, ys - my) / mr
    out = np.maximum(d - 1, 0)
    add(col, np.exp(-(out / 0.45) ** 2) * (d > 1), (160, 22, 16), 0.6)
    add(col, np.exp(-(out / 1.7) ** 2) * (d > 1), (90, 10, 12), 0.55)
    disc = np.clip((1 - d) * mr * SS * 0.5 + 0.5, 0, 1)
    limb = np.sqrt(np.clip(1 - d ** 2, 0, 1))
    fb = noise(rng, 5, 2) * 0.55 + noise(rng, 13, 5) * 0.3 + noise(rng, 34, 12) * 0.15
    seas = smoothstep(-0.1, 0.3, fb)
    grain = noise(rng, 80, 28)
    face = vgrad([(0.0, (104, 14, 12)), (0.5, (186, 40, 26)), (1.0, (236, 100, 58))], limb ** 0.55 * 0.85 + (1 - v) * 0.15)
    face *= (1 - 0.42 * seas + 0.06 * grain)[..., None]
    for _ in range(12):                   # small bright craters and their soft rays
        a, rr = rng.uniform(0, 2 * math.pi), rng.uniform(0.0, 0.85) ** 0.8 * mr
        cx, cy, cr = mx + math.cos(a) * rr, my + math.sin(a) * rr, mr * rng.uniform(0.02, 0.05)
        q = np.hypot(xs - cx, ys - cy) / cr
        face += (np.exp(-(q / 1.0) ** 2) * 26 + np.exp(-(q / 3.5) ** 2) * 8)[..., None] * np.array([1.0, 0.5, 0.35])
    col = col * (1 - disc[..., None]) + face * disc[..., None]
    # thin clouds drifting across the moon
    wisp = noise(rng, 8, 10) * 0.7 + noise(rng, 26, 20) * 0.3
    bands = np.exp(-((ys - (my + 0.3 * mr) - 6 * np.sin(xs / 37)) / 3.5) ** 2) + 0.7 * np.exp(-((ys - (my - 0.45 * mr) - 4 * np.sin(xs / 23 + 1)) / 2.2) ** 2)
    clouds = np.clip(bands * np.clip(wisp * 1.4 + 0.3, 0, 1), 0, 1) * smoothstep(0.6, 0.72, u)
    col = col * (1 - 0.55 * clouds[..., None]) + (clouds * disc * 26)[..., None] * np.array([1.0, 0.3, 0.25])
    # far hills, the mist on them, two rows of pines, mist again
    hill_y = 0.71 * H + 7 * noise(rng, 7, 1)[0:1, :] + 3 * noise(rng, 19, 1)[0:1, :]
    hills = blur((ys > hill_y).astype(np.float32), 0.6)
    col = mix(col, hills, (54, 10, 18))
    add(col, np.exp(-((ys - 0.74 * H) / 7.0) ** 2) * smoothstep(0.15, 0.8, u), (130, 26, 28), 0.4)
    far = pines(rng, 0.82 * H, 9, 22, 4.5)
    col = mix(col, far, (36, 7, 13))
    add(col, np.exp(-((ys - 0.84 * H) / 6.0) ** 2) * (0.6 + 0.4 * noise(rng, 14, 2)) * smoothstep(0.1, 0.7, u), (120, 22, 26), 0.35)
    near = pines(rng, 0.93 * H, 18, 46, 8.0)
    col = mix(col, near, (14, 3, 7))
    # the crag and the wolf on it, black against the moon, a red rim where the moon lights them
    crag = [(0.58 * W, H + 5), (0.62 * W, 0.92 * H), (0.655 * W, 0.885 * H), (0.67 * W, 0.86 * H), (0.7 * W, 0.83 * H),
            (0.715 * W, 0.80 * H), (0.735 * W, 0.79 * H), (0.75 * W, 0.765 * H), (0.775 * W, 0.755 * H),
            (0.79 * W, 0.735 * H), (0.82 * W, 0.735 * H), (0.84 * W, 0.75 * H), (0.855 * W, 0.745 * H),
            (0.875 * W, 0.78 * H), (0.9 * W, 0.80 * H), (0.93 * W, 0.84 * H), (0.96 * W, 0.86 * H),
            (W + 5, 0.875 * H), (W + 5, H + 5)]
    wolf_h = 0.55 * H
    wx0, wy0 = 0.785 * W - 0.45 * wolf_h, 0.738 * H - wolf_h      # its feet on the crag's top
    sil = layer()
    ds = ImageDraw.Draw(sil)
    ds.polygon(sc(crag), fill=255)
    ds.polygon(sc([(wx0 + x * wolf_h, wy0 + y * wolf_h) for x, y in howl_outline()]), fill=255)
    m = to_f(sil)
    wolf = layer()
    ImageDraw.Draw(wolf).polygon(sc([(wx0 + x * wolf_h, wy0 + y * wolf_h) for x, y in howl_outline()]), fill=255)
    wm = to_f(wolf)
    lit = np.clip(wm - ndimage.shift(wm, (-1.2 * SS, 1.2 * SS), order=1), 0, 1)    # its edges facing the moon
    lit = np.maximum(lit, np.clip(wm - ndimage.shift(wm, (-2.0 * SS, -0.8 * SS), order=1), 0, 1) * 0.6)
    lit *= 1 - smoothstep(0.66 * H, 0.73 * H, ys)                                  # not where it sits
    rock = np.clip(m - ndimage.shift(m, (-1.0 * SS, 0.4 * SS), order=1), 0, 1) * (1 - wm) * 0.35
    near_moon = np.exp(-(np.hypot(xs - mx, ys - my) / (1.5 * mr)) ** 2)
    col = mix(col, m, (5, 1, 3))
    add(col, (lit + rock) * (0.25 + 0.75 * near_moon), (255, 110, 70), 1.0)
    add(col, blur(lit * near_moon, 2.0), (255, 40, 30), 0.8)
    # embers and ash on the wind
    emb = layer()
    de = ImageDraw.Draw(emb)
    for _ in range(24):
        x, y = W * (0.42 + 0.58 * rng.random()), H * rng.uniform(0.35, 0.95)
        r = rng.uniform(0.4, 1.0)
        de.ellipse(sc([(x - r, y - r), (x + r, y + r)]), fill=int(255 * rng.uniform(0.4, 1.0)))
    e = to_f(emb)
    add(col, e, (255, 150, 100), 0.9)
    add(col, blur(e, 2.0), (255, 50, 20), 1.2)
    return col


# ---------------------------------------------------------------- 9 THUNDERHEAD
def bolt(rng, p0, p1, rough, depth, branches):
    """A lightning bolt from p0 to p1 by midpoint displacement: [(points, strength)], the main
    channel first, then forks that split off it and fade."""
    pts = [np.array(p0, float), np.array(p1, float)]
    for _ in range(depth):
        new = [pts[0]]
        for a, b in zip(pts[:-1], pts[1:]):
            mid = (a + b) / 2
            d = b - a
            nrm = np.array([-d[1], d[0]]) / (np.linalg.norm(d) + 1e-6)
            new += [mid + nrm * rng.normal(0, rough * np.linalg.norm(d)), b]
        pts = new
    out = [(pts, 1.0)]
    for _ in range(branches):
        k = int(rng.integers(len(pts) // 6, len(pts) * 3 // 4))
        start = pts[k]
        d = pts[min(k + 4, len(pts) - 1)] - start
        ang = math.atan2(d[1], d[0]) + rng.choice([-1, 1]) * rng.uniform(0.35, 0.9)
        ln = rng.uniform(0.15, 0.4) * np.linalg.norm(np.array(p1) - np.array(p0))
        end = start + np.array([math.cos(ang), math.sin(ang)]) * ln
        sub = bolt(rng, start, end, rough, max(depth - 2, 2), 0)[0][0]
        out.append((sub, rng.uniform(0.35, 0.6)))
    return out


def crane(d, cx, base, h, k=1.0):
    """A harbour crane's silhouette (two A-frame legs, the boom reaching out to the right over the
    water, its apex with tie bars) standing on y = base, h px tall, into an ImageDraw (1x units)."""
    top = base - h
    lw = max(1, int(1.6 * SS * k))
    for lx in (cx - 0.28 * h, cx + 0.06 * h):
        d.polygon(sc([(lx - 0.05 * h, base), (lx + 0.02 * h, top), (lx + 0.07 * h, top), (lx + 0.12 * h, base)]), fill=255)
        d.polygon(sc([(lx - 0.02 * h, base), (lx + 0.05 * h, base - 0.12 * h), (lx + 0.09 * h, base)]), fill=0)
    d.rectangle(sc([(cx - 0.45 * h, top - 0.06 * h), (cx + 0.95 * h, top)]), fill=255)        # the boom
    d.rectangle(sc([(cx - 0.42 * h, top - 0.14 * h), (cx - 0.2 * h, top - 0.06 * h)]), fill=255)  # the machine house
    ap = (cx - 0.08 * h, top - 0.38 * h)
    d.line(sc([ap, (cx - 0.12 * h, top - 0.06 * h)]), fill=255, width=lw)
    d.line(sc([ap, (cx + 0.95 * h, top - 0.06 * h)]), fill=255, width=lw)
    d.line(sc([ap, (cx + 0.45 * h, top - 0.06 * h)]), fill=255, width=lw)
    d.line(sc([ap, (cx - 0.45 * h, top - 0.06 * h)]), fill=255, width=lw)
    d.line(sc([(cx + 0.62 * h, top), (cx + 0.62 * h, top + 0.3 * h)]), fill=255, width=max(1, lw // 2))
    d.rectangle(sc([(cx + 0.57 * h, top + 0.3 * h), (cx + 0.67 * h, top + 0.36 * h)]), fill=255)
    return ap


def thunderhead(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    col = vgrad([(0.0, (10, 7, 24)), (0.6, (26, 16, 52)), (0.86, (48, 30, 82)), (1.0, (22, 14, 40))], v)
    col *= (0.6 + 0.4 * smoothstep(0.0, 0.7, u))[..., None]
    sx, sy = 0.83 * W, 0.5 * H                     # where the bolt leaves the cloud
    # the cloud bank: a height field of soft spheres (billows), lit from the strike inside it
    hgt = np.zeros_like(u)
    for _ in range(90):
        cx = W * rng.uniform(-0.05, 1.05)
        sag = 0.2 * math.exp(-((cx / W - 0.82) / 0.16) ** 2)
        cy = H * (rng.uniform(-0.25, 0.22) + sag)
        r = rng.uniform(12, 40) * (1.25 if cy > 0.15 * H else 1.0)
        q = np.clip(1 - (np.hypot(xs - cx, ys - cy) / r) ** 2, 0, 1)
        hgt = np.maximum(hgt, np.sqrt(q) * r)
    hgt = np.maximum(hgt, 40 * smoothstep(0.2, -0.1, v))
    detail = noise(rng, 30, 10) * 0.5 + noise(rng, 70, 24) * 0.3 + noise(rng, 140, 46) * 0.2
    hgt = hgt + 7.0 * detail * smoothstep(0, 8, hgt)
    cloud = smoothstep(0.5, 3.0, hgt)
    gy, gx = np.gradient(blur(hgt, 0.7), 1.0 / SS)
    nz = 1.0 / np.sqrt(gx ** 2 + gy ** 2 + 1.0)
    nx, ny = -gx * nz, -gy * nz
    lx, ly = sx - xs, sy - ys + 20
    ll = np.hypot(lx, ly) + 1e-3
    lam = np.clip(nx * lx / ll * 0.8 + ny * ly / ll * 0.8 + nz * 0.35, 0, 1)
    near = np.exp(-(np.hypot(xs - sx, (ys - sy) * 1.3) / (0.26 * W)) ** 2) * smoothstep(0.12 * H, 0.5 * H, ys)
    sky_lit = np.clip(-ny * 0.6 + nz * 0.3, 0, 1)                     # a little light from above
    base = vgrad([(0.0, (14, 10, 30)), (1.0, (30, 22, 56))], np.clip(v / 0.6, 0, 1))
    base *= (0.8 + 0.3 * detail)[..., None]
    col = col * (1 - cloud[..., None]) + base * cloud[..., None]
    add(col, cloud * sky_lit * smoothstep(0.0, 0.5, u), (50, 40, 96), 0.4)
    add(col, cloud * lam * near * (0.8 + 0.4 * detail), (205, 165, 255), 1.0)
    add(col, cloud * near * 0.5, (110, 70, 220), 0.55)
    add(col, np.exp(-(np.hypot(xs - sx, (ys - sy) * 1.4) / (0.06 * W)) ** 2), (235, 220, 255), 0.7)
    # the harbour under the storm: container stacks, two cranes and their red lamps
    hb = layer()
    dh = ImageDraw.Draw(hb)
    x = -5.0
    while x < W + 5:
        bw = rng.uniform(12, 30)
        n_ = int(rng.integers(1, 5))
        for r_ in range(n_):
            dh.rectangle(sc([(x, 0.95 * H - 6.0 * (r_ + 1)), (x + bw, H + 5)]), fill=255)
        x += bw + rng.uniform(1, 5)
    lamps = []
    for cx, ch in ((0.42 * W, 0.34 * H), (0.62 * W, 0.42 * H)):
        lamps.append(crane(dh, cx, 0.95 * H, ch))
    dh.rectangle(sc([(-5, 0.95 * H), (W + 5, H + 5)]), fill=255)
    hm = to_f(hb)
    col = mix(col, hm, (8, 6, 16))
    edge = np.clip(hm - ndimage.shift(hm, (1.0 * SS, -0.6 * SS), order=1), 0, 1)
    add(col, edge * np.exp(-((xs - 0.79 * W) / (0.24 * W)) ** 2), (190, 160, 255), 0.9)
    lp = layer()
    dl = ImageDraw.Draw(lp)
    for ax, ay in lamps:
        dl.ellipse(sc([(ax - 1.2, ay - 1.2), (ax + 1.2, ay + 1.2)]), fill=255)
    lpf = to_f(lp)
    add(col, lpf, (255, 90, 70), 1.0)
    add(col, blur(lpf, 2.5), (255, 40, 30), 1.4)
    # the bolt: a white core, a violet glow, forks
    bl, glow = layer(), layer()
    db, dg = ImageDraw.Draw(bl), ImageDraw.Draw(glow)
    for pts, k in bolt(rng, (sx, sy), (0.785 * W, 0.95 * H), 0.17, 6, 4):
        q = sc([tuple(p) for p in pts])
        db.line(q, fill=int(255 * k), width=max(1, int((1.8 if k == 1.0 else 1.0) * SS)), joint="curve")
        dg.line(q, fill=int(255 * k), width=int(5 * SS), joint="curve")
    bb = to_f(bl)
    add(col, blur(to_f(glow), 7.0), (130, 80, 255), 1.1)
    add(col, blur(bb, 1.8), (200, 180, 255), 1.6)
    add(col, bb, (255, 255, 255), 1.0)
    add(col, np.exp(-(np.hypot(xs - 0.785 * W, (ys - 0.95 * H) * 2.5) / 26) ** 2), (230, 210, 255), 0.7)
    # rain slanting out of the cloud, lit near the strike
    rain = layer()
    dr = ImageDraw.Draw(rain)
    for _ in range(300):
        x, y = W * rng.uniform(0.2, 1.12), H * rng.uniform(0.15, 1.0)
        ln = rng.uniform(5, 13)
        dr.line(sc([(x, y), (x - ln * 0.3, y + ln)]), fill=int(255 * rng.uniform(0.2, 0.6)), width=1)
    rn = to_f(rain) * (1 - cloud)
    add(col, rn, (140, 130, 200), 0.3)
    add(col, rn * np.exp(-(np.hypot(xs - sx, ys - sy) / (0.35 * W)) ** 2), (210, 200, 255), 0.6)
    return col


# ---------------------------------------------------------------- 10 AURORA
def aurora(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    lake_y = 0.84 * H
    col = vgrad([(0.0, (2, 5, 14)), (0.5, (4, 14, 28)), (0.8, (8, 28, 42)), (1.0, (4, 12, 22))], v)
    col *= (0.6 + 0.4 * smoothstep(0.0, 0.7, u))[..., None]
    # stars, a few with a halo
    st = layer()
    dst = ImageDraw.Draw(st)
    for _ in range(150):
        x, y = W * rng.random(), lake_y * rng.random() ** 1.2
        r = rng.uniform(0.3, 0.75) if rng.random() < 0.94 else rng.uniform(0.9, 1.4)
        dst.ellipse(sc([(x - r, y - r), (x + r, y + r)]), fill=int(255 * rng.uniform(0.25, 0.9)))
    s_ = to_f(st) * smoothstep(0.08, 0.5, u)
    add(col, s_, (220, 240, 255), 0.85)
    add(col, blur(s_, 1.5), (120, 200, 255), 0.45)

    def curtain(x0, y0, x1, y1, bend, folds, height, seed_cells, k):
        """A curtain of the aurora along a bending line from (x0, y0) to (x1, y1) (fractions):
        brightest and green at its lower edge (a thin pink fringe under it), rays rising from it
        and fading to violet, brighter where it folds (seen edge-on). Its rays die out toward the
        top of the card, where the name sits."""
        t = np.clip((u - x0) / (x1 - x0), -0.3, 1.3)
        edge = (y0 + (y1 - y0) * t + bend * np.sin(t * math.pi) + folds * np.sin(t * math.pi * 3.2 + 0.4)) * H
        edge = edge + 4 * noise(rng, seed_cells, 1)[0:1, :] + 1.6 * np.sin(xs / 7.0 + 3 * noise(rng, 12, 1)[0:1, :])
        slope = np.abs(np.gradient(edge[0], 1.0 / SS))[None, :]
        above = edge - ys
        rays = np.clip(noise(rng, 150, 1)[0:1, :] * 0.6 + noise(rng, 60, 1)[0:1, :] * 0.4 + 0.55, 0, 1) ** 2
        prof = np.where(above >= 0, np.exp(-above / (height * (0.55 + 0.6 * rays))), np.exp(-(above / 3.0) ** 2))
        prof *= 0.12 + 0.88 * smoothstep(0.06 * H, 0.46 * H, ys)
        span = smoothstep(x0 - 0.08, x0 + 0.1, u) * (1 - smoothstep(x1 - 0.06, x1 + 0.12, u))
        a = prof * span * (0.45 + 0.75 * rays) * (1 + 1.2 * smoothstep(0.3, 1.2, slope)) * k
        hue = np.clip(above / (height * 1.5), 0, 1)
        c = vgrad([(0.0, (140, 255, 200)), (0.3, (46, 230, 170)), (0.65, (34, 150, 200)), (1.0, (120, 70, 215))], hue)
        fringe = np.exp(-((above + 3.0) / 2.4) ** 2) * span * k * (0.1 + 0.25 * rays)
        return a, c, fringe
    glow = np.zeros_like(col)
    pink = np.zeros_like(u)
    for args in ((0.56, 0.56, 1.1, 0.44, -0.04, 0.02, 20, 13, 0.55),      # the far one, higher and fainter
                 (0.34, 0.74, 1.04, 0.52, -0.08, 0.035, 28, 9, 1.3)):     # the near one, folding
        a, c, fr = curtain(*args)
        glow += c * a[..., None]
        pink += fr
    sky = (ys < lake_y)[..., None]
    col += (glow + pink[..., None] * np.array([255, 70, 160], np.float32)) * sky + blur(glow, 7.0) * 0.5 * sky
    # two ranges of mountains: snow caps with gullies, the slopes that face the aurora lit green
    def peaks(base, amp, n):
        xp = np.linspace(-20, W + 20, n)
        yp = base * H - amp * np.abs(rng.standard_normal(n)) ** 0.8
        yp[::2] += amp * 0.35
        return np.interp(xs[0], xp, yp)[None, :]
    for base, amp, n, colr, snow_k in ((0.78, 22, 17, (9, 22, 34), 0.45), (0.84, 15, 12, (4, 11, 19), 0.75)):
        top = peaks(base, amp, n)
        m = blur((ys > top).astype(np.float32) * (ys < lake_y + 2), 0.5)
        rock = np.asarray(colr, np.float32) * (1.15 - 0.35 * smoothstep(0, 30, ys - top) + 0.15 * noise(rng, 90, 30))[..., None]
        col = col * (1 - m[..., None]) + rock * m[..., None]
        add(col, np.exp(-((ys - (base * H + 2)) / 4.0) ** 2) * m, (20, 60, 70), 0.5)     # mist at its foot
        face = np.gradient(top[0], 1.0 / SS)[None, :]            # > 0: the slope falls to the right
        depth = 3.0 + 9.0 * np.clip(noise(rng, 40, 1)[0:1, :] * 0.8 + 0.5, 0, 1) * (0.6 + 0.4 * np.abs(np.sin(xs / 3.1)))
        snow = smoothstep(depth, depth * 0.4, ys - top) * m
        lit = 0.25 + 0.75 * smoothstep(-0.2, 0.6, face) * (0.35 + 0.65 * smoothstep(0.3, 0.9, u))
        col += (snow * snow_k * lit)[..., None] * np.array([120, 210, 190], np.float32)
    # pines on the near shore, black
    col = mix(col, pines(rng, lake_y + 1, 7, 18, 4.0, (0.55 * W, W + 10)) * (ys < lake_y + 2), (2, 6, 11))
    # the frozen lake: everything above mirrored, broken by ripples, the aurora's light streaked
    # down across it
    my = 2 * lake_y - ys
    ripple = 1.4 * np.sin(ys * 1.7 + 4 * noise(rng, 20, 3))
    refl = np.stack([ndimage.map_coordinates(col[..., ch], [np.clip(my, 0, H - 1) * SS, np.clip(xs + ripple, 0, W - 1) * SS], order=1)
                     for ch in range(3)], -1)
    lake = (ys >= lake_y)[..., None]
    col = np.where(lake, refl * 0.5 + np.array([3, 9, 16], np.float32), col)
    streak = ndimage.gaussian_filter(glow, (0, 2.0 * SS, 0)).mean(axis=0)[None, :, :]   # the aurora's light per column
    fall = np.exp(-(ys - lake_y) / 14.0)[..., None] * lake
    col += streak * fall * (0.5 + 0.5 * np.sin(ys * 2.3 + 2 * noise(rng, 30, 4))[..., None] ** 2) * 2.2
    add(col, np.exp(-((ys - lake_y) / 0.9) ** 2) * smoothstep(0.25, 0.85, u), (150, 255, 220), 0.3)
    return col


# ---------------------------------------------------------------- 11 OVERDRIVE
def overdrive(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    hz, vx = 0.66 * H, 0.78 * W                 # the horizon; the vanishing point under the sun
    sky = vgrad([(0.0, (7, 3, 24)), (0.45, (26, 6, 56)), (1.0, (96, 16, 100))], np.clip(v / 0.66, 0, 1))
    floor = vgrad([(0.0, (30, 6, 52)), (0.3, (14, 4, 30)), (1.0, (5, 2, 14))], np.clip((ys - hz) / (H - hz), 0, 1))
    above = (ys < hz)[..., None]
    col = np.where(above, sky, floor)
    col *= (0.6 + 0.4 * smoothstep(0.0, 0.7, u))[..., None]
    st = layer()
    dst = ImageDraw.Draw(st)
    for _ in range(70):
        x, y = W * rng.random(), hz * rng.random() ** 1.5 * 0.85
        r = rng.uniform(0.3, 0.8)
        dst.ellipse(sc([(x - r, y - r), (x + r, y + r)]), fill=int(255 * rng.uniform(0.2, 0.8)))
    add(col, to_f(st) * smoothstep(0.1, 0.5, u) * above[..., 0], (255, 200, 255), 0.7)
    # the sun: hot orange on top to magenta, cut by slots that widen toward the horizon, a halo
    sr, sy = 0.27 * H, hz + 2
    d = np.hypot(xs - vx, ys - sy)
    disc = np.clip((sr - d) * SS * 0.5 + 0.5, 0, 1)
    t = np.clip((ys - (sy - sr)) / sr, 0, 1)
    face = vgrad([(0.0, (255, 178, 74)), (0.45, (255, 86, 112)), (1.0, (226, 34, 160))], t)
    slots = np.ones_like(u)
    for k in range(6):
        y0 = sy - sr * (0.62 - 0.115 * k)
        hgt = 0.9 + 0.75 * k
        slots *= 1 - np.clip(1 - np.abs(ys - y0) / (hgt * 0.5), 0, 1) ** 0.5 * (np.abs(ys - y0) < hgt * 0.5)
    out = np.maximum(d - sr, 0)
    add(col, np.exp(-out / 16.0) * (d > sr) * above[..., 0], (200, 30, 120), 0.55)
    add(col, np.exp(-out / 60.0) * (d > sr) * above[..., 0], (120, 20, 110), 0.4)
    col = col * (1 - (disc * slots * above[..., 0])[..., None]) + face * (disc * slots * above[..., 0])[..., None]
    # wireframe mountains on the horizon: a dark violet body, cyan edges, a faint mesh inside
    mm, wire, ridge = layer(), layer(), layer()
    dm, dw, dr = ImageDraw.Draw(mm), ImageDraw.Draw(wire), ImageDraw.Draw(ridge)
    for x0, x1, hmax in ((0.3 * W, 0.7 * W, 0.2 * H), (0.84 * W, 1.06 * W, 0.15 * H)):
        n = 9
        xp = np.linspace(x0, x1, n)
        yp = hz - hmax * (np.sin(np.linspace(0, math.pi, n)) ** 0.7) * rng.uniform(0.45, 1.0, n)
        yp[0] = yp[-1] = hz
        top = list(zip(xp, yp))
        dm.polygon(sc(top + [(x1, hz + 1), (x0, hz + 1)]), fill=255)
        mid = [(x, hz - (hz - y) * 0.45 + rng.uniform(-2, 2)) for x, y in top]
        for a, b in zip(top[:-1], top[1:]):
            dr.line(sc([a, b]), fill=255, width=max(1, int(1.1 * SS)))
        for i in range(n - 1):
            dw.line(sc([top[i], mid[i + 1]]), fill=255, width=1)
            dw.line(sc([mid[i], mid[i + 1]]), fill=255, width=1)
            dw.line(sc([mid[i], (xp[i] + (xp[i + 1] - xp[i]) * 0.5, hz)]), fill=255, width=1)
            dw.line(sc([top[i], mid[i]]), fill=255, width=1)
    col = mix(col, to_f(mm), (22, 6, 46))
    add(col, to_f(wire) * to_f(mm), (60, 200, 255), 0.35)
    rg = to_f(ridge)
    add(col, rg, (120, 240, 255), 0.9)
    add(col, blur(rg, 2.0), (0, 170, 255), 0.8)
    # the grid floor: lines converging on the vanishing point and rungs closing in toward the
    # horizon, neon magenta, misted at the horizon; the sun's light streaked across it
    gl = layer()
    dg = ImageDraw.Draw(gl)
    for j in range(-26, 27):
        dg.line(sc([(vx, hz), (vx + j * 34.0, H + 40)]), fill=255, width=max(1, int(0.9 * SS)))
    for k in range(14):
        y = hz + 0.42 * H / (1 + 0.55 * k) - 0.06 * H
        if y > hz:
            dg.line(sc([(-5, y), (W + 5, y)]), fill=255, width=max(1, int(0.9 * SS)))
    g = to_f(gl) * (ys > hz) * smoothstep(hz, hz + 0.16 * H, ys)
    add(col, g, (255, 60, 210), 0.95)
    add(col, blur(g, 2.2), (220, 30, 200), 1.3)
    streak = np.exp(-((xs - vx) / (0.1 * W)) ** 2) * np.exp(-(ys - hz) / (0.14 * H)) * (ys >= hz)
    add(col, streak, (255, 90, 150), 0.6)
    add(col, np.exp(-((ys - hz) / 1.2) ** 2), (255, 150, 220), 0.9 * 1.0)
    add(col, np.exp(-((ys - hz) / 6.0) ** 2) * smoothstep(0.1, 0.8, u), (200, 40, 160), 0.5)
    # light trails racing in from the left low over the floor
    for colr, glo, n in (((150, 245, 255), (0, 160, 255), 3), ((255, 170, 240), (255, 40, 190), 2)):
        tr = layer()
        dt = ImageDraw.Draw(tr)
        for _ in range(n):
            y = hz + rng.uniform(0.08, 0.3) * H
            x1 = W * rng.uniform(0.4, 0.66)
            x0 = x1 - W * rng.uniform(0.25, 0.45)
            y1 = y - (y - hz) * 0.1
            for i in range(24):                    # the tail fades out behind the head
                a, b = i / 24, (i + 1) / 24
                dt.line(sc([(x0 + (x1 - x0) * a, y + (y1 - y) * a), (x0 + (x1 - x0) * b, y + (y1 - y) * b)]),
                        fill=int(255 * b ** 2), width=max(1, int(1.2 * SS)))
            dt.ellipse(sc([(x1 - 1.3, y1 - 1.3), (x1 + 1.3, y1 + 1.3)]), fill=255)
        trf = to_f(tr)
        add(col, trf, colr, 0.9)
        add(col, blur(trf, 2.2), glo, 1.1)
    # faint scanlines over everything
    col *= (1 - 0.06 * (np.sin(ys * math.pi * 1.0) ** 8))[..., None]
    return col


# ---------------------------------------------------------------- 12 CHAMPION
make_icon.PALETTES.setdefault("champion_gold", {
    "top": (255, 238, 160), "bottom": (214, 128, 22), "ring": ((255, 214, 90), (200, 120, 20)),
    "ear": (112, 56, 10), "eye": (96, 214, 255), "glint": (255, 255, 255), "seam": (120, 70, 8)})


def leaf(d, cx, cy, ang, ln, wd, fill):
    """An almond leaf from (cx, cy) pointing at ang (radians), ln long, wd wide (1x units)."""
    ux, uy = math.cos(ang), math.sin(ang)
    px, py = -uy, ux
    pts = []
    for i in range(13):
        t = i / 12
        w_ = math.sin(t * math.pi) ** 0.8 * wd * 0.5
        pts.append((cx + ux * ln * t + px * w_, cy + uy * ln * t + py * w_))
    for i in range(11, 0, -1):
        t = i / 12
        w_ = math.sin(t * math.pi) ** 0.8 * wd * 0.5
        pts.append((cx + ux * ln * t - px * w_ * 0.8, cy + uy * ln * t - py * w_ * 0.8))
    d.polygon(sc(pts), fill=fill)


def champion(rng):
    xs, ys = grid()
    u, v = xs / W, ys / H
    ex, ey, er = 0.8 * W, 0.6 * H, 0.3 * H           # the emblem's centre, the wreath's radius
    d = np.hypot(xs - ex, (ys - ey) * 1.1)
    col = vgrad([(0.0, (40, 88, 200)), (0.3, (18, 44, 132)), (0.7, (8, 18, 70)), (1.0, (4, 8, 34))], np.clip(d / (0.8 * W), 0, 1))
    # a burst of rays from behind the emblem, turning slowly from blue to gold near it
    ang = np.arctan2(ys - ey, xs - ex)
    rays = smoothstep(-0.2, 0.2, np.sin(ang * 18 + 0.5)) * (0.6 + 0.4 * smoothstep(-0.5, 0.5, np.sin(ang * 5 + 1.0)))
    low = 0.35 + 0.65 * smoothstep(0.1 * H, 0.55 * H, ys)          # quieter where the name sits
    add(col, rays * np.exp(-d / (0.42 * W)) * low, (60, 120, 230), 0.4)
    add(col, rays * np.exp(-d / (0.12 * W)) * low, (255, 200, 90), 0.35)
    add(col, np.exp(-(d / (0.12 * W)) ** 2) * low, (120, 170, 255), 0.6)
    # the laurel wreath: two gold branches round the emblem, leaves lit from the upper left
    lv, lv_hi = layer(), layer()
    dl, dh = ImageDraw.Draw(lv), ImageDraw.Draw(lv_hi)
    for side in (-1, 1):
        n = 9
        for i in range(n):
            t = i / (n - 1)
            a = math.radians(100 + 135 * t) if side < 0 else math.radians(80 - 135 * t)
            r = er * (1.0 - 0.04 * t)
            cx, cy = ex + math.cos(a) * r, ey + math.sin(a) * r
            tang = a + (math.pi / 2 if side < 0 else -math.pi / 2)
            size = 1.0 - 0.45 * t
            for off, k in ((-0.55, 1), (0.55, 0)):
                la = tang + off * side * -1
                fill = 255 if k else 190
                leaf(dl, cx, cy, la, 22 * size, 9 * size, fill)
                leaf(dh, cx + 0.6, cy - 0.6, la, 22 * size * 0.8, 9 * size * 0.35, 255)
        # the stem
        pts = []
        for i in range(30):
            t = i / 29
            a = math.radians(100 + 135 * t) if side < 0 else math.radians(80 - 135 * t)
            r = er * (1.0 - 0.04 * t) - 1.5
            pts.append((ex + math.cos(a) * r, ey + math.sin(a) * r))
        dl.line(sc(pts), fill=150, width=int(1.6 * SS), joint="curve")
    lvf, hif = to_f(lv), to_f(lv_hi)
    gold = vgrad([(0.0, (255, 226, 130)), (0.5, (230, 160, 40)), (1.0, (150, 80, 12))], np.clip((ys - (ey - er)) / (2 * er), 0, 1))
    shade = np.where(lvf > 0.9, 1.0, 0.7)
    col = mix(col, blur((lvf > 0).astype(np.float32), 1.0) * 0.7, (6, 10, 30))       # a soft shadow under the leaves
    col = col * (1 - np.clip(lvf * 1.4, 0, 1)[..., None]) + (gold * shade[..., None]) * np.clip(lvf * 1.4, 0, 1)[..., None]
    add(col, hif * lvf, (255, 240, 190), 0.35)
    # the ribbon tying the branches under the emblem
    rb = layer()
    drb = ImageDraw.Draw(rb)
    bx, by = ex, ey + er + 2
    drb.polygon(sc([(bx - 3, by - 3), (bx - 22, by + 12), (bx - 17, by + 2), (bx - 26, by - 4), (bx, by - 6)]), fill=255)
    drb.polygon(sc([(bx + 3, by - 3), (bx + 22, by + 12), (bx + 17, by + 2), (bx + 26, by - 4), (bx, by - 6)]), fill=255)
    drb.ellipse(sc([(bx - 5, by - 8), (bx + 5, by + 1)]), fill=255)
    rbf = to_f(rb)
    col = mix(col, rbf, (200, 26, 44))
    add(col, rbf * smoothstep(by + 4, by - 8, ys), (255, 120, 110), 0.4)
    # the wolf: the game's low-poly head (tools/media/make_icon.py) in gold, its eyes glowing
    em = make_icon.draw_emblem(256, outline=True, crosshair=False, palette="champion_gold")
    ea = np.asarray(em).astype(np.float32) / 255.0
    es = er * 1.45
    rgb = np.stack([place(ea[..., c], ex - es / 2, ey - es / 2 - 2, es, es, xs, ys) for c in range(3)], -1) * 255
    al = np.clip(place(ea[..., 3], ex - es / 2, ey - es / 2 - 2, es, es, xs, ys), 0, 1)
    add(col, blur(al, 4.0), (255, 190, 80), 0.5)
    col = col * (1 - al[..., None]) + rgb * al[..., None]
    # confetti at three depths: far specks, mid flakes, near blurred ones
    cf = np.zeros_like(col)
    palette = [(255, 214, 90), (255, 255, 255), (110, 190, 255), (255, 120, 120)]
    for depth, n, sz, bl, k in ((0, 60, 1.2, 0.0, 0.6), (1, 26, 2.4, 0.0, 0.9), (2, 7, 5.0, 2.2, 0.55)):
        for _ in range(n):
            x = W * (0.38 + 0.62 * rng.random() ** 0.8)
            y = H * rng.uniform(0.02, 1.0)
            if y < 0.45 * H and depth > 0 and rng.random() < 0.6:
                y += 0.45 * H
            c = palette[int(rng.integers(len(palette)))]
            m_ = layer()
            a = rng.uniform(0, math.pi)
            w_, h_ = sz * rng.uniform(0.8, 1.3), sz * rng.uniform(0.35, 0.6)
            pts = [(x + math.cos(a) * dx - math.sin(a) * dy, y + math.sin(a) * dx + math.cos(a) * dy)
                   for dx, dy in ((-w_, -h_), (w_, -h_), (w_, h_), (-w_, h_))]
            ImageDraw.Draw(m_).polygon(sc(pts), fill=255)
            mf = to_f(m_)
            if bl:
                mf = blur(mf, bl)
            cf += mf[..., None] * np.asarray(c, np.float32) * k * (0.5 if y < 0.42 * H else 1.0)
    col += cf
    return col


BANNERS = [ember_ridge, gold_rush, hive, contour, shards, scope, night_alpha, blood_moon, thunderhead, aurora,
           overdrive, champion]


# ---------------------------------------------------------------- outputs
def write_import(path):
    """2D art import: lossy WebP (the art is soft light and gradients: at 0.86 it looks the same and
    is a tenth of the size), mipmaps (the banner picker draws them smaller), never VRAM.
    Writes a new .import (Godot fills in the uid and the rest on import) or fixes these keys."""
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
    for n, fn in enumerate(BANNERS, start=1):
        img = finish(fn(np.random.default_rng(1000 + n)), 2000 + n)
        path = os.path.join(out, "banner_%d.png" % n)
        same = os.path.exists(path) and np.array_equal(np.asarray(Image.open(path).convert("RGB")), np.asarray(img))
        if not same:
            img.save(path, optimize=True)
        if in_project:
            write_import(path)
        paths.append(path)
        print("%s %s  %s  %.0f KB" % ("same " if same else "wrote", path, NAMES[n - 1], os.path.getsize(path) / 1024))
    if preview:
        sheet = Image.new("RGB", (2 * W + 48, (len(paths) + 1) // 2 * (H + 40) + 16), (40, 42, 48))
        d = ImageDraw.Draw(sheet)
        for i, p in enumerate(paths):
            x, y = 16 + (i % 2) * (W + 16), 16 + (i // 2) * (H + 40)
            sheet.paste(Image.open(p), (x, y))
            # a mock avatar and name where the profile page puts them
            d.ellipse([x + 24, y + 52, x + 120, y + 148], fill=(60, 62, 70), outline=(255, 194, 14), width=3)
            d.text((x + 136, y + 84), "PLAYER NAME", fill=(255, 255, 255))
            d.text((x + 136, y + 102), "LV 12", fill=(255, 194, 14))
            d.text((x, y + H + 6), "banner_%d  %s" % (i + 1, NAMES[i]), fill=(255, 220, 120))
        sheet.save(preview)
        print("preview", preview)


if __name__ == "__main__":
    main()
