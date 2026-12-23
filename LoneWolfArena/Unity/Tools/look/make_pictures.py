#!/usr/bin/env python3
"""The game's own small pictures, drawn by this script from numbers alone (numpy + Pillow): no photo, no model, no outside
service. Deterministic: every run gives the same files.

  profile pictures   night_mask NIGHT SHIFT, howler MOONRISE, frostbite DOWNPOUR, neon_fang NEON SIGN, feral HOT WORK,
                     claw_mark THREE HITS, visor VISOR, toxic TOXIC (256 x 256; the file names are the saved ids and stay)
  name cards         banner_7 NIGHT TRAIN, banner_8 BLOOD MOON, banner_9 THUNDERHEAD, banner_12 CHAMPION (600 x 200; the
                     player's name stands on the left half, which stays calm)
  the aura           aura_wolf: a wave of light behind the shoulder (512 x 512, one channel: the shader gives it its colour)
  the badge          badge_elim: the mark of an elimination (384 x 384, see-through round it)

They are of one place and one hour: working India in the monsoon, low warm light under slate clouds, wet ground, river
water, brick and zinc. Each is one big shape with a dark outline, one bright accent, light from one side, and reads at
44 px. No animal, no skull, no words, no sign of a real brand, army or faith.

The files go to Unity's Assets/WolfArena/Resources/Art; their .meta stay as they are (UiArtTests names every picture that
is not the first game's any more). A file whose pixels did not change is not written again.
usage: python3 Tools/look/make_pictures.py [name ...] [--out folder] [--check]   (no name: all of them; --check writes
nothing and says which files are not what this script draws). Its test: python3 Tools/look/test_make_pictures.py"""
from __future__ import annotations

import math
import os
import sys
from contextlib import contextmanager

import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Art"))
F = np.float32


# ================================================================ colours: painted in linear light, written as sRGB
def lin(c):
    """An sRGB colour ('0FA69B', or three numbers 0..255) as linear light."""
    if isinstance(c, str):
        c = [int(c[i:i + 2], 16) for i in (0, 2, 4)]
    c = np.asarray(c, float) / 255.0
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4).astype(F)


def srgb(a):
    a = np.clip(a, 0.0, 1.0)
    return np.where(a <= 0.0031308, a * 12.92, 1.055 * a ** (1 / 2.4) - 0.055)


CLAY, RIVER, CREAM, SLATE = lin("8F8069"), lin("6B7F70"), lin("CFC4AB"), lin("6E787C")
BRICK, BOTTLE, INK = lin("96685A"), lin("55695C"), lin("0E2329")
TEAL, VERMILION, MARIGOLD = lin("0FA69B"), lin("E8452C"), lin("F0A21C")
PALE = lin("F3EBD8")


# ================================================================ small mathematics
def smooth(a, b, x):
    """0 below a, 1 above b (or the other way round), soft between."""
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def ramp(stops, t):
    """Colours between stops [(position, linear colour)], position by position."""
    pos = [p for p, _ in stops]
    return np.stack([np.interp(t, pos, [float(c[k]) for _, c in stops]) for k in range(3)], -1).astype(F)


def curve(points, n=14, closed=False):
    """A Catmull-Rom line through the points; a point with a third value is a corner."""
    pts = [(float(p[0]), float(p[1]), len(p) > 2) for p in points]
    if closed:
        pts = pts + [pts[0]]
    out = []
    for i in range(len(pts) - 1):
        p1, p2 = pts[i], pts[i + 1]
        if p1[2]:
            p0 = p1
        elif i > 0:
            p0 = pts[i - 1]
        else:
            p0 = pts[-2] if closed else p1
        if p2[2]:
            p3 = p2
        elif i + 2 < len(pts):
            p3 = pts[i + 2]
        else:
            p3 = pts[1] if closed else p2
        for k in range(n):
            t = k / n
            t2, t3 = t * t, t * t * t
            out.append(tuple(0.5 * (2 * p1[j] + (p2[j] - p0[j]) * t + (2 * p0[j] - 5 * p1[j] + 4 * p2[j] - p3[j]) * t2
                                    + (3 * p1[j] - p0[j] - 3 * p2[j] + p3[j]) * t3) for j in (0, 1)))
    if not closed:
        out.append((pts[-1][0], pts[-1][1]))
    return out


def turn(pts, angle, at=(0.0, 0.0), k=1.0, to=None):
    """The points turned by `angle` degrees round `at`, k times as big, moved so that `at` lies on `to`."""
    c, s = math.cos(math.radians(angle)) * k, math.sin(math.radians(angle)) * k
    tx, ty = to if to is not None else at
    return [(tx + (p[0] - at[0]) * c - (p[1] - at[1]) * s, ty + (p[0] - at[0]) * s + (p[1] - at[1]) * c) + tuple(p[2:]) for p in pts]


def _kernel(sigma):
    r = max(1, int(math.ceil(3 * sigma)))
    k = np.exp(-0.5 * (np.arange(r + 1) / sigma) ** 2)
    return (k / (k[0] + 2 * k[1:].sum())).astype(F)


def _conv(a, k, axis):
    r = len(k) - 1
    pad = [(0, 0)] * a.ndim
    pad[axis] = (r, r)
    p = np.pad(a, pad, mode="edge")
    n = a.shape[axis]

    def cut(i):
        s = [slice(None)] * a.ndim
        s[axis] = slice(r + i, r + i + n)
        return p[tuple(s)]
    out = cut(0) * k[0]
    for i in range(1, r + 1):
        out += (cut(i) + cut(-i)) * k[i]
    return out


def _resize(a, w, h, how):
    return np.asarray(Image.fromarray(np.ascontiguousarray(a, F)).resize((w, h), how), F)


def _gauss1(a, sigma, axis):
    """The blur along one axis; a wide one is worked out on fewer cells."""
    down = 1
    while sigma / down > 5.0:
        down *= 2
    if down == 1:
        return _conv(a, _kernel(sigma), axis)
    n = a.shape[axis]
    pad = [(0, 0), (0, 0)]
    pad[axis] = (0, -n % down)
    p = np.pad(a, pad, mode="edge")
    size = [p.shape[1], p.shape[0]]
    size[1 - axis] //= down
    small = _resize(p, size[0], size[1], Image.BOX)
    m = 4                                              # room round it, so that the edge goes on outside
    pad[axis] = (m, m)
    small = _conv(np.pad(small, pad, mode="edge"), _kernel(math.sqrt(max((sigma / down) ** 2 - 0.35, 0.05))), axis)
    size[1 - axis] = small.shape[axis] * down
    big = _resize(small, size[0], size[1], Image.BICUBIC)
    cut = [slice(None), slice(None)]
    cut[axis] = slice(m * down, m * down + n)
    return big[tuple(cut)].copy()


def gauss(a, sigma):
    """A Gaussian blur (sigma in cells of the array, or (across, down); the edges go on as they are)."""
    if a.ndim == 3:
        return np.stack([gauss(a[..., k], sigma) for k in range(a.shape[2])], -1)
    a = np.asarray(a, F)
    sx, sy = sigma if isinstance(sigma, tuple) else (sigma, sigma)
    for s, axis in ((sy, 0), (sx, 1)):
        if s > 0.05:
            a = _gauss1(a, s, axis)
    return a


# ================================================================ the board a picture is painted on
class Board:
    """w x h points, each ss x ss cells. Everything is given in points; `col` is linear light."""

    def __init__(self, w, h, ss):
        self.w, self.h, self.ss = w, h, ss
        self.H, self.W, self.ox, self.oy = h * ss, w * ss, 0, 0
        self.y, self.x = np.meshgrid((np.arange(self.H, dtype=F) + 0.5) / ss, (np.arange(self.W, dtype=F) + 0.5) / ss, indexing="ij")
        self.col = np.zeros((self.H, self.W, 3), F)

    @contextmanager
    def part(self, x0, y0, x1, y1):
        """A window of the board, to paint a small thing in faster: the same points, the same colours."""
        X0, X1 = max(0, int(x0 * self.ss)), min(self.W, int(x1 * self.ss) + 1)
        Y0, Y1 = max(0, int(y0 * self.ss)), min(self.H, int(y1 * self.ss) + 1)
        p = object.__new__(Board)
        p.ss, p.W, p.H, p.ox, p.oy = self.ss, X1 - X0, Y1 - Y0, self.ox + X0, self.oy + Y0
        p.w, p.h = p.W / self.ss, p.H / self.ss
        p.x, p.y, p.col = self.x[Y0:Y1, X0:X1], self.y[Y0:Y1, X0:X1], self.col[Y0:Y1, X0:X1].copy()
        yield p
        self.col[Y0:Y1, X0:X1] = p.col

    # ---------------- shapes
    def _im(self):
        im = Image.new("L", (self.W, self.H), 0)
        return im, ImageDraw.Draw(im)

    def _px(self, pts):
        return [(p[0] * self.ss - 0.5 - self.ox, p[1] * self.ss - 0.5 - self.oy) for p in pts]

    def shape(self, *polys, holes=()):
        """Filled polygons as a mask (0 or 1 in each cell), the holes cut out."""
        im, d = self._im()
        for p in polys:
            d.polygon(self._px(p), fill=255)
        for p in holes:
            d.polygon(self._px(p), fill=0)
        return np.asarray(im, F) / 255.0

    def line(self, pts, width, taper=None, closed=False, im=None):
        """A line with round ends, `width` points wide; taper: its width from the start (1) to the end (taper)."""
        own = im is None
        if own:
            im = self._im()
        d = im[1]
        q = self._px(list(pts) + ([pts[0]] if closed else []))
        n = len(q) - 1
        for i in range(n):
            k0 = 1.0 if taper is None else 1.0 + (taper - 1.0) * i / n
            k1 = 1.0 if taper is None else 1.0 + (taper - 1.0) * (i + 1) / n
            r0, r1 = width * k0 * self.ss / 2, width * k1 * self.ss / 2
            (x0, y0), (x1, y1) = q[i], q[i + 1]
            ln = math.hypot(x1 - x0, y1 - y0)
            if ln > 1e-6:
                nx, ny = (y0 - y1) / ln, (x1 - x0) / ln
                d.polygon([(x0 + nx * r0, y0 + ny * r0), (x1 + nx * r1, y1 + ny * r1), (x1 - nx * r1, y1 - ny * r1), (x0 - nx * r0, y0 - ny * r0)], fill=255)
            if r0 > 0.7:
                d.ellipse([x0 - r0, y0 - r0, x0 + r0, y0 + r0], fill=255)
            if i == n - 1 and r1 > 0.7:
                d.ellipse([x1 - r1, y1 - r1, x1 + r1, y1 + r1], fill=255)
        return np.asarray(im[0], F) / 255.0 if own else None

    def lines(self, many, width):
        """Many lines on one mask: [(points, width factor, taper)]."""
        im = self._im()
        for pts, k, taper in many:
            self.line(pts, width * k, taper, im=im)
        return np.asarray(im[0], F) / 255.0

    def disc(self, cx, cy, r, ry=None):
        """A round spot, its edge soft over one point."""
        ry = ry or r
        q = np.hypot((self.x - cx) / r, (self.y - cy) / ry)
        return np.clip((1 - q) * min(r, ry) + 0.5, 0, 1)

    def far(self, cx, cy, ky=1.0):
        return np.hypot(self.x - cx, (self.y - cy) * ky)

    def blur(self, a, sigma, down=None):
        """Blurred by `sigma` points (`down`: another width for up and down)."""
        return gauss(a, sigma * self.ss if down is None else (sigma * self.ss, down * self.ss))

    def soft(self, a, sigma=0.35):
        return gauss(a, sigma * self.ss)

    def shift(self, a, dx, dy):
        """The mask moved by dx, dy points (whole cells; the edge goes on)."""
        ix, iy = int(round(dx * self.ss)), int(round(dy * self.ss))
        p = np.pad(a, ((max(iy, 0), max(-iy, 0)), (max(ix, 0), max(-ix, 0))), mode="edge")
        return p[max(-iy, 0):max(-iy, 0) + self.H, max(-ix, 0):max(-ix, 0) + self.W]

    def depth(self, m, reach):
        """How deep a cell lies inside the mask (points, up to `reach`)."""
        R = int(math.ceil(reach * self.ss))
        inside = m > 0.5
        big = F(R + 1)
        up = np.where(inside, big, F(0))
        run = np.zeros(self.W, F)
        g = np.empty_like(up)
        run[:] = big
        for i in range(self.H):
            run = np.minimum(run + 1, big)
            run[~inside[i]] = 0
            g[i] = run
        run = np.full(self.W, big, F)
        for i in range(self.H - 1, -1, -1):
            run = np.minimum(run + 1, big)
            run[~inside[i]] = 0
            g[i] = np.minimum(g[i], run)
        g2 = g * g
        best = g2.copy()
        pad = np.pad(g2, ((0, 0), (R, R)), constant_values=float(big * big))
        for r in range(1, R + 1):
            np.minimum(best, pad[:, R + r:R + r + self.W] + F(r * r), out=best)
            np.minimum(best, pad[:, R - r:R - r + self.W] + F(r * r), out=best)
        return np.minimum(np.sqrt(best), R) / self.ss

    def edge(self, m, dx, dy):
        """The mask's rim on the side that faces (dx, dy), as wide as that way is long."""
        return np.clip(m - self.shift(m, -dx, -dy), 0, 1)

    # ---------------- noise
    def noise(self, seed, size, rough=0.55, octaves=4, stretch=(1.0, 1.0)):
        """Soft noise round 0 (about -1..1), its largest spots `size` points wide, `stretch` times as long each way."""
        rng = np.random.default_rng(seed)
        out = np.zeros((self.H, self.W), F)
        amp, total = 1.0, 0.0
        for o in range(octaves):
            sx, sy = size * stretch[0] / 2 ** o, size * stretch[1] / 2 ** o
            nx, ny = max(2, int(math.ceil(self.w / sx)) + 4), max(2, int(math.ceil(self.h / sy)) + 4)
            if sx * self.ss < 1.0 and sy * self.ss < 1.0:
                break
            g = rng.standard_normal((ny, nx)).astype(F)
            W, H = max(int(round(nx * sx * self.ss)), self.W + 2), max(int(round(ny * sy * self.ss)), self.H + 2)
            if W * H > 6e7:
                break
            box = (1.0, 1.0, 1.0 + self.W / W * nx, 1.0 + self.H / H * ny)
            z = np.asarray(Image.fromarray(g).resize((self.W, self.H), Image.BICUBIC, box=box), F)
            out += z * amp
            total += amp * amp
            amp *= rough
        return out / (1.6 * math.sqrt(total))

    # ---------------- paint
    def put(self, m, color, k=1.0):
        """Colour laid over (a colour, or a picture of colours)."""
        m = np.clip(m * k, 0, 1)[..., None]
        self.col = self.col * (1 - m) + np.asarray(color, F) * m

    def glow(self, m, color, k=1.0):
        """Light added."""
        self.col += (m * k)[..., None] * np.asarray(color, F)

    def dim(self, m, k=1.0):
        """Shade: what is there times 1 - m."""
        self.col *= (1 - np.clip(m * k, 0, 1))[..., None]

    # ---------------- form
    def normals(self, h, k=1.0):
        """The surface of a height (points): its normal in each cell, x right, y down, z to the eye."""
        gy, gx = np.gradient(h * self.ss * k)
        n = np.stack([-gx, -gy, np.ones_like(h)], -1)
        return (n / np.sqrt((n * n).sum(-1, keepdims=True))).astype(F)

    def lit(self, n, albedo, key=(-0.55, -0.62, 0.56), key_c=(1.0, 0.93, 0.82), key_k=1.0, amb=(0.10, 0.13, 0.15), wrap=0.0,
            spec=0.0, gloss=30.0, spec_c=None, rims=()):
        """A lit surface: one light from a side, a soft light from everywhere, an edge light for each of rims
        [(way it comes from, colour, strength, how narrow)]."""
        L = np.array(key, F)
        L /= np.linalg.norm(L)
        d = np.clip((n @ L + wrap) / (1 + wrap), 0, 1)
        key_c = np.asarray(key_c, F)
        out = albedo * (d[..., None] * key_c * key_k + np.asarray(amb, F))
        if np.any(np.asarray(spec) > 0):
            half = L + np.array([0, 0, 1], F)
            half /= np.linalg.norm(half)
            s = np.clip(n @ half, 0, 1) ** gloss * spec
            out = out + s[..., None] * (key_c if spec_c is None else np.asarray(spec_c, F))
        for way, c, k, narrow in rims:
            r = np.array(way, F)
            r /= np.linalg.norm(r)
            e = np.clip(n[..., :2] @ r[:2], 0, 1) * np.clip(1.0 - n[..., 2], 0, 1) ** narrow
            out = out + (e * k)[..., None] * np.asarray(c, F)
        return out.astype(F)

    # ---------------- the end
    def picture(self, seed, vignette=0.3, grain=0.7, knee=0.72, sat=1.0):
        """Darker corners, bright light rolled off softly, the cells of each point averaged, a grain of less than a step
        against bands."""
        c = self.col
        if vignette:
            u, v = self.x / self.w - 0.5, self.y / self.h - 0.5
            c = c * (1 - vignette * smooth(0.36, 0.78, np.hypot(u, v)))[..., None]
        c = np.maximum(c, 0)
        if sat != 1.0:
            g = c @ np.array([0.2126, 0.7152, 0.0722], F)
            c = np.maximum(g[..., None] + (c - g[..., None]) * sat, 0)
        # above the knee the light runs slowly towards white, and a very bright colour with it
        top = c.max(-1, keepdims=True)
        c = c + np.maximum(top - 1.0, 0) * 0.07
        c = np.where(c > knee, knee + (1 - knee) * (1 - np.exp(-(c - knee) / (1 - knee))), c)
        c = c.reshape(self.h, self.ss, self.w, self.ss, 3).mean(axis=(1, 3))
        rng = np.random.default_rng(seed)
        out = srgb(c) * 255.0 + (rng.random((self.h, self.w, 1)) - rng.random((self.h, self.w, 1))) * grain
        return Image.fromarray(np.clip(out + 0.5, 0, 255).astype(np.uint8))


def outline(b, m, width, color=None, k=1.0):
    """The dark line round a shape: laid under it, `width` points wide."""
    r = b.depth(1 - m, width + 1.0)
    b.put(np.clip((width - r) * b.ss * 0.5 + 0.5, 0, 1) * (r < width + 0.9), lin("05090B") if color is None else color, k)


# ================================================================ things that stand in more than one picture
def palm(at, crown, bend, reach, seed, fronds=13, thick=5.0, wind=0.0):
    """A coconut palm: its trunk from `at` to `crown`, bent sideways by `bend`; [(line, width, taper)] to draw."""
    rng = np.random.default_rng(seed)
    (x0, y0), (x1, y1) = at, crown
    nx, ny = y1 - y0, x0 - x1
    ln = math.hypot(nx, ny)
    trunk = [(x0 + (x1 - x0) * t + nx / ln * bend * math.sin(math.pi * t ** 0.8), y0 + (y1 - y0) * t + ny / ln * bend * math.sin(math.pi * t ** 0.8))
             for t in np.linspace(0, 1, 26)]
    many = [(trunk, thick, 0.5), ([(x0, y0 + thick), (x0, y0 - thick * 0.3)], thick * 1.6, 0.7)]
    for i in range(fronds):
        a = math.radians(-196 + 212 * (i + 0.5) / fronds + rng.uniform(-6, 6))
        side = math.cos(a)
        L = reach * rng.uniform(0.88, 1.08) * (0.94 + 0.06 * abs(side))
        drop = L * (0.16 + 0.42 * abs(side)) * rng.uniform(0.85, 1.2)
        rib = [(x1 + L * side * (t - 0.1 * t * t) + wind * L * 0.3 * t * t, y1 + L * math.sin(a) * (t - 0.1 * t * t) + drop * t ** 2.2)
               for t in np.linspace(0, 1, 17)]
        many.append((rib, thick * 0.26, 0.35))
        for k in range(1, 17):                                                 # its leaflets, hanging a little
            (px, py), (qx, qy) = rib[k - 1], rib[k]
            t = k / 16
            size = L * 0.24 * (0.30 + 0.70 * math.sin(math.pi * min(0.08 + t * 0.80, 1.0))) * rng.uniform(0.85, 1.1)
            for sgn in (-1, 1):
                b = math.atan2(qy - py, qx - px) + sgn * math.radians(50 - 26 * t)
                ex, ey = math.cos(b) * size, math.sin(b) * size + size * 0.34
                many.append(([(qx, qy), (qx + ex * 0.55, qy + ey * 0.46), (qx + ex, qy + ey)], thick * 0.24, 0.2))
    for k in range(5):                                                         # the nuts
        c = (k - 2) * thick * 0.55
        many.append(([(x1 + c, y1 + thick * rng.uniform(0.5, 1.1)), (x1 + c + 0.1, y1 + thick * 1.2)], thick * 0.72, 1.0))
    return many


def water_tower(cx, ground, k):
    """An overhead tank on its columns, as every town has one: (polygons, lines), k points to a hundredth of its height."""
    def at(x, y):
        return cx + x * k, ground - y * k
    polys = [[at(x, y) for x, y in p] for p in (
        [(-24, 90), (-24, 66), (-13, 54), (13, 54), (24, 66), (24, 90)],
        [(-24, 90)] + [(24 * math.sin(a), 90 + 8 * math.cos(a)) for a in np.linspace(-1.45, 1.45, 15)] + [(24, 90)],
        [(-3, 97), (3, 97), (3, 101), (-3, 101)],
        [(-28, 64.5), (28, 64.5), (28, 67.5), (-28, 67.5)])]
    many = []
    for x0, x1 in ((-12, -17), (-4.4, -6.2), (4.4, 6.2), (12, 17)):
        many.append(([at(x0, 56), at(x1, 0)], 3.0 * k, 1.12))
    for y, w in ((37, 14.4), (19, 16.0)):
        many.append(([at(-w, y), at(w, y)], 2.3 * k, 1.0))
    many.append(([at(0, 55), at(0, 0)], 1.5 * k, 1.0))
    for i in range(15):                                                        # the rail of the gallery
        x = -27.5 + 55 * i / 14
        many.append(([at(x, 67), at(x, 73)], 0.55 * k, 1.0))
    many.append(([at(-27.5, 73), at(27.5, 73)], 0.7 * k, 1.0))
    many.append(([at(-27.5, 70), at(27.5, 70)], 0.5 * k, 1.0))
    for i in range(6):                                                         # the stairs, from ring to ring
        x0, x1 = (-13.5, 13.5) if i % 2 == 0 else (13.5, -13.5)
        many.append(([at(x0, i * 9.0), at(x1, (i + 1) * 9.0)], 0.85 * k, 1.0))
    return polys, many


def moon(b, cx, cy, r, seed, high, low, pitted=1.0):
    """The full moon low in the haze: its light side up, its seas, warmer to the bottom."""
    q = b.far(cx, cy) / r
    disc = np.clip((1 - q) * r * b.ss * 0.5 + 0.5, 0, 1)
    face = ramp([(0.0, high), (0.55, high * 0.93 + low * 0.07), (1.0, low)], np.clip((b.y - (cy - r)) / (2 * r), 0, 1))
    seas = smooth(-0.05, 0.75, b.noise(seed, r * 0.85, 0.5, 4))
    pits = np.zeros_like(q)
    rng = np.random.default_rng(seed + 1)
    for _ in range(16):
        a, d, s = rng.uniform(0, 6.28), r * math.sqrt(rng.uniform(0, 0.75)), r * rng.uniform(0.02, 0.07)
        p = b.far(cx + d * math.cos(a), cy + d * math.sin(a)) / s
        pits += np.exp(-((p - 0.9) / 0.35) ** 2) * 0.10 - np.exp(-(p / 0.8) ** 2) * 0.10
    limb = np.sqrt(np.clip(1 - q * q, 0, 1))
    return disc, face * ((1 - 0.34 * seas + pits * pitted) * (0.80 + 0.20 * limb))[..., None]


def mirrored(b, line, squash, wave, seed, still=0.0):
    """What the water below y = line shows of the picture above it: upside down, `squash` of its height, broken by waves
    that grow towards the eye."""
    y = np.clip(b.y - line, 0, None)
    t = y / (b.h - line)
    wob = b.noise(seed, 26, 0.62, 5, (2.6, 0.22)) * wave * (still + (1 - still) * t ** 0.8)
    up = line - y / squash + wob * 1.4
    side = b.x + wob * (1.5 + 2.5 * t)
    iy = np.clip((up * b.ss).astype(int), 0, int(line * b.ss) - 1)
    ix = np.clip((side * b.ss).astype(int), 0, b.W - 1)
    return b.col[iy, ix], t


# ================================================================ the profile pictures, 256 x 256
def moonrise(b):
    """A huge pale moon behind a water tower and a leaning palm, all of it once more in the flood water."""
    line, mx, my, mr = 178.0, 137.0, 104.0, 78.0
    near = b.far(mx, my) / mr
    b.col[:] = ramp([(0.0, lin("081722")), (0.45, lin("12303F")), (0.8, lin("2A5664")), (1.0, lin("4B7678"))], np.clip(b.y / line, 0, 1))
    b.glow(np.exp(-np.maximum(near - 1, 0) * 3.4), lin("5E9AA6"), 0.55)
    b.glow(np.exp(-(np.maximum(near - 1, 0) / 0.12) ** 2), lin("CFE3DC"), 0.35)
    disc, face = moon(b, mx, my, mr, 7, lin("F6F2E4"), lin("F3CF9B"))
    b.put(disc, face * 1.12)
    # long thin clouds, some of them before the moon
    c = b.noise(23, 80, 0.55, 5, (3.4, 0.24)) + 0.34 * smooth(60, 160, b.y) - 0.34
    band = smooth(0.02, 0.40, c)
    b.put(band, ramp([(0.0, lin("16323E")), (1.0, lin("6E8B8C"))], np.clip(1.25 - near * 0.7, 0, 1)), 0.62)
    b.glow(b.edge(smooth(0.05, 0.3, c), 0, 1.2) * np.clip(1.6 - near, 0, 1), lin("F3EBD8"), 0.30)
    haze = np.exp(-((b.y - line) / 26.0) ** 2)
    b.put(haze * 0.55, ramp([(0.0, lin("C7B793")), (1.0, lin("3E6A70"))], np.clip(near / 2.0, 0, 1)))
    # the far bank: bushes, sheds, one thin chimney, two small palms
    bush = line - 5.5 - 5.0 * np.abs(b.noise(5, 24, 0.6, 5, (1.0, 40.0)))
    far = np.maximum((b.y > bush).astype(F) * (b.y < line + 1), b.shape(
        [(15, line), (15, line - 13), (26, line - 20), (37, line - 13), (37, line)],
        [(39, line), (40, line - 42), (44, line - 42), (45, line)]))
    for x, h, r, s in ((166, 24, 11, 3), (206, 19, 9, 4), (249, 27, 12, 5)):
        far = np.maximum(far, b.lines(palm((x, line), (x + 2, line - h), 2, r, s, 9, 1.8), 1.0))
    b.put(b.soft(far, 0.4), ramp([(0.0, lin("3A5C5E")), (1.0, lin("173640"))], np.clip(near / 1.5, 0, 1)))
    # the tower and the palm
    polys, many = water_tower(84, line + 1, 1.36)
    dark = np.maximum(b.shape(*polys), b.lines(many, 1.0))
    tree = b.lines(palm((238, line + 3), (186, 76), -14, 57, 12, 13, 6.2, -0.25), 1.0)
    dark = np.maximum(dark, tree)
    b.put(b.blur(dark, 5) * 0.35, lin("0B1D26"))
    b.put(b.soft(dark, 0.22), lin("061017"))
    rim = np.maximum(b.edge(dark, 1.1, -0.5), b.edge(dark, -1.1, -0.5) * smooth(150, 200, b.x))
    b.glow(b.soft(rim, 0.3) * np.clip(1.75 - near, 0, 1), lin("CFE6E6"), 0.62)
    # a lamp in the hut at its foot
    lamp = b.shape([(20, line - 9), (27, line - 9), (27, line - 2.5), (20, line - 2.5)])
    b.put(lamp, MARIGOLD * 2.2)
    b.glow(b.blur(lamp, 5), MARIGOLD, 1.6)
    b.glow(b.blur(lamp, 1.6), MARIGOLD, 0.8)
    # the water
    seen, t = mirrored(b, line, 0.62, 5.0, 33, 0.10)
    wave = b.noise(34, 22, 0.6, 5, (3.4, 0.16)) * (0.25 + 0.75 * t)
    water = seen * (0.86 - 0.30 * t)[..., None] + lin("16404A") * (0.16 + 0.10 * t)[..., None]
    water *= (1 + 0.34 * wave)[..., None]
    below = (b.y > line).astype(F)
    b.put(below, water)
    glit = smooth(0.42, 0.85, wave + 0.55 * np.exp(-((b.x - mx) / (26 + 46 * t)) ** 2) - 0.12) * below
    b.glow(glit * np.exp(-((b.x - mx) / 66) ** 2), lin("F6E6C4"), 0.62)
    b.glow(np.exp(-((b.y - line - 0.6) / 0.9) ** 2), lin("BFD6D0"), 0.20)
    return b.picture(101, 0.35)


def bricks(b, seed, w, h, joint, deep=1.6):
    """A brick wall in running bond: its height, how much a cell is brick (0 the joint) and each brick's own number 0..1."""
    row = np.floor(b.y / h)
    x = b.x / w + np.where(row % 2 == 0, 0.0, 0.5) + 0.31
    cell = np.floor(x)
    wob = b.noise(seed, 9, 0.5, 3) * 0.55
    dx, dy = (0.5 - np.abs(x - cell - 0.5)) * w + wob, (0.5 - np.abs(b.y / h - row - 0.5)) * h + wob
    d = np.minimum(dx, dy) - joint / 2
    rng = np.random.default_rng(seed)
    table = rng.random((64, 64))
    own = table[(row.astype(int) % 64), (cell.astype(int) % 64)].astype(F)
    m = smooth(-0.4, 0.8, d)
    height = deep * smooth(-0.5, 2.6, d) + (own - 0.5) * 0.5 + b.noise(seed + 1, 5, 0.7, 4) * 0.26 * m
    return height, m, own


# the pistol BRUTE .50 as its icon draws it (Resources/Art/Hud/weapon_pistol.png), as a sign maker bends it
PISTOL_SLIDE = [(46, 17, 1), (52, 13), (120, 13), (205, 13), (211, 19), (274, 18), (283, 24), (283, 46), (277, 53), (160, 53), (52, 53), (45, 47), (45, 28)]
PISTOL_FRAME = [(227, 60, 1), (227, 66), (220, 71), (196, 71), (187, 79), (187, 102), (177, 112), (144, 112), (131, 101), (125, 79),
                (112, 114), (101, 152), (95, 176), (88, 182), (54, 182), (48, 175), (60, 132), (74, 94), (69, 82), (54, 68), (52, 60, 1)]
PISTOL_LINES = [[(61, 24), (68, 44)], [(73, 24), (80, 44)], [(85, 24), (92, 44)], [(211, 26), (211, 45)], [(151, 77), (155, 89), (149, 100)],
                [(82, 116), (100, 121)], [(76, 134), (95, 139)], [(70, 152), (90, 157)]]


def neon_sign(b):
    """A neon sign on a wet brick wall: one of our own pistols in teal tubes, a straight vermilion arrow under it."""
    k, ox, oy = 0.79, -2.5, 27.0

    def at(p):
        return [(ox + q[0] * k, oy + q[1] * k) + tuple(q[2:]) for q in p]
    wide = 4.2
    teal = [(curve(at(PISTOL_SLIDE), 8, True), 1.0, None), (curve(at(PISTOL_FRAME), 8), 1.0, None)]
    red = [(curve(at(p), 6), 0.86, None) for p in PISTOL_LINES]
    # the arrow is a straight one with corners, as sign makers bend them; a round one under a word or a thing is a shop's sign
    y, tail, neck, tip = 215, 43, 177, 216
    red += [(curve([(neck, y - 9, 1), (tail, y - 9, 1), (tail + 13, y, 1), (tail, y + 9, 1), (neck, y + 9, 1), (neck, y + 23, 1), (tip, y, 1), (neck, y - 23, 1), (neck, y - 9, 1)], 6), 1.1, None),
            (curve([(tail + 34, y, 1), (neck + 9, y, 1)], 4), 0.8, None)]
    t = b.lines(teal, wide)
    r = b.lines(red, wide)
    tubes = np.maximum(t, r)
    # the wall, wet: each brick its own shade, darker below where the water runs
    h, m, own = bricks(b, 3, 43, 17.5, 2.6)
    wet = smooth(-0.35, 0.75, b.noise(9, 30, 0.6, 5, (0.35, 5.0)) + 0.5 * (b.y / 256 - 0.4))
    alb = ramp([(0.0, lin("4A2F2B")), (0.45, lin("7A4C40")), (0.8, lin("96685A")), (1.0, lin("5A4A46"))], own)
    alb = alb * (1 + 0.24 * b.noise(12, 7, 0.7, 4))[..., None]
    alb = alb * m[..., None] + lin("57504A") * (1 - m)[..., None] * 0.55
    alb = alb * (1 - 0.40 * wet)[..., None]
    h = h * (1 - 0.35 * wet) + b.noise(14, 6, 0.6, 3, (0.5, 3.0)) * 0.30 * wet
    # the light of each colour: how much arrives, and from where
    lights = []
    for tube, c, k_ in ((t, TEAL, 1.15), (r, VERMILION, 0.62)):
        near, mid, wide_ = b.blur(tube, 4.5), b.blur(tube, 13), b.blur(tube, 36)
        lights.append(((near * 1.1 + mid * 2.1 + wide_ * 2.3) * k_, b.blur(tube, 8), c, tube))
    n = b.normals(h, 1.5)
    b.col[:] = alb * lin("2E3B44") * (0.62 + 0.34 * smooth(220, 0, b.y + 0.4 * b.x))[..., None]
    for much, field, c, tube in lights:
        gy, gx = np.gradient(field * b.ss)
        s = np.sqrt(gx * gx + gy * gy) + 1e-5
        way = np.stack([gx / s, gy / s], -1) * np.minimum(s * 60, 1.0)[..., None]
        face = np.clip(n[..., 2] * 0.62 + (n[..., :2] * way).sum(-1) * 1.35, 0, 3)
        b.col += alb * (much * face * 3.1)[..., None] * c
        shine = np.clip((n[..., :2] * way).sum(-1) * 1.8 + 0.1, 0, 1) ** 3 * wet
        b.col += (shine * much * 0.85)[..., None] * c
        # what the wet wall mirrors of the tube, drawn down
        b.glow(b.shift(b.blur(tube, 2.0, 15), 0, 13) * smooth(0.15, 0.85, wet) * smooth(-0.3, 0.6, b.noise(17, 5, 0.6, 3, (0.5, 7.0))), c, 0.9)
    # the tubes' shadow and their holders
    b.dim(b.shift(b.blur(tubes, 1.6), 1.2, 3.4), 0.42)
    clips = []
    for p, _, _ in teal + red[-2:-1]:
        step = max(1, len(p) // (9 if len(p) > 100 else 4))
        for i in range(step // 2, len(p) - 1, step):
            (x0, y0), (x1, y1) = p[i], p[i + 1]
            ln = math.hypot(x1 - x0, y1 - y0) or 1.0
            nx, ny = (y0 - y1) / ln * 3.6, (x1 - x0) / ln * 3.6
            clips.append(([(x0 - nx, y0 - ny), (x0 + nx, y0 + ny)], 1.0, None))
    c = b.lines(clips, 2.0)
    b.put(b.soft(c), lin("1B2226"))
    # the tubes: a halo, the glass in its colour, a white heart
    for tube, c, heart, k_ in ((t, TEAL, lin("E4FFF6"), 1.0), (r, VERMILION, lin("FFE9D6"), 1.25)):
        b.glow(b.blur(tube, 9), c, 0.95 * k_)
        b.glow(b.blur(tube, 3.2), c, 1.15 * k_)
        b.put(b.soft(tube, 0.45), c * 2.1 + heart * 0.10)
        core = np.clip(b.blur(tube, wide * 0.27) * 1.75 - 0.92, 0, 1)
        b.put(core, heart * 1.25)
    b.put(b.soft(b.lines(clips, 1.5), 0.3) * 0.75, lin("12181B"))
    return b.picture(102, 0.42)


def sparks(b, seed, at, count, fast, fall, ways=(-180, 0), life=(0.15, 1.0), wide=1.0):
    """A shower of sparks from one spot: glowing lines that fall over as they fly. Three masks: white-hot, orange, red."""
    rng = np.random.default_rng(seed)
    sets = ([], [], [])
    for _ in range(count):
        a = math.radians(rng.uniform(*ways))
        v = fast * rng.uniform(0.35, 1.0) ** 0.8
        t0 = rng.uniform(*life)
        dt = rng.uniform(0.03, 0.13)
        vx, vy = math.cos(a) * v, math.sin(a) * v
        pts = [(at[0] + vx * t, at[1] + vy * t + 0.5 * fall * t * t) for t in np.linspace(t0, t0 + dt, 4)]
        age = t0 / life[1] + rng.uniform(-0.18, 0.18)
        sets[0 if age < 0.42 else 1 if age < 0.78 else 2].append((pts[::-1], rng.uniform(0.5, 1.2) * wide, 0.2))
    return [b.lines(s, 1.25) for s in sets]


def burn(b, masks, k=1.0):
    """The sparks' light."""
    for m, c, heart, s in zip(masks, (lin("FFD27A"), lin("FF9A2E"), lin("F0561E")), (3.2, 2.2, 1.3), (1.0, 1.0, 0.8)):
        b.glow(b.soft(m, 0.25), c, heart * k)
        b.glow(b.blur(m, 2.2), lin("FF7A1E"), 1.5 * s * k)
        b.glow(b.blur(m, 7), lin("E8452C"), 0.9 * s * k)


def facets(b, faces, round_=1.2):
    """A form of flat faces: [(polygon, (nx, ny))]; its normals, the edges between them rounded, and the mask of all."""
    n = np.zeros((b.H, b.W, 3), F)
    n[..., 2] = 1
    allm = np.zeros((b.H, b.W), F)
    for poly, (nx, ny) in faces:
        m = b.shape(poly) > 0
        n[m] = (nx, ny, math.sqrt(max(1 - nx * nx - ny * ny, 0.05)))
        allm[m] = 1
    n = b.blur(n, round_)
    return n / np.sqrt((n * n).sum(-1, keepdims=True)), allm


def both(faces, cx):
    """The faces of a left half, and the same on the right."""
    return faces + [([(2 * cx - p[0], p[1]) + tuple(p[2:]) for p in poly], (-nx, ny)) for poly, (nx, ny) in faces]


def bent(n, dx, dy):
    """Normals leaning a little further by dx, dy (a relief painted on them)."""
    n = n + np.stack([dx, dy, np.zeros_like(dx)], -1)
    return n / np.sqrt((n * n).sum(-1, keepdims=True))


def creases(b, many):
    """Folds in cloth: [(points, width, height)], a soft ridge along each, a dent beside it."""
    h = np.zeros((b.H, b.W), F)
    for pts, w, up in many:
        m = b.blur(b.line(curve(pts, 8), w * 0.9, 0.35), w * 0.45)
        h += m * up - b.shift(m, w * 0.55, w * 0.65) * up * 0.7
    return h


def slope(b, h):
    gy, gx = np.gradient(h * b.ss)
    return -gx, -gy


def hot_work(b):
    """A welder's mask before a shower of sparks and fire; the slit glows."""
    hot = (206, 168)
    near = b.far(*hot)
    b.col[:] = ramp([(0.0, lin("F08A2A")), (0.16, lin("C7431C")), (0.42, lin("6B1E12")), (0.75, lin("2A0F0C")), (1.0, lin("140908"))], near / 250)
    smoke = b.noise(5, 80, 0.6, 5) + 0.35
    b.col *= (0.62 + 0.62 * np.clip(smoke, -0.4, 1.2))[..., None]
    b.glow(np.exp(-(near / 60) ** 2), lin("FFB648"), 1.1)
    behind = sparks(b, 11, hot, 520, 330, 300, (-205, 25), (0.10, 0.78))
    burn(b, behind, 0.85)
    # shoulders: a leather coat with a stand-up collar
    warm = [((1.0, -0.25), lin("FF7A28"), 2.6, 0.5), ((-1.0, -0.5), lin("6F8E93"), 0.6, 0.8)]
    hide = lin("3B2A22")
    for poly, deep in ((curve([(-8, 262, 1), (2, 232), (34, 214), (74, 204), (128, 200), (182, 204), (222, 214), (254, 232), (264, 262, 1)], 8), 20),
                       (curve([(62, 214), (74, 192), (128, 186), (182, 192), (194, 214), (176, 262, 1), (80, 262, 1)], 8), 9)):
        m = b.shape(poly)
        outline(b, m, 2.4)
        h = deep * 0.7 * np.sqrt(np.clip(1 - (1 - np.clip(b.depth(m, deep) / deep, 0, 1)) ** 2, 0, 1)) + b.noise(7, 70, 0.4, 2, (0.7, 1.3)) * 3.2 + b.noise(9, 4, 0.7, 3) * 0.10 + creases(b, [
            ([(40, 262), (58, 240), (92, 224)], 5, 2.6), ([(18, 246), (36, 230), (58, 220)], 4, 1.8), ([(216, 262), (200, 240), (166, 226)], 5, 2.6),
            ([(240, 246), (222, 230), (198, 220)], 4, 1.8), ([(100, 262), (106, 226), (118, 208)], 4, 2.0), ([(156, 262), (150, 226), (138, 208)], 4, 2.0)])
        b.put(b.soft(m), b.lit(b.normals(h, 1.2), hide * (1 + 0.18 * b.noise(8, 8, 0.7, 4))[..., None], key_k=0.45, amb=(0.035, 0.035, 0.04), spec=0.10, gloss=12, rims=warm))
    # the mask: a steel shell of flat faces
    cx = 128
    left = [([(92, 37), (128, 32), (129, 40), (84, 48)], (0, -0.80)),
            ([(84, 48), (129, 40), (129, 78), (72, 80)], (0, -0.48)),
            ([(72, 80), (129, 78), (129, 138), (74, 139)], (0, 0.0)),
            ([(74, 139), (129, 138), (129, 203), (99, 204)], (0, 0.24)),
            ([(99, 204), (129, 203), (129, 228), (106, 226)], (0, 0.62)),
            ([(92, 37), (84, 48), (72, 80), (52, 92), (56, 66), (70, 47)], (-0.60, -0.42)),
            ([(52, 92), (72, 80), (74, 139), (56, 152), (51, 124)], (-0.80, 0.0)),
            ([(56, 152), (74, 139), (99, 204), (106, 226), (88, 219), (68, 192)], (-0.68, 0.30))]
    n, m = facets(b, both(left, cx), 1.3)
    # paint worn off the edges, scratches, soot
    bend = b.blur(np.abs(np.gradient(n[..., 0] * b.ss)[1]) + np.abs(np.gradient(n[..., 0] * b.ss)[0]) + np.abs(np.gradient(n[..., 1] * b.ss)[0]) + np.abs(np.gradient(n[..., 1] * b.ss)[1]), 0.6)
    grit = b.noise(21, 7, 0.75, 5)
    worn = smooth(0.62, 1.05, bend * 3.2 + grit * 0.72)
    rng = np.random.default_rng(4)
    scr = []
    for _ in range(34):
        x, y, a, L = rng.uniform(55, 200), rng.uniform(40, 224), rng.uniform(-0.9, 0.5), rng.uniform(3, 15)
        scr.append(([(x, y), (x + math.cos(a) * L, y + math.sin(a) * L)], rng.uniform(0.4, 1.0), 0.3))
    worn = np.clip(worn + b.lines(scr, 0.7) * 0.45, 0, 1)
    paint = lin("26393B") * (1 + 0.22 * b.noise(22, 30, 0.6, 4))[..., None]
    alb = paint * (1 - worn)[..., None] + lin("8F9992") * worn[..., None]
    sx, sy = slope(b, grit * 0.10 - worn * 0.18)
    n = bent(n, sx + (b.x - cx) / 420, sy + (b.y - 130) / 520)
    c = b.lit(n, alb, key_k=0.75, key_c=(0.86, 0.96, 0.98), amb=(0.03, 0.034, 0.038), spec=0.16, gloss=16,
              rims=[((1.0, 0.05), lin("FF7E2C"), 3.4, 1.0), ((0.35, 0.95), lin("F0561E"), 1.7, 0.9), ((-1.0, -0.4), lin("7FA6AA"), 0.45, 1.2)])
    # the knobs its head band turns on
    for x in (47.5, 208.5):
        k = b.shape([(x - 5, 96), (x + 5, 96), (x + 8, 101), (x + 8, 119), (x + 5, 124), (x - 5, 124), (x - 8, 119), (x - 8, 101)])
        outline(b, k, 2.6)
        h = np.clip(b.depth(k, 5), 0, 5) * 1.2
        b.put(b.soft(k), b.lit(b.normals(h), lin("20292A") * np.ones_like(b.col), key_k=0.8, amb=(0.04, 0.04, 0.04), spec=0.3, gloss=14, rims=[((1, 0), lin("FF7E2C"), 3.0, 0.5)]))
    outline(b, m, 3.4)
    b.put(b.soft(m), c)
    # ribs under the slit, bolts, the knobs of the head band
    for y, w in ((156, 24), (167, 21.5), (178, 19)):
        rib = b.line([(cx - w, y), (cx + w, y)], 4.6) * m
        b.put(b.soft(rib), lin("070B0C"), 0.92)
        b.glow(b.edge(rib, 0, 1.0), lin("FF9A4A"), 0.30)
    for x, y in ((80, 88), (176, 88), (80, 132), (176, 132), (106, 214), (150, 214)):
        d = b.disc(x, y, 3.2)
        b.dim(b.disc(x + 0.8, y + 1.0, 4.2), 0.6)
        b.put(d, ramp([(0.0, lin("C3BFB2")), (1.0, lin("3A4648"))], b.far(x - 1.2, y - 1.2) / 4.0))
    # the window: a raised frame, the glass behind it full of the arc's light
    def frame(g, r):
        x0, y0, x1, y1 = 80 - g, 91 - g, 176 + g, 127 + g
        return curve([(x0 + r, y0, 1), (x1 - r, y0, 1), (x1, y0 + r, 1), (x1, y1 - r, 1), (x1 - r, y1, 1), (x0 + r, y1, 1), (x0, y1 - r, 1), (x0, y0 + r, 1)], 2, True)
    rim_ = b.shape(frame(6.5, 8))
    outline(b, rim_, 1.8)
    h = np.clip(b.depth(rim_, 3.2), 0, 3.2) * 1.6
    c = b.lit(b.normals(h, 1.2), lin("3B4A4B") * np.ones_like(b.col), key_k=1.1, amb=(0.05, 0.05, 0.05), spec=0.5, gloss=18, rims=[((1, 0.3), lin("FF8A3A"), 3.0, 0.4)])
    b.put(b.soft(rim_), c)
    glass = b.shape(frame(-2.5, 4))
    b.put(b.soft(b.shape(frame(-0.5, 5))), lin("050708"))
    t = np.hypot((b.x - 146) / 62, (b.y - 110) / 20)
    fire = ramp([(0.0, lin("FFF3CE") * 1.5), (0.30, lin("FFC04A") * 1.35), (0.65, lin("F06A1E") * 1.05), (1.0, lin("8E1D0E"))], t + 0.10 * b.noise(31, 26, 0.5, 3))
    b.put(b.soft(glass), fire)
    b.glow(b.shape([(92, 128), (108, 90), (116, 90), (100, 128)], [(120, 128), (136, 90), (139, 90), (123, 128)]) * glass, lin("FFE9BF"), 0.35)
    b.put(b.edge(glass, 0, -3.2) * 0.8, lin("240A06"))
    b.glow(b.blur(glass, 5), lin("FF7A1E"), 0.85)
    b.glow(b.blur(glass, 16), lin("E8452C"), 0.55)
    # sparks that fly past in front
    burn(b, sparks(b, 12, (244, 226), 60, 300, 330, (-176, -86), (0.10, 0.7), 1.0), 0.9)
    return b.picture(103, 0.38)


def rain(b, seed, count, slant=0.18, long_=(10, 26), wide=0.8):
    """Falling rain: fine slanted lines, as a mask."""
    rng = np.random.default_rng(seed)
    many = []
    for _ in range(count):
        x, y, L = rng.uniform(-10, b.w + 30), rng.uniform(-20, b.h), rng.uniform(*long_)
        many.append(([(x, y), (x - L * slant, y + L)], rng.uniform(0.5, 1.2), 0.4))
    return b.lines(many, wide)


def drops(b, seed, m, count, size=(0.7, 2.2)):
    """Water drops lying on what the mask covers: their height, and where they are."""
    rng = np.random.default_rng(seed)
    h = np.zeros((b.H, b.W), F)
    done = 0
    for _ in range(count * 12):
        if done >= count:
            break
        x, y, r = rng.uniform(0, b.w), rng.uniform(0, b.h), rng.uniform(*size) * rng.uniform(0.6, 1.0)
        if m[int(y * b.ss), int(x * b.ss)] < 0.5:
            continue
        done += 1
        R = r * 1.7
        x0, x1, y0, y1 = (max(0, int((x - R) * b.ss)), int((x + R) * b.ss) + 2, max(0, int((y - R) * b.ss)), int((y + R * 1.3) * b.ss) + 2)
        d = np.hypot(b.x[y0:y1, x0:x1] - x, (b.y[y0:y1, x0:x1] - y) * np.where(b.y[y0:y1, x0:x1] > y, 1.0, 0.72)) / r
        np.maximum(h[y0:y1, x0:x1], r * np.sqrt(np.clip(1 - d * d, 0, 1)), out=h[y0:y1, x0:x1])
    return h


def round_(b, m, reach, k=0.75):
    """The height of a shape that is round at its edge, `reach` points in."""
    d = np.clip(b.blur(b.depth(m, reach), 0.9) / reach, 0, 1)
    return reach * k * np.sqrt(np.clip(1 - (1 - d) ** 2, 0, 1))


def downpour(b):
    """A rain hood from the front, half the face lost in its shadow, two eyes that catch the light, rain running down."""
    b.col[:] = ramp([(0.0, lin("A9C2C0")), (0.24, lin("7C9A9C")), (0.60, lin("33545D")), (1.0, lin("0E222B"))], np.hypot((b.x - 58) / 225, (b.y - 40) / 255))
    b.col *= (1 + 0.34 * b.noise(41, 110, 0.6, 5, (1.5, 0.7)))[..., None]
    b.glow(rain(b, 42, 230, 0.16, (14, 38), 0.8), lin("B9D3D2"), 0.15)
    b.glow(b.blur(rain(b, 43, 50, 0.16, (30, 70), 1.8), 0.8), lin("B9D3D2"), 0.11)
    # the coat: shoulders, then the hood round the dark
    coat = lin("243F45")
    key = dict(key=(-0.62, -0.62, 0.48), key_c=(0.93, 1.0, 1.0), key_k=1.05, amb=(0.018, 0.030, 0.036), spec=0.45, gloss=24)
    rims = [((1.0, -0.05), TEAL, 1.6, 1.0), ((-1.0, -0.6), lin("DDEFEA"), 0.8, 1.2)]

    def cloth(poly, deep, folds, seed, k=1.0):
        m = b.shape(poly)
        outline(b, m, 3.0)
        h = b.blur(round_(b, m, deep), 1.5) + creases(b, folds) + b.noise(seed, 60, 0.42, 3) * 2.6
        wet = drops(b, seed + 1, b.depth(m, 5) > 4.5, 130, (0.8, 2.0))
        c = b.lit(b.normals(h + wet * 0.8, 1.15), coat * k * (1 + 0.12 * b.noise(seed + 2, 9, 0.6, 3))[..., None], rims=rims, **key)
        b.put(b.soft(m), c)
        return m
    cloth(curve([(-10, 264, 1), (-2, 232), (30, 208), (70, 192), (128, 188), (186, 192), (226, 208), (258, 232), (266, 264, 1)], 8), 26,
          [([(20, 264), (50, 234), (86, 210)], 8, 4.4), ([(236, 264), (206, 234), (170, 210)], 8, 4.4), ([(74, 264), (90, 238), (104, 220)], 6, 3.0),
           ([(182, 264), (166, 238), (152, 220)], 6, 3.0)], 51)
    hood = curve([(128, 9), (112, 13), (84, 30), (61, 58), (47, 94), (42, 134), (48, 172), (62, 204), (88, 224), (128, 231), (168, 224), (194, 204),
                  (208, 172), (214, 134), (209, 94), (195, 58), (172, 30), (144, 13)], 24, True)
    face = curve([(128, 48), (112, 56), (93, 76), (81, 104), (78, 138), (86, 170), (103, 195), (128, 204), (153, 195), (170, 170), (178, 138), (175, 104),
                  (163, 76), (144, 56)], 8, True)
    m = cloth(hood, 24, [([(63, 78), (76, 60), (98, 40)], 8, 4.6), ([(50, 134), (62, 108), (80, 86)], 8, 4.4), ([(62, 200), (68, 176), (77, 156)], 7, 3.6),
                         ([(193, 78), (180, 60), (158, 40)], 8, 4.6), ([(206, 134), (194, 108), (176, 86)], 8, 4.4), ([(194, 200), (188, 176), (179, 156)], 7, 3.6),
                         ([(128, 10), (128.6, 30), (128, 48)], 4, 2.4)], 61, 1.06)
    # the hem round the opening, and the dark inside
    f = b.shape(face)
    inner = b.shape(turn(face, 0, (128, 128), 0.90, (128, 131)))
    hem = np.clip(f - inner, 0, 1)
    b.dim(b.blur(f, 4) * m, 0.55)
    h = b.blur(np.clip(b.depth(f, 6), 0, 6), 0.7)
    ring = b.lit(b.normals(-np.abs(h - 2.9) * 1.5, 1.1), coat * 1.35 * np.ones_like(b.col), rims=rims, **key)
    b.put(b.soft(f), lin("04090C"))
    b.put(b.soft(hem) * smooth(0.2, 0.9, h), ring)
    inside = b.soft(inner, 0.6)
    # the face: only what the light from the left still finds
    head = b.shape(curve([(128, 70), (107, 78), (95, 102), (94, 132), (101, 162), (114, 183), (128, 189), (142, 183), (155, 162), (162, 132), (161, 102), (149, 78)], 8, True))
    hh = round_(b, head, 30, 0.85)
    hh += 8 * np.exp(-((b.x - 128) / (4.2 + 0.055 * np.clip(b.y - 112, 0, 60))) ** 2) * smooth(104, 148, b.y) * smooth(163, 150, b.y)        # the nose
    for ex in (108, 148):
        hh -= 6 * np.exp(-(((b.x - ex) / 12) ** 2 + ((b.y - 121) / 6.5) ** 2))                                      # the sockets
        hh += 3.4 * np.exp(-(((b.x - ex) / 13) ** 2 + ((b.y - 109 - abs(ex - 128) * 0.02) / 3.6) ** 2))              # the brows
    hh += 3.4 * np.exp(-(((b.x - 128) / 12) ** 2 + ((b.y - 172.5) / 2.8) ** 2)) + 2.4 * np.exp(-(((b.x - 128) / 12) ** 2 + ((b.y - 166) / 2.0) ** 2)) \
        - 3.6 * np.exp(-(((b.x - 128) / 13) ** 2 + ((b.y - 169) / 1.1) ** 2))                                       # the mouth
    # wet skin with stubble; the light comes from the left only and the other half stays in the dark
    skin = lin("8A7364") * (1 + 0.10 * b.noise(71, 9, 0.6, 3) - 0.55 * smooth(150, 172, b.y + 0.10 * np.abs(b.x - 128)) * (0.75 + 0.6 * b.noise(72, 1.6, 0.7, 2)))[..., None]
    c = b.lit(b.normals(b.blur(hh, 1.2), 1.12), skin, key=(-0.90, -0.26, 0.34), key_c=(0.80, 0.99, 1.02), key_k=0.82, wrap=0.03, amb=(0.004, 0.007, 0.009), spec=0.28, gloss=16,
              rims=[((-1.0, 0.0), lin("B9D8D6"), 0.45, 0.9), ((1.0, 0.1), TEAL, 0.16, 1.2)])
    deep = smooth(96, 138, b.y) * (0.06 + 0.94 * smooth(143, 98, b.x))
    b.put(inside * b.soft(head, 1.4) * np.clip(deep, 0, 1), c)
    # the eyes: narrow, wet, deep under the brows; the left one catches more of the light
    for ex, s, much in ((108, 1, 1.0), (148, -1, 0.80)):
        e = b.shape(curve([(ex - 9.5, 121.0 - 0.7 * s, 1), (ex - 3.5, 118.0 + 0.8 * s), (ex + 3.5, 118.0 - 0.8 * s), (ex + 9.5, 121.0 + 0.7 * s, 1), (ex + 3.5, 123.7), (ex - 3.5, 123.7)], 8, True))
        b.put(b.blur(e, 2.2) * 0.9, lin("04080A"))
        b.put(b.soft(e, 0.45), ramp([(0.0, lin("B9CFCB")), (0.55, lin("5F7B7D")), (1.0, lin("0B1A20"))], np.hypot((b.x - ex + 4) / 12, (b.y - 121) / 7)) * much)
        iris = b.disc(ex + 0.4, 120.2, 4.1) * e
        b.put(iris, ramp([(0.0, lin("020707")), (0.42, lin("020707")), (0.56, lin("12B5A6") * much), (1.0, lin("08413F"))], b.far(ex + 0.4, 120.2) / 4.1))
        b.put(b.disc(ex - 1.2, 119.4, 1.35) * e, lin("FFFFFF") * 2.0 * much)
        b.put(b.edge(e, 0, -1.7) * 0.95, lin("020608"))
        b.glow(b.blur(e, 3.2), lin("7FE6DA"), 0.40 * much)
        b.glow(b.blur(e, 9), TEAL, 0.34 * much)
    b.dim(inside * smooth(114, 90, b.y), 0.9)
    # the cords of the hood
    for x, y1, sway in ((101, 246, -5), (155, 238, 5)):
        p = curve([(x, 207), (x + sway * 0.7, 224), (x + sway, y1)], 8)
        for line_, w, c in ((p, 4.6, lin("05090B")), (p, 2.6, CREAM * 0.75)):
            b.put(b.soft(b.line(line_, w)), c)
        tip = b.line([(x + sway, y1), (x + sway * 1.1, y1 + 7)], 4.0)
        b.put(b.soft(b.blur(tip, 0.9)), lin("05090B"))
        b.put(b.soft(tip), lin("93A3A2"))
    # water that falls from the hem
    many, beads = [], np.zeros((b.H, b.W), F)
    rng = np.random.default_rng(9)
    for x, y0, L, r in ((101, 72, 13, 1.5), (116, 60, 7, 1.2), (128, 58, 25, 1.7), (142, 62, 10, 1.3), (159, 78, 17, 1.5), (128.4, 100, 2, 1.1)):
        many.append(([(x, y0), (x + 0.2, y0 + L)], 0.5 if L > 3 else 0.01, 1.5))
        beads = np.maximum(beads, b.disc(x + 0.2, y0 + L, r, r * 1.6))
    b.glow(b.soft(b.lines(many, 1.0), 0.3), lin("BFE3E0"), 0.30)
    b.put(beads * 0.6, lin("7FAFB0"))
    b.glow(b.edge(beads, -0.6, -0.6), lin("FFFFFF"), 1.0)
    # rain that bursts on the hood and the shoulders, and rain before everything
    top = b.edge(m, -0.8, -1.8) * smooth(170, 30, b.y)
    b.glow(np.clip(b.blur(top, 1.8) * (0.55 + 0.75 * b.noise(81, 4, 0.7, 3)), 0, 1), lin("CFE3E0"), 0.75)
    burst = np.zeros((b.H, b.W), F)
    for _ in range(90):
        a = rng.uniform(-2.95, -0.20)
        up = rng.exponential(5.0) + 0.5
        x, y = 128 + (86 + up) * math.cos(a), 104 + (94 + up) * math.sin(a)
        burst = np.maximum(burst, b.disc(x, y, rng.uniform(0.25, 0.75)) * rng.uniform(0.2, 0.8))
    b.glow(burst, lin("DDEFEA"), 0.55)
    b.glow(b.soft(rain(b, 44, 90, 0.16, (12, 34), 0.8), 0.25), lin("D5E8E5"), 0.20)
    return b.picture(104, 0.34)


def night_shift(b):
    """The man of the outfit in black and neon blue: a plain dark scarf over nose and mouth, a warm lamp behind him."""
    lamp = (203, 50)
    near = b.far(*lamp)
    warm_c, blue = lin("FFB24A"), lin("2E8CFF")
    b.col[:] = ramp([(0.0, lin("8A5A24")), (0.18, lin("4C3A28")), (0.45, lin("1C2A33")), (1.0, lin("0A141B"))], near / 230)
    # the street behind: a wall of zinc sheets on the left, lights far away, mist round the lamp
    sheet = np.sin(b.x * 2 * math.pi / 9.0) * smooth(150, 60, b.x)
    b.col *= (1 + 0.18 * sheet + 0.22 * b.noise(3, 90, 0.6, 5))[..., None]
    rng = np.random.default_rng(6)
    for _ in range(15):
        x, y, r = rng.uniform(4, 252), rng.uniform(96, 200), rng.uniform(3, 8)
        c = (MARIGOLD, VERMILION, blue, CREAM)[int(rng.integers(4))]
        b.glow(b.soft(b.disc(x, y, r), 0.7), c, rng.uniform(0.05, 0.20))
    mist = np.clip(0.75 + 0.5 * b.noise(4, 60, 0.6, 5, (1.6, 0.8)), 0, 2)
    b.glow(np.exp(-(near / 74) ** 1.5) * mist, lin("F0A21C"), 0.62)
    way = np.arctan2(b.x - lamp[0], b.y - lamp[1])
    b.glow(np.exp(-(way / 0.62) ** 4) * np.exp(-near / 170) * (b.y > lamp[1]) * mist, lin("F0B95C"), 0.42)
    # the lamp: an enamel shade on its arm
    arm = b.line(curve([(262, 14), (228, 12), (207, 18), (203, 34)], 10), 3.4)
    b.put(b.soft(arm), lin("0B1013"))
    shade_ = b.shape(curve([(197, 32, 1), (209, 32, 1), (214, 40), (228, 50), (230, 54, 1), (176, 54, 1), (178, 50), (192, 40)], 6, True))
    outline(b, shade_, 1.6)
    b.put(b.soft(shade_), ramp([(0.0, lin("2F4A49")), (1.0, lin("0F1B1E"))], np.clip((b.x - 178) / 50, 0, 1)))
    b.glow(b.edge(shade_, -0.9, -1.1), lin("BFD6D0"), 0.35)
    bulb = b.disc(203, 56, 9, 7.5) * (b.y > 54)
    b.put(b.soft(bulb), lin("FFF3D2") * 2.2)
    b.glow(b.blur(bulb, 4), lin("FFC25A"), 1.7)
    b.glow(b.blur(bulb, 14), lin("FFA63A"), 1.6)
    lights = dict(key=(-0.45, -0.40, 0.80), key_c=(0.72, 0.86, 1.0), amb=(0.030, 0.034, 0.042))
    hot = ((0.94, -0.50), warm_c, 3.4, 0.62)
    cold = ((-1.0, 0.05), lin("4FA0FF"), 0.8, 0.9)
    # the jacket, open over a black shirt, its neon edges
    jacket = curve([(-10, 264, 1), (-4, 236), (26, 214), (72, 200), (128, 196), (184, 200), (230, 214), (260, 236), (266, 264, 1)], 8)
    m = b.shape(jacket)
    outline(b, m, 2.6)
    h = round_(b, m, 24) + creases(b, [([(28, 262), (52, 238), (80, 220)], 7, 3.4), ([(228, 262), (204, 238), (176, 220)], 7, 3.4), ([(4, 250), (24, 232), (48, 218)], 6, 2.6),
                                       ([(252, 250), (232, 232), (208, 218)], 6, 2.6)]) + b.noise(12, 60, 0.4, 3) * 2
    b.put(b.soft(m), b.lit(b.normals(h, 1.1), lin("20262C") * np.ones_like(b.col), key_k=0.75, spec=0.10, gloss=14, rims=[hot, cold], **lights))
    # the neon edges of the jacket
    pipe = [(curve([(34, 262), (52, 236), (74, 222), (80, 226)], 8), 1.0, None), (curve([(222, 262), (204, 236), (182, 222), (176, 226)], 8), 1.0, None)]
    p = b.lines(pipe, 2.2)
    b.glow(b.blur(p, 5), blue, 0.8)
    b.glow(b.blur(p, 1.6), blue, 0.9)
    b.put(b.soft(p, 0.3), lin("CFEAFF") * 1.2)
    # neck and head
    skin = lin("9A6A4C")
    ear = b.shape(curve([(80, 100), (76, 104), (74, 116), (78, 128), (84, 130)], 6, True), curve([(176, 100), (180, 104), (182, 116), (178, 128), (172, 130)], 6, True))
    face = curve([(128, 40), (104, 43), (86, 62), (81, 90), (82, 118), (88, 146), (102, 168), (128, 182), (154, 168), (168, 146), (174, 118), (175, 90), (170, 62), (152, 43)], 8, True)
    m = b.shape(face)
    whole = np.maximum(m, ear)
    outline(b, whole, 2.6)
    b.put(b.soft(ear), b.lit(b.normals(round_(b, ear, 5), 1.0), skin * 0.8 * np.ones_like(b.col), key_k=0.7, rims=[hot, cold], **lights))
    h = round_(b, m, 40, 0.80)
    for ex in (107, 149):
        s = 1 if ex < 128 else -1
        h -= 6.5 * np.exp(-(((b.x - ex) / 13) ** 2 + ((b.y - 105.5) / 6.5) ** 2))                                     # the sockets
        h += 4.2 * np.exp(-(((b.x - ex + s * 2) / 17) ** 2 + ((b.y - 92 - (ex - b.x) * s * 0.10) / 5.0) ** 2))         # the brows
        h += 3.6 * np.exp(-(((b.x - ex + s * 9) / 12) ** 2 + ((b.y - 121) / 8) ** 2))                                 # the cheek bones
    h += 6.5 * np.exp(-((b.x - 128) / 6.0) ** 2) * smooth(90, 118, b.y)                                            # the nose
    h -= 1.6 * np.exp(-((b.x - 128) / 3.4) ** 2 - ((b.y - 91) / 6) ** 2)
    tone = skin * (1 + 0.10 * b.noise(14, 20, 0.7, 4) + 0.05 * b.noise(15, 2.5, 0.7, 2))[..., None]
    c = b.lit(b.normals(b.blur(h, 1.0), 1.0), tone, key_k=0.95, wrap=0.10, spec=0.10, gloss=12, rims=[hot, cold], **lights)
    b.put(b.soft(m), c)
    b.dim(m * smooth(74, 52, b.y), 0.55)
    b.dim(m * (np.exp(-((b.x - 81) / 9) ** 2) + np.exp(-((b.x - 175) / 7) ** 2) * 0.4), 0.45)                        # the sides, shaved short
    # brows and eyes
    for ex, s in ((107, 1), (149, -1)):
        brow = [(ex - s * 16.5, 90.5), (ex - s * 9, 86.6), (ex + s * 3, 89.0), (ex + s * 13.5, 94.0), (ex + s * 13.5, 98.6), (ex + s * 3, 95.0), (ex - s * 8, 91.4)]
        br = b.shape(curve(brow, 6, True))
        b.put(b.soft(br, 0.5) * (0.86 + 0.14 * b.noise(16, 2, 0.6, 2)), lin("120B09"))
        e = b.shape(curve([(ex - 11.5, 105.4 - 0.6 * s, 1), (ex - 4, 102.0 + 0.7 * s), (ex + 4, 102.0 - 0.7 * s), (ex + 11.5, 105.4 + 0.6 * s, 1), (ex + 4, 109.4), (ex - 4, 109.4)], 8, True))
        b.put(b.blur(e, 1.6) * 0.7, lin("1C100C"))
        b.put(b.soft(e, 0.4), ramp([(0.0, lin("E9E6DE")), (0.6, lin("B9B6B0")), (1.0, lin("5F5A58"))], np.hypot((b.x - ex) / 13, (b.y - 106.5) / 7)))
        iris = b.disc(ex + 0.4, 104.6, 4.9) * e
        b.put(iris, ramp([(0.0, lin("050303")), (0.42, lin("050303")), (0.55, lin("6B3E20")), (1.0, lin("2A160C"))], b.far(ex + 0.4, 104.6) / 4.9))
        b.put(b.disc(ex + 2.0, 102.9, 1.3) * e, lin("FFE8BE") * 1.7)
        lid = b.line(curve([(ex - 11.8, 105.4 - 0.6 * s), (ex - 4, 101.6 + 0.7 * s), (ex + 4, 101.6 - 0.7 * s), (ex + 11.8, 105.4 + 0.6 * s)], 8), 1.9)
        b.put(b.soft(lid, 0.3), lin("0E0807"))
    # the hair: short at the sides, brushed up and back, strand over strand, the lamp behind it
    side = b.shape(curve([(80.5, 90, 1), (79, 66), (84, 48), (98, 38), (128, 34), (158, 38), (172, 48), (177, 66), (175.5, 90, 1), (171, 70), (164, 60), (150, 62),
                          (134, 57), (118, 61), (102, 58), (91, 63), (86, 72)], 6, True))
    rng = np.random.default_rng(31)

    def strand(t, high):
        """One strand from the hair line up: `t` along the brow, `high` 0..1 of the way to the crown."""
        x0 = 83 + 90 * t + rng.uniform(-2, 2)
        y0 = 63 - 5 * math.sin(math.pi * t) + rng.uniform(-3, 3)
        top = 40 - 30 * math.sin(math.pi * (0.17 + 0.66 * t)) + 7 + rng.uniform(-3.5, 3.5)
        lean = (t - 0.42) * 26 + 8 + rng.uniform(-3, 3)
        y1 = y0 + (top - y0) * high
        return curve([(x0, y0), (x0 + lean * 0.16, y0 + (y1 - y0) * 0.5), (x0 + lean * high, y1)], 6)
    back = b.lines([(strand(rng.uniform(0, 1), rng.uniform(0.9, 1.05)), rng.uniform(0.7, 1.4), 0.15) for _ in range(190)], 4.4)
    hair = np.maximum(side, back)
    outline(b, hair, 2.2)
    b.put(b.soft(hair, 0.3), lin("0A090B"))
    for i in range(16):
        high = 1.0 - 0.034 * i
        few = [(strand((k + rng.uniform(0, 1)) / 13, high * rng.uniform(0.86, 1.0)), rng.uniform(0.5, 1.2), 0.12) for k in range(13)]
        m = b.soft(b.lines(few, 3.4), 0.25) * hair
        tone_ = rng.uniform(0.35, 1.25)
        up = smooth(64, 18, b.y)
        c = lin("1D1A1D")[None, None] * tone_ + (0.26 * tone_ * smooth(150, 84, b.x) * up)[..., None] * lin("5C7F9F") \
            + (0.62 * tone_ * smooth(118, 176, b.x) * up)[..., None] * lin("FF9A3C")
        b.put(m * 0.92, c)
    b.dim(hair * smooth(50, 66, b.y) * smooth(80, 92, b.x) * smooth(176, 164, b.x), 0.45)
    b.glow(b.soft(b.edge(hair, 1.3, -0.8), 0.3) * smooth(104, 172, b.x), lin("FFB65A"), 0.85)
    b.glow(b.soft(b.edge(hair, -0.9, -0.6), 0.3) * smooth(140, 80, b.x), lin("4FA0FF"), 0.26)
    # the scarf: once round the neck, once over nose and mouth
    wool = lin("1A2126")
    hot = ((0.94, -0.50), warm_c, 2.6, 1.15)
    cold = ((-1.0, 0.05), lin("4FA0FF"), 0.55, 1.2)
    for poly, deep, folds, k in (
            (curve([(90, 226, 1), (118, 222), (124, 262, 1), (84, 262, 1)], 6, True), 7, [([(98, 262), (102, 240), (106, 226)], 4, 2.6), ([(112, 262), (113, 244), (112, 228)], 4, 2.2)], 0.75),
            (curve([(58, 206), (66, 190), (88, 180), (128, 178), (170, 180), (190, 188), (199, 204), (194, 222), (170, 234), (132, 240), (92, 238), (66, 226)], 8, True), 15,
             [([(66, 206), (96, 222), (138, 226), (186, 212)], 6, 4.4), ([(72, 194), (100, 208), (142, 212), (192, 200)], 5, 3.6), ([(96, 234), (128, 236), (166, 228)], 4, 2.6)], 0.9),
            (curve([(78, 118, 1), (96, 119), (113, 112), (128, 107), (143, 112), (160, 119), (178, 118, 1), (179, 146), (172, 172), (156, 194), (128, 203), (100, 194), (84, 172), (77, 146)], 8, True), 17,
             [([(80, 130), (104, 135), (128, 128), (152, 135), (176, 130)], 4, 2.6), ([(80, 150), (100, 158), (128, 152)], 5, 3.4), ([(176, 144), (158, 156), (132, 160)], 5, 3.4),
              ([(86, 174), (108, 178), (140, 172)], 5, 3.2), ([(170, 168), (150, 180), (124, 188)], 5, 3.0)], 1.0)):
        m = b.shape(poly)
        outline(b, m, 2.6)
        h = round_(b, m, deep) + creases(b, folds)
        if k == 1.0:
            h += 9 * np.exp(-((b.x - 128) / 9.0) ** 2) * smooth(100, 128, b.y) * smooth(168, 134, b.y)              # the nose under it
        weave = np.sin(b.x * 3.3 + b.y * 0.4) * np.sin(b.y * 3.3)
        c = b.lit(b.normals(h, 1.25), wool * k * (1 + 0.10 * weave + 0.12 * b.noise(31, 9, 0.7, 3))[..., None], key_k=1.0, spec=0.04, gloss=8, rims=[hot, cold], **lights)
        b.put(b.soft(m), c)
    return b.picture(105, 0.34)


def three_hits(b):
    """A steel plate with three bullet holes, their rims hot; the last one was hit just now."""
    b.col[:] = ramp([(0.0, lin("26343A")), (1.0, lin("080D10"))], b.far(60, 40) / 260)
    plate = b.shape([(44, 9), (247, 9), (247, 247), (9, 247), (9, 44)])
    outline(b, plate, 5.0, lin("05080A"))
    holes = [(80, 178, 20.0, 0.42, 3), (110, 92, 21.0, 0.70, 5), (182, 124, 27.0, 1.0, 8)]           # x, y, radius, heat, seed
    h = np.clip(b.depth(plate, 5), 0, 5) * 1.1
    h = h + b.noise(2, 120, 0.4, 3) * 2.2
    heat, bare, hole_, wall, near_ = (np.zeros((b.H, b.W), F) for _ in range(5))
    for x, y, r, hot, seed in holes:
        rng = np.random.default_rng(seed)
        a = np.arctan2(b.y - y, b.x - x)
        d = b.far(x, y)
        w = sum(rng.uniform(0.3, 1.0) / k * np.cos(k * a + rng.uniform(0, 6.3)) for k in range(2, 10)) * 0.055
        teeth = np.abs(np.sin(a * 3.5 + rng.uniform(0, 3))) ** 0.6
        e = d - r * (1 + w)                                                                     # points outside the torn edge
        lip = np.exp(-((e - 2.6) / 2.6) ** 2) * (3.4 + 2.6 * teeth)
        dent = -9.0 * np.exp(-np.clip(e, 0, None) / 10.0)
        ripple = 0.8 * np.exp(-((e - 17) / 5.0) ** 2)
        h += np.where(e > -3, lip + dent + ripple, -14)
        near_ += np.exp(-np.clip(e - 6, 0, None) / 15.0)
        hole_ = np.maximum(hole_, smooth(0.35, -0.35, e))
        wall = np.maximum(wall, smooth(0.3, -0.3, e) * smooth(-1.0, 1.0, np.hypot(b.x - x + r * 0.13, b.y - y + r * 0.17) - r * 0.93 * (1 + w)) * (0.55 + hot))
        heat += hot * np.exp(-np.clip(e, 0, None) / (3.6 + 5.4 * hot)) * (e > -3)
        flake = b.noise(seed + 20, 16, 0.75, 5) * 13 + 11 * np.cos(a * 5 + seed) * 0.5
        bare = np.maximum(bare, smooth(16, 12, e + flake - 6 * hot))
    grain_ = b.noise(7, 26, 0.8, 5, (3.5, 0.10))                                                  # the way the steel was brushed
    grit = b.noise(9, 10, 0.78, 5)
    worn = np.clip(np.maximum(bare, smooth(0.62, 0.90, grit * 0.75 + 0.9 * np.exp(-b.depth(plate, 12) / 3.2))), 0, 1)
    rng = np.random.default_rng(12)
    scr = []
    for _ in range(26):
        x, y, a, L = rng.uniform(14, 240), rng.uniform(14, 240), rng.uniform(-0.7, -0.2), rng.uniform(8, 46)
        scr.append(([(x, y), (x + math.cos(a) * L, y + math.sin(a) * L)], rng.uniform(0.3, 0.9), 0.3))
    scratch = b.lines(scr, 0.9)
    worn = np.clip(worn + scratch * 0.5, 0, 1)
    edge = b.blur(worn, 0.5)
    n = b.normals(h - edge * 0.5 + grit * 0.10 + grain_ * 0.10 * worn - scratch * 0.35, 1.0)
    paint = lin("3E5C5C") * (1 + 0.16 * b.noise(14, 70, 0.6, 5) + 0.05 * grain_)[..., None]
    steel = lin("9AA3A0") * (1 + 0.20 * grain_)[..., None]
    alb = paint * (1 - worn)[..., None] + steel * worn[..., None]
    c = b.lit(n, alb, key=(-0.58, -0.66, 0.48), key_c=(1.0, 0.97, 0.90), key_k=1.15, amb=(0.030, 0.036, 0.040), spec=0.42, gloss=20, spec_c=(1.0, 0.96, 0.88),
              rims=[((0.8, 0.6), TEAL, 0.5, 1.0)])
    c *= (0.62 + 0.55 * smooth(330, 40, b.x + b.y * 1.05))[..., None]
    # soot round the holes, rust that ran down from the bolts
    c *= (1 - 0.62 * np.clip(near_, 0, 1) * (0.72 + 0.5 * b.noise(15, 12, 0.7, 4)))[..., None]
    b.put(b.soft(plate), c)
    for x, y in ((229, 28), (229, 229), (28, 229), (62, 28)):
        run = np.exp(-((b.x - x) / 5.0) ** 2) * smooth(y, y + 6, b.y) * np.exp(-np.clip(b.y - y, 0, None) / 26) * (0.6 + 0.8 * b.noise(17, 5, 0.6, 3, (0.5, 6)))
        b.put(np.clip(run, 0, 1) * plate * 0.7, lin("6A3B22"))
        b.dim(b.disc(x + 1.6, y + 2.0, 10.5), 0.55)
        ring = b.shape([(x + 9.5 * math.cos(math.radians(60 * i + 12)), y + 9.5 * math.sin(math.radians(60 * i + 12))) for i in range(6)])
        b.put(b.soft(b.blur(ring, 1.2)), lin("0A0F11"))
        hh = np.clip(b.depth(ring, 3), 0, 3) * 1.5
        b.put(b.soft(ring), b.lit(b.normals(hh), lin("7F8A86") * np.ones_like(b.col), key_k=1.1, amb=(0.05, 0.05, 0.05), spec=0.5, gloss=18, rims=[((1, 0.4), lin("FF8A3A"), 0.9, 0.5)]))
    # the heat: white at the torn edge, orange, red, gone
    t = np.clip(heat, 0, 1.05)
    glow = ramp([(0.0, lin("000000")), (0.18, lin("3A0A05")), (0.40, lin("C22C10")), (0.66, lin("FF7A1C")), (0.86, lin("FFC65A") * 1.3), (1.0, lin("FFF4D6") * 1.7)], t)
    b.col += glow * plate[..., None] * (0.75 + 0.35 * b.noise(18, 6, 0.7, 4))[..., None]
    b.put(b.soft(hole_), lin("030405"))
    b.col += ramp([(0.0, lin("000000")), (0.5, lin("7A1A0A")), (0.9, lin("FF7A1C")), (1.5, lin("FFE0A0") * 1.4)], wall * 1.02) * smooth(0, 0.1, wall)[..., None]
    x, y, r = holes[2][:3]
    d = b.far(x, y)
    b.glow(np.exp(-np.clip(d - r, 0, None) / 24) * (1 - hole_), lin("FF7A1E"), 0.55)
    b.glow(np.exp(-np.clip(b.far(*holes[1][:2]) - 21, 0, None) / 13) * (1 - hole_), lin("E8452C"), 0.22)
    # smoke from the last one
    warp = b.noise(19, 40, 0.6, 5)
    up = np.clip((y - b.y) / 120, 0, 1.2)
    wisp = np.exp(-((b.x - x - 10 * np.sin(up * 7.5) * up - 14 * up + warp * 24 * up) / (5 + 20 * up)) ** 2) * smooth(y - 6, y - 26, b.y) * (1 - up / 1.2) * (0.75 + 0.6 * b.noise(20, 22, 0.7, 5))
    b.put(np.clip(wisp, 0, 1) * 0.50, lin("A7A59C"))
    # sparks fly out of it
    burst = []
    rng = np.random.default_rng(44)
    for _ in range(46):
        a, r0 = rng.uniform(0, 2 * math.pi), r * rng.uniform(1.10, 1.7)
        L = rng.uniform(4, 22) * (1.3 - 0.5 * abs(math.sin(a)))
        burst.append(([(x + math.cos(a) * r0, y + math.sin(a) * r0), (x + math.cos(a) * (r0 + L), y + math.sin(a) * (r0 + L))], rng.uniform(0.5, 1.2), 0.15))
    m = b.lines(burst, 1.6)
    solid = 1 - hole_
    burn(b, [m * solid, m * 0, m * 0], 0.95)
    burn(b, [k * solid for k in sparks(b, 46, (x, y), 130, 210, 260, (-215, 35), (0.14, 0.62), 0.95)], 1.0)
    return b.picture(106, 0.30)


def puffs(b, many, seed, warp=9.0, size=34, fine=0.35, octaves=5):
    """Billows: balls [(x, y, r)] grown into one another, their edges torn by noise; their height."""
    X = b.x + b.noise(seed, size, 0.62, octaves) * warp + b.noise(seed + 1, size * 0.28, 0.6, 3) * warp * fine
    Y = b.y + b.noise(seed + 2, size, 0.62, octaves) * warp + b.noise(seed + 3, size * 0.28, 0.6, 3) * warp * fine
    h = np.zeros((b.H, b.W), F)
    for x, y, r in many:
        R = r + warp * 1.6
        x0, x1, y0, y1 = max(0, int((x - R) * b.ss)), min(b.W, int((x + R) * b.ss) + 1), max(0, int((y - R) * b.ss)), min(b.H, int((y + R) * b.ss) + 1)
        if x1 <= x0 or y1 <= y0:
            continue
        d = ((X[y0:y1, x0:x1] - x) ** 2 + (Y[y0:y1, x0:x1] - y) ** 2) / (r * r)
        np.maximum(h[y0:y1, x0:x1], r * np.sqrt(np.clip(1 - d, 0, 1)), out=h[y0:y1, x0:x1])
    return h


def smoke(b, many, seed, swirl, wind, fine=0.40, steps=14):
    """Smoke: soft balls [(x, y, r, how thick)] that the air has drawn out into wisps; how thick it is in each cell. swirl: how
    wide the air's whirls are, wind: how far it has carried the smoke (points)."""
    air = b.noise(seed, swirl, 0.50, 4)
    gy, gx = np.gradient(air * b.ss)
    k = wind / steps / (np.sqrt((gx * gx + gy * gy).mean()) + 1e-6)
    x, y = b.x.copy(), b.y.copy()

    def there():
        return np.clip((y * b.ss - b.oy).astype(int), 0, b.H - 1), np.clip((x * b.ss - b.ox).astype(int), 0, b.W - 1)
    for _ in range(steps):                                                     # back along the air to where each bit came from
        at = there()
        x, y = x - gy[at] * k, y + gx[at] * k
    thick = np.zeros((b.H, b.W), F)
    for cx, cy, r, much in many:
        thick += much * np.exp(-((x - cx) ** 2 + (y - cy) ** 2) / (r * r))
    return b.blur(np.clip(thick * (1 + fine * b.noise(seed + 1, 22, 0.62, 5)[there()]), 0, None), 0.9)


def lit_smoke(b, thick, dark, colour, light):
    """How much of what is behind it the smoke covers, and its colour: bright where the light from the upper left comes in."""
    before = b.shift(b.blur(thick, 3.5), 7, 9) + 0.6 * b.shift(b.blur(thick, 7), 15.4, 19.8)
    return 1 - np.exp(-2.0 * thick), ramp([(0.0, dark), (0.45, colour), (1.0, light)], np.exp(-1.5 * before))


def toxic(b):
    """A black hood, a gas mask with two green eyes, green smoke behind him before a tiled wall."""
    green, pale = lin("4FD12F"), lin("C8F6A0")
    # the wall: glazed tiles, dirty joints, a few broken ones
    w, hgt = 32.0, 32.0
    u, v = (b.x + 9) / w, (b.y + 5) / hgt
    fx, fy = np.abs(u - np.round(u)) * w, np.abs(v - np.round(v)) * hgt
    joint = np.minimum(fx, fy)
    iu, iv = np.floor(u).astype(int) + 40, np.floor(v).astype(int) + 40
    rnd = np.random.default_rng(5).random((90, 90))
    own = rnd[iv, iu]
    tile = smooth(0.7, 2.0, joint)
    hh = np.clip(joint, 0, 3.4) * 0.8
    lean = np.random.default_rng(6).normal(0, 0.05, (90, 90, 2))
    n = bent(b.normals(hh + b.noise(8, 40, 0.5, 2) * 0.5, 1.0), lean[iv, iu, 0], lean[iv, iu, 1])
    alb = lin("8C9C80") * (0.74 + 0.36 * own + 0.12 * b.noise(9, 60, 0.6, 5))[..., None] * tile[..., None] + lin("1B211A") * (1 - tile)[..., None]
    gone = (own > 0.93) * tile
    alb = alb * (1 - gone)[..., None] + lin("3B3A2C") * gone[..., None]
    b.col[:] = b.lit(n, alb, key=(-0.5, -0.62, 0.60), key_c=(0.92, 1.0, 0.82), key_k=0.62, amb=(0.018, 0.026, 0.016), spec=0.55 * (1 - gone) * tile, gloss=42)
    b.col *= (1.05 - 0.90 * smooth(20, 235, np.hypot(b.x - 40, b.y - 10)))[..., None]
    # the smoke: it rolls up on both sides, the far cloud darker
    rng = np.random.default_rng(14)
    near = lin("143619"), lin("479332"), lin("BDEE8A")
    for layer, colours, k in ((0, (lin("0E2412"), lin("2A5F26"), lin("5E9A48")), 0.85), (1, near, 1.0)):
        many = []
        for sd in (-1, 1):
            for i in range(15):
                t = i / 14
                many.append((128 + sd * (120 - 26 * t + rng.uniform(-20, 20)), 270 - t * (222 - 46 * layer), rng.uniform(18, 34) * (1.0 - 0.45 * t), rng.uniform(0.5, 1.0) * (1.0 - 0.42 * t)))
        m, c = lit_smoke(b, smoke(b, many, 30 + 7 * layer, 76, 27), *colours)
        b.put(m * k, c)
    lights = dict(key=(-0.55, -0.62, 0.55), key_c=(0.86, 1.0, 0.86), amb=(0.010, 0.016, 0.010))
    rims = [((-1.0, -0.3), lin("A8E890"), 0.34, 1.3), ((1.0, -0.1), lin("4FD12F"), 0.75, 1.3)]
    # the hood
    hood = curve([(18, 266, 1), (30, 214), (40, 160), (43, 108), (56, 66), (84, 38), (128, 26), (172, 38), (200, 66), (213, 108), (216, 160), (226, 214), (238, 266, 1)], 8)
    m = b.shape(hood)
    outline(b, m, 3.0)
    h = round_(b, m, 24) + b.noise(41, 60, 0.42, 3) * 2.4 + creases(b, [([(50, 118), (62, 86), (84, 62)], 8, 4.0), ([(38, 200), (50, 160), (58, 128)], 8, 4.0), ([(30, 256), (44, 224), (58, 196)], 8, 4.0),
            ([(206, 118), (194, 86), (172, 62)], 8, 4.0), ([(218, 200), (206, 160), (198, 128)], 8, 4.0), ([(226, 256), (212, 224), (198, 196)], 8, 4.0), ([(84, 262), (86, 240), (96, 218)], 6, 3.0),
            ([(172, 262), (170, 240), (160, 218)], 6, 3.0)])
    b.put(b.soft(m), b.lit(b.normals(h, 1.15), lin("141A19") * (1 + 0.15 * b.noise(42, 7, 0.7, 3))[..., None], key_k=1.0, spec=0.10, gloss=12, rims=rims, **lights))
    # the mask: rubber, its seam, the glasses, the filter
    mask = curve([(128, 58), (96, 62), (72, 82), (64, 112), (70, 142), (86, 164), (106, 178), (128, 182), (150, 178), (170, 164), (186, 142), (192, 112), (184, 82), (160, 62)], 8, True)
    m = b.shape(mask)
    b.dim(b.blur(m, 7), 0.75)
    outline(b, m, 2.4)
    h = round_(b, m, 34, 0.85)
    h += 5 * np.exp(-((b.x - 128) / 7) ** 2) * smooth(70, 110, b.y)
    c = b.lit(b.normals(h, 1.0), lin("34463D") * (1 + 0.10 * b.noise(44, 6, 0.7, 3))[..., None], key_k=1.05, spec=0.30, gloss=14, rims=rims, **lights)
    b.put(b.soft(m), c)
    seam = b.line(turn(mask, 0, (128, 120), 0.92, (128, 120)), 1.2, closed=True)
    b.dim(b.soft(seam) * m, 0.5)
    b.glow(b.soft(b.shift(seam, 0.7, 0.8)) * m, lin("9FC0A6"), 0.10)
    for x, s in ((95, 1), (161, -1)):
        y, r = 106, 26.5
        ring = b.disc(x, y, r)
        b.dim(b.blur(b.shift(ring, 1.5, 2.5), 2) * m, 0.6)
        outline(b, ring, 2.0)
        d = b.far(x, y)
        hh = 5.0 * np.exp(-((d - r + 4.0) / 2.6) ** 2)
        b.put(ring, b.lit(b.normals(hh, 1.0), lin("26332D") * np.ones_like(b.col), key_k=1.35, spec=0.6, gloss=16, rims=rims, **lights))
        for i in range(8):
            bx, by = x + (r - 3.6) * math.cos(i * math.pi / 4 + 0.4), y + (r - 3.6) * math.sin(i * math.pi / 4 + 0.4)
            b.put(b.disc(bx, by, 1.3), lin("0B100D"))
        glass = b.disc(x, y, r - 7.5)
        t = np.hypot(b.x - x + 2, b.y - y + 3) / (r - 7.5)
        b.put(glass, ramp([(0.0, lin("E6FFC0") * 1.5), (0.30, lin("8CF25A") * 1.25), (0.70, lin("2FA31E")), (1.05, lin("0A3A0C"))], t))
        b.put(b.soft(b.edge(glass, -1.6, -1.6)) * 0.8, lin("062008"))
        shine = b.shape(curve([(x - 11, y - 3), (x - 8, y - 10), (x - 1, y - 13), (x - 4, y - 8), (x - 7, y - 3)], 6, True))
        b.glow(b.soft(shine, 0.5) * glass, lin("FFFFFF"), 0.75)
        b.glow(b.blur(glass, 6), green, 0.60)
        b.glow(b.blur(glass, 16), green, 0.24)
    # the filter: a can with ribs, two valves beside it
    for x in (86, 170):
        k = b.disc(x, 168, 12)
        outline(b, k, 2.2)
        d = b.far(x, 168)
        hh = 4 * np.exp(-((d - 9) / 2.0) ** 2) + 3 * np.exp(-(d / 4.0) ** 2)
        b.put(k, b.lit(b.normals(hh), lin("232C28") * np.ones_like(b.col), key_k=1.3, spec=0.5, gloss=14, rims=rims, **lights))
    can = curve([(96, 158), (128, 150), (160, 158), (163, 170, 1), (160, 224, 1), (128, 234), (96, 224, 1), (93, 170, 1)], 6, True)
    m = b.shape(can)
    b.dim(b.blur(m, 5), 0.6)
    outline(b, m, 2.8)
    round_x = np.sqrt(np.clip(1 - ((b.x - 128) / 36) ** 2, 0.02, 1))
    bow = b.y - 7 * round_x                                                                          # the ribs bend round the can
    rib = np.zeros_like(bow)
    for y in (166, 180, 194, 208):
        rib += np.exp(-((bow - y) / 3.0) ** 4)
    nx = (b.x - 128) / 37
    ny = -np.gradient(rib * b.ss, axis=0) * 0.30
    n = np.stack([nx, np.clip(ny, -0.8, 0.8), np.full_like(nx, 0.72)], -1)
    n /= np.sqrt((n * n).sum(-1, keepdims=True))
    alb = lin("56625B") * np.clip(rib, 0, 1)[..., None] + lin("0E1311") * (1 - np.clip(rib, 0, 1))[..., None]
    b.put(b.soft(m), b.lit(n, alb, key_k=1.15, spec=0.45, gloss=16, rims=rims, **lights))
    b.glow(b.edge(m, 0, -1.4), lin("B8D8BC"), 0.35)
    # the smoke that drifts in front of him
    many = [(x + rng.uniform(-8, 8), rng.uniform(252, 270) - 24 * (abs(x - 128) / 128) ** 2, rng.uniform(16, 26), rng.uniform(0.6, 1.2)) for x in range(-6, 266, 17)]
    m, c = lit_smoke(b, smoke(b, many, 61, 66, 24), *near)
    b.put(m * smooth(200, 242, b.y), c)
    return b.picture(107, 0.34)


def saw_roof(x, ground, w, high, teeth, rise):
    """A factory hall with a sawtooth roof: its outline."""
    out = [(x, ground), (x, ground - high)]
    step = w / teeth
    for i in range(teeth):
        out += [(x + i * step, ground - high - rise), (x + (i + 1) * step, ground - high)]
    return out + [(x + w, ground)]


def chimney(x, ground, high, w):
    """A brick chimney, a little wider at the foot, two rings at its mouth."""
    return [[(x - w * 0.5, ground), (x - w * 0.34, ground - high), (x + w * 0.34, ground - high), (x + w * 0.5, ground)],
            [(x - w * 0.46, ground - high - w * 0.1), (x + w * 0.46, ground - high - w * 0.1), (x + w * 0.46, ground - high + w * 0.16), (x - w * 0.46, ground - high + w * 0.16)],
            [(x - w * 0.43, ground - high + w * 0.7), (x + w * 0.43, ground - high + w * 0.7), (x + w * 0.43, ground - high + w * 0.9), (x - w * 0.43, ground - high + w * 0.9)]]


def visor(b):
    """A helmet from the front; its glowing visor mirrors the evening over the works."""
    b.col[:] = ramp([(0.0, lin("8A7A52")), (0.28, lin("4B4A33")), (0.62, lin("20261C")), (1.0, lin("0B100D"))], np.hypot((b.x - 38) / 235, (b.y - 14) / 235))
    b.col *= (1 + 0.20 * b.noise(2, 110, 0.6, 5) + 0.10 * np.sin(b.x * 2 * math.pi / 10.0) * smooth(190, 90, b.x))[..., None]
    way = np.arctan2(b.x + 20, b.y + 40)
    beam = sum(np.exp(-((way - a) / w) ** 2) * k for a, w, k in ((0.52, 0.045, 1.0), (0.68, 0.03, 0.7), (0.83, 0.06, 0.8), (1.02, 0.03, 0.4)))
    b.glow(beam * smooth(330, 40, b.far(0, 0)) * (0.8 + 0.4 * b.noise(3, 60, 0.6, 4)), lin("E8C27A"), 0.24)
    lights = dict(key=(-0.58, -0.62, 0.53), key_c=(1.0, 0.95, 0.80), amb=(0.026, 0.030, 0.024))
    rims = [((1.0, -0.15), lin("F0A21C"), 0.75, 1.1), ((-1.0, -0.3), lin("E9DDB8"), 0.35, 1.2)]
    # jacket and collar
    for poly, deep, col, folds in (
            (curve([(-10, 266, 1), (-2, 238), (30, 218), (72, 206), (128, 202), (184, 206), (226, 218), (258, 238), (266, 266, 1)], 8), 22, "333A2B",
             [([(22, 264), (50, 240), (82, 222)], 8, 4.0), ([(234, 264), (206, 240), (174, 222)], 8, 4.0)]),
            (curve([(72, 226), (78, 198), (98, 190), (128, 188), (158, 190), (178, 198), (184, 226), (172, 246), (128, 254), (84, 246)], 8, True), 11, "3D4532",
             [([(82, 226), (106, 240), (150, 240), (174, 226)], 5, 3.4)])):
        m = b.shape(poly)
        outline(b, m, 2.8)
        h = round_(b, m, deep) + creases(b, folds) + b.noise(12, 60, 0.4, 3) * 2
        b.put(b.soft(m), b.lit(b.normals(h, 1.1), lin(col) * (1 + 0.12 * b.noise(13, 6, 0.7, 3))[..., None], key_k=0.95, spec=0.05, gloss=10, rims=rims, **lights))
    # the hood under the helmet: black cloth over mouth and chin
    chin = curve([(72, 128, 1), (184, 128, 1), (182, 160), (170, 188), (150, 206), (128, 211), (106, 206), (86, 188), (74, 160)], 8, True)
    m = b.shape(chin)
    outline(b, m, 2.6)
    h = round_(b, m, 28, 0.85) + 7 * np.exp(-((b.x - 128) / 9) ** 2) * smooth(150, 168, b.y) * smooth(184, 170, b.y) + creases(b, [
        ([(80, 170), (100, 182), (124, 184)], 5, 2.4), ([(176, 170), (158, 184), (134, 190)], 5, 2.4), ([(92, 194), (116, 200), (142, 199)], 5, 2.2)])
    b.put(b.soft(m), b.lit(b.normals(b.blur(h, 2.4), 1.1), lin("191C19") * (1 + 0.12 * b.noise(15, 4, 0.7, 2))[..., None], key_k=1.0, spec=0.06, gloss=9, rims=rims, **lights))
    # the shell
    shell = curve([(128, 23), (96, 28), (67, 46), (50, 74), (44, 108), (45, 142), (52, 160), (66, 164), (74, 152), (74, 126), (182, 126), (182, 152), (190, 164),
                   (204, 160), (211, 142), (212, 108), (206, 74), (189, 46), (160, 28)], 8, True)
    m = b.shape(shell)
    outline(b, m, 3.2)
    nx, ny = (b.x - 128) / 92, (b.y - 120) / 104
    n = np.stack([nx, ny, np.sqrt(np.clip(1 - nx * nx - ny * ny, 0.03, 1))], -1).astype(F)
    n /= np.sqrt((n * n).sum(-1, keepdims=True))
    grit = b.noise(21, 8, 0.75, 5)
    rim_in = 5.5 - np.clip(b.depth(m, 5.5), 0, 5.5)
    worn = smooth(0.72, 1.06, grit * 0.72 + 0.66 * np.exp(-((rim_in - 3.4) / 1.3) ** 2) + 0.05)
    rng = np.random.default_rng(16)
    scr = []
    for _ in range(26):
        x, y, a, L = rng.uniform(58, 196), rng.uniform(32, 104), rng.uniform(-0.8, 0.4), rng.uniform(4, 16)
        scr.append(([(x, y), (x + math.cos(a) * L, y + math.sin(a) * L)], rng.uniform(0.4, 1.0), 0.3))
    scratch = b.lines(scr, 0.7)
    worn = np.clip(worn + scratch * 0.4, 0, 1)
    sx, sy = slope(b, grit * 0.05 - worn * 0.14 + np.where(rim_in > 0, -0.12 * rim_in ** 1.6, 0))
    paint = lin("5B6444") * (1 + 0.14 * b.noise(22, 26, 0.6, 4))[..., None]
    c = b.lit(bent(n, sx, sy), paint * (1 - worn)[..., None] + lin("A6A48E") * worn[..., None], key_k=1.12, spec=0.22, gloss=16, rims=rims, **lights)
    b.put(b.soft(m), c)
    b.dim(b.soft(b.line([(128, 26), (128, 98)], 1.2)) * m, 0.35)
    # the mount on its brow, the rails at its sides
    for poly, tone_ in (([(110, 48), (146, 48), (151, 56), (149, 80), (141, 87), (115, 87), (107, 80), (105, 56)], "20241F"), ([(116, 55), (140, 55), (138, 78), (118, 78)], "0A0D0B")):
        k = b.shape(poly)
        outline(b, k, 1.6)
        b.put(b.soft(k), b.lit(b.normals(np.clip(b.depth(k, 3), 0, 3) * 1.3), lin(tone_) * np.ones_like(b.col), key_k=1.4, spec=0.5, gloss=15, rims=rims, **lights))
    for x, y in ((112, 60), (144, 60), (112, 77), (144, 77)):
        b.put(b.disc(x, y, 1.7), lin("7F836E"))
    for s in (-1, 1):
        rail = b.shape([(128 + s * 62, 90), (128 + s * 80, 84), (128 + s * 82, 91), (128 + s * 64, 98)])
        outline(b, rail, 1.4)
        b.put(b.soft(rail), b.lit(b.normals(np.clip(b.depth(rail, 2), 0, 2)), lin("23271F") * np.ones_like(b.col), key_k=1.3, spec=0.4, gloss=14, rims=rims, **lights))
        # the cup over the ear, its small lamp
        x = 128 + s * 81
        cup = b.shape(curve([(x - 12, 112), (x, 107), (x + 12, 112), (x + 14, 134), (x + 11, 154), (x, 160), (x - 11, 154), (x - 14, 134)], 6, True))
        outline(b, cup, 2.8)
        hh = round_(b, cup, 8, 0.8) - 1.8 * np.exp(-((b.depth(cup, 9) - 6.5) / 0.9) ** 2)
        b.put(b.soft(cup), b.lit(b.normals(hh), lin("2C3228") * np.ones_like(b.col), key_k=1.25, spec=0.35, gloss=14, rims=rims, **lights))
        led = b.disc(x, 122, 2.6)
        b.put(led, lin("D8FFC0") * 1.4)
        b.glow(b.blur(led, 3.2), lin("4FD12F"), 2.0)
        b.glow(b.blur(led, 8), lin("4FD12F"), 1.4)
    # the visor: its black frame, the glass
    frame = curve([(52, 106), (62, 99), (94, 95), (128, 94), (162, 95), (194, 99), (204, 106), (205, 128), (197, 146), (172, 156), (148, 154), (136, 143), (128, 140),
                   (120, 143), (108, 154), (84, 156), (59, 146), (51, 128)], 8, True)
    m = b.shape(frame)
    b.dim(b.blur(b.shift(m, 0, 3), 4), 0.5)
    outline(b, m, 1.6)
    b.put(b.soft(m), b.lit(b.normals(np.clip(b.depth(m, 4), 0, 4) * 1.1), lin("171A16") * np.ones_like(b.col), key_k=1.4, spec=0.5, gloss=16, rims=rims, **lights))
    glass = np.clip(b.soft((b.depth(m, 7) > 5.2).astype(F), 0.5), 0, 1)
    bow = b.y - 3.0 * ((b.x - 128) / 70) ** 2 * -1
    g = ramp([(0.0, lin("E2571B")), (0.30, lin("F58A22")), (0.58, lin("FFC253") * 1.15), (0.72, lin("FFE7A8") * 1.35), (0.80, lin("FFB03C") * 1.1), (1.0, lin("B53A14"))], (bow - 97) / 58)
    sun = b.far(158, 133)
    g = g + np.exp(-(sun / 10) ** 2)[..., None] * lin("FFF3C8") * 0.9 + np.exp(-(sun / 26) ** 2)[..., None] * lin("FFC860") * 0.35
    b.put(glass, g)
    # what it mirrors: the works against the low sun
    line = 141
    tp, tl = water_tower(92, line, 0.27)
    works = [saw_roof(108, line, 34, 4, 4, 4), *chimney(103, line, 25, 4.4), *chimney(148, line, 15, 3.4), [(44, line - 1.4), (212, line - 1.4), (212, 170), (44, 170)],
             [(166, line), (166, line - 7), (174, line - 10), (182, line - 7), (182, line)], *tp]
    lines_ = palm((70, line), (66, line - 21), 2, 11, 3, 11, 1.5, 0.2) + palm((188, line), (192, line - 17), -2, 9, 5, 11, 1.3, 0.2) + tl
    sil = np.maximum(b.shape(*works), b.lines(lines_, 1.0))
    b.put(b.soft(sil, 0.25) * glass * 0.94, lin("33100A"))
    glare = b.shape([(60, 158), (112, 88), (126, 88), (74, 158)], [(82, 158), (134, 88), (138, 88), (86, 158)])
    b.glow(b.soft(glare, 0.4) * glass * smooth(150, 100, b.y) * (1 - 0.6 * sil), lin("FFF0CC"), 0.40)
    b.glow(b.soft(b.edge(glass, 0, 1.2)), lin("FFD890"), 0.35)
    b.put(b.soft(b.edge(glass, 0, -1.6)) * 0.7, lin("4A1408"))
    b.glow(b.blur(glass, 4) * (1 - glass), lin("FF8A24"), 0.22)
    b.glow(b.blur(glass, 16) * (1 - 0.7 * glass), lin("F0701E"), 0.34)
    # the microphone
    arm = b.line(curve([(52, 150), (58, 172), (80, 188), (104, 190)], 8), 2.0)
    for w, c in ((4.0, "070A08"), (2.0, "4A5042")):
        b.put(b.soft(b.line(curve([(52, 152), (58, 173), (80, 189), (106, 190)], 8), w)), lin(c))
    k = b.shape(curve([(103, 185), (112, 184), (119, 188), (119, 193), (112, 197), (103, 195)], 6, True))
    outline(b, k, 1.8)
    b.put(b.soft(k), b.lit(b.normals(round_(b, k, 4)), lin("2A2F27") * np.ones_like(b.col), key_k=1.3, spec=0.3, gloss=12, rims=[((0, -1), lin("FF9A3A"), 1.4, 0.7)], **lights))
    return b.picture(108, 0.34)


# ================================================================ the name cards: the name stands on the left, so it stays calm
def gravel(b, seed, top, foot, eye, near, count):
    """Broken stone on the ground from y = top to foot, bigger towards us (eye: the height of the horizon, near: a stone's
    size at the foot): how bright each stone is, and its edge that looks to the upper right."""
    rng = np.random.default_rng(seed)
    (tone, dt), (edge, de) = b._im(), b._im()
    for y in np.sort(top + (foot - top) * rng.uniform(0, 1, count) ** 0.80):
        r = near * (y - eye) / (foot - eye) * rng.uniform(0.55, 1.25)
        x, n = rng.uniform(-3, b.w + 3), int(rng.integers(5, 8))
        pts = [(x + math.cos(v) * r * rng.uniform(0.8, 1.15), y + math.sin(v) * r * 0.66 * rng.uniform(0.8, 1.15)) for v in np.sort(rng.uniform(0, 2 * math.pi, n))]
        dt.polygon(b._px([(px, py + r * 0.35) for px, py in pts]), fill=6)                        # its shadow
        dt.polygon(b._px(pts), fill=int(rng.uniform(70, 235)))
        de.polygon(b._px(pts), fill=0)
        de.line(b._px([(x + math.cos(v) * r * 0.86, y + math.sin(v) * r * 0.56) for v in (-1.9, -1.2, -0.5, 0.1)]), fill=int(rng.uniform(60, 255)), width=max(1, int(r * b.ss * 0.34)))
    return np.asarray(tone, F) / 255.0, np.asarray(edge, F) / 255.0


def night_train(b):
    """A night train comes out of blue mist; its lamp throws a cone of light to the left."""
    vx, vy = 724.0, 103.0                                                                       # where its lines run together
    mist_c, deep = lin("4F7787"), lin("0A171E")
    b.col[:] = ramp([(0.0, lin("081218")), (0.42, lin("10242D")), (0.72, lin("2B4C59")), (1.0, lin("4A6F7D"))], np.clip(b.x / 600 + 0.10 * (b.y - 100) / 100, 0, 1))
    b.col *= (1.05 - 0.55 * smooth(96, 0, b.y))[..., None]
    haze = b.noise(3, 170, 0.6, 5, (2.4, 0.7))
    b.col *= (1 + 0.32 * haze * smooth(150, 520, b.x))[..., None]
    # what stands far behind, almost gone in the mist
    for x, k, seed in ((262, 1.0, 5), (296, 0.72, 6), (560, 1.3, 8)):
        b.put(b.soft(b.lines(palm((x, 132), (x + 7 * k, 132 - 50 * k), 4 * k, 25 * k, seed, 11, 2.6 * k, 0.2), 1.0), 0.8) * 0.30, lin("0C1C23"))
    b.put(b.shape(curve([(-10, 132, 1), (60, 127), (150, 130), (230, 125), (330, 131), (460, 126), (610, 129, 1), (610, 140, 1), (-10, 140, 1)], 8)) * 0.45, lin("0C1B22"))
    # the ground: ballast, wet
    ground = smooth(131, 134, b.y)
    floor = ramp([(0.0, lin("22404A")), (0.35, lin("14262D")), (1.0, lin("0A1418"))], (b.y - 131) / 69)
    stone, shine = gravel(b, 11, 131, 202, 98, 3.3, 7000)
    b.put(ground, floor * (1 + 1.35 * (stone - 0.45) * smooth(131, 150, b.y) * (0.35 + 0.65 * np.exp(-((b.x - 330) / 170) ** 2)))[..., None])

    def way(x0, y0, t):
        """The point `t` times as far from the vanishing point as (x0, y0)."""
        return vx + (x0 - vx) * t, vy + (y0 - vy) * t
    lamp = (398.0, 57.0)
    d = np.hypot(b.x - lamp[0], b.y - lamp[1])
    a = np.arctan2(b.y - lamp[1], lamp[0] - b.x) - 0.155
    cone = np.exp(-(np.abs(a) / 0.21) ** 2.6) * (b.x < lamp[0]) * np.exp(-d / 150) * smooth(0, 26, d)
    # the track runs towards us, to the left; its sleepers and rails catch the lamp
    lit_ground = np.exp(-(((b.x - 300) / 130) ** 2 + ((b.y - 166) / 26) ** 2))
    for i in range(26):
        t = 1.0 + 0.055 * i + 0.0022 * i * i
        q = [way(351, 160, t), way(441, 167, t), way(441, 167, t * 1.028), way(351, 160, t * 1.028)]
        b.put(b.soft(b.shape(q)) * 0.8, lin("1C2A2D") + lin("8A8266") * 0.35 * float(np.exp(-i / 9)))
    for x0, y0, w in ((364, 158.5, 3.0), (426, 163.5, 3.6)):
        p, q = way(x0, y0, 0.9), way(x0, y0, 2.4)
        rail = b.shape([p, q, (q[0] + w * 2.2, q[1] + w * 0.4), (p[0] + w, p[1])])
        b.put(b.soft(rail), lin("2A3A3E"))
        b.glow(b.soft(b.edge(rail, -0.5, -0.8), 0.3) * (0.30 + 1.0 * np.exp(-np.abs(b.x - 330) / 70)), lin("FFE2AE"), 1.0)
    b.glow(lit_ground * ground * (0.30 + 0.85 * stone + 1.1 * shine), lin("F2DDB8"), 0.15)

    # the train: a front turned a little to us, its side running back into the mist
    front = [(362, 47), (372, 40), (420, 34), (432, 40), (432, 160), (362, 153)]
    far = lambda x, y, s_: (vx + (x - vx) / (1 + s_), vy + (y - vy) / (1 + s_))                  # noqa: E731
    side = [far(432, 40, 0), far(432, 40, 3), far(432, 160, 3), far(432, 160, 0)]
    depth_ = np.clip((vx - 432) / np.clip(vx - b.x, 60, None) - 1, 0, 4)                         # how far back a point of the side is
    fog = 1 - np.exp(-depth_ * 0.95)
    m = b.shape(side)
    outline(b, np.maximum(m, b.shape(front)), 2.4)
    v = (b.y - vy) * (1 + depth_) + vy                                                          # its height on the car, 40 roof .. 160 rail
    body = ramp([(40, lin("1C2A30")), (47, lin("35505A")), (52, lin("3E5C66")), (69, lin("324B55")), (70, lin("C9BD9F")), (75, lin("B9AD90")), (76, lin("35505A")), (106, lin("2C434C")),
                 (107, lin("B23A24")), (119, lin("9A2F1E")), (120, lin("24373E")), (139, lin("1A282E")), (140, lin("0A1114")), (160, lin("070C0E"))], v)
    ribs = 0.5 + 0.5 * np.sin(np.log1p(depth_) * 160)
    body = body * (0.86 + 0.14 * ribs * smooth(119, 122, v))[..., None] * 0.62
    b.put(b.soft(m), body)
    step = 0.125
    glow_ = np.zeros((b.H, b.W), F)
    for i in range(19):
        s0 = 0.10 + i * step
        door = i % 7 == 3
        y0, y1 = (78, 138) if door else (78, 101)
        w = step * (0.46 if door else 0.70)
        q = [far(432, y0, s0), far(432, y0, s0 + w), far(432, y1, s0 + w), far(432, y1, s0)]
        k = b.shape(q)
        b.put(b.soft(b.shape([far(432, y0 - 2, s0 - 0.010), far(432, y0 - 2, s0 + w + 0.010), far(432, y1 + 2, s0 + w + 0.010), far(432, y1 + 2, s0 - 0.010)])), lin("0B1316"))
        warm = ramp([(78, lin("FFD890")), (88, lin("FFB84A")), (101, lin("D9791E")), (138, lin("7A3C12"))], v) * (0.80 + 0.25 * math.sin(i * 2.4))
        b.put(b.soft(k), warm * 1.05)
        glow_ = np.maximum(glow_, k)
        if not door:                                                                            # someone sits there
            if i % 3 != 1:
                hx, hy = far(432, 95, s0 + w * 0.55)
                r = 4.6 / (1 + s0)
                b.put(np.maximum(b.disc(hx, hy, r), b.disc(hx, hy + r * 2.4, r * 1.7, r * 1.6)) * k * 0.85, lin("3A1C0C"))
            for u in (0.33, 0.66):
                p, q = far(432, 78, s0 + w * u), far(432, 101, s0 + w * u)
                b.put(b.line([p, q], 0.9 / (1 + s0)) * 0.7, lin("241408"))
    b.put(b.soft(m) * np.clip(fog, 0, 1) * 0.72, lin("3E626F"))
    b.glow(b.blur(glow_, 3.5) * (1 - 0.6 * fog), lin("F0A21C"), 0.55)
    b.glow(b.blur(glow_, 11), lin("F0A21C"), 0.22)
    # the front
    m = b.shape(front)
    hh = np.clip(b.depth(m, 6), 0, 6) * 0.9
    base = ramp([(34, lin("52646A")), (66, lin("4A5C62")), (67, lin("D8CCAD")), (72, lin("CFC4AB")), (73, lin("B63A24")), (124, lin("8E2A1A")), (125, lin("20292B")), (160, lin("0E1416"))], b.y - 0.10 * (b.x - 397))
    c = b.lit(b.normals(hh, 1.0), base, key=(-0.6, -0.3, 0.75), key_c=(0.80, 0.95, 1.0), key_k=0.85, amb=(0.05, 0.065, 0.075), spec=0.12, gloss=12)
    b.put(b.soft(m), c)

    def on(x, y):
        """A point of the front (0..1 across, height), turned with it."""
        return 362 + 70 * x, y + (0.5 - x) * -4.0 * (1 if y > 100 else -1) * abs(y - 100) / 60
    for x0, x1 in ((0.09, 0.47), (0.53, 0.91)):
        pane = [on(x0, 73), on(x1, 73), on(x1, 98), on(x0, 98)]
        k = b.shape(pane)
        b.put(b.soft(b.blur(k, 0.9)), lin("0A0F11"))
        b.put(b.soft(k), ramp([(73, lin("5A8290")), (84, lin("203840")), (98, lin("0D1A1F"))], b.y))
        b.glow(b.shape([on(x0 + 0.05, 98), on(x0 + 0.19, 73), on(x0 + 0.27, 73), on(x0 + 0.13, 98)]) * k, lin("BFE0E6"), 0.10)
        b.put(b.soft(b.line([on((x0 + x1) / 2, 98), on(x0 + 0.08, 80)], 0.9)), lin("05080A"))
    for x, y, r in ((0.14, 112, 4.0), (0.86, 112, 4.2)):
        p = on(x, y)
        b.put(b.disc(*p, r + 1.6), lin("1A0D0A"))
        b.put(b.disc(*p, r), lin("FF6A4A") * 1.3)
        b.glow(b.blur(b.disc(*p, r), 3), VERMILION, 1.0)
    for x in (0.18, 0.82):
        p = on(x, 135)
        b.put(b.disc(p[0], p[1], 8.2), lin("05080A"))
        b.put(b.disc(p[0] - 0.6, p[1] - 0.5, 6.6), ramp([(0.0, lin("7D888A")), (1.0, lin("20282B"))], b.far(p[0] - 3, p[1] - 3) / 9))
    for i in range(7):
        b.put(b.soft(b.line([on(0.10 + i * 0.133, 146), on(0.06 + i * 0.145, 158)], 2.0)), lin("3C474A"))
    b.put(b.soft(b.line([on(0.05, 146), on(0.95, 146)], 2.6)), lin("4A5659"))
    # the lamp over its windows
    hood = b.shape(curve([(385, 60), (387, 50), (398, 46), (409, 50), (411, 60), (406, 67), (390, 67)], 6, True))
    outline(b, hood, 1.4)
    b.put(b.soft(hood), lin("1D272A"))
    bulb = b.disc(*lamp, 7.6)
    b.put(b.soft(bulb), lin("FFF6DC") * 2.4)
    thick = np.clip(0.80 + 0.42 * b.noise(21, 90, 0.6, 5, (2.0, 0.8)), 0.2, 1.8)
    far_c = smooth(20, 230, d)[..., None]
    b.glow(cone * thick, lin("FFE9C0") * (1 - far_c) + lin("9CC3D2") * far_c, 0.60)
    b.glow(np.exp(-(np.abs(a) / 0.40) ** 2) * (b.x < lamp[0] + 4) * np.exp(-d / 110) * thick, lin("BFD8DA"), 0.12)
    paint = b.soft(b.shape(front))
    clear = 1 - 0.80 * paint * smooth(9, 24, d)                                                  # the light hangs in the mist, not before the paint
    b.glow(b.blur(bulb, 5), lin("FFE0A0"), 1.9)
    b.glow(b.blur(bulb, 16) * clear, lin("FFDDA8"), 1.4)
    b.glow(np.exp(-d / 40) * clear, lin("CFE4E8"), 0.22)
    ray = np.exp(-np.abs(b.y - lamp[1]) / 0.7) * np.exp(-np.abs(b.x - lamp[0]) / 30) + np.exp(-np.abs(b.x - lamp[0]) / 0.6) * np.exp(-np.abs(b.y - lamp[1]) / 11)
    b.glow(ray, lin("FFF0D0"), 0.45)
    # mist that lies over the track and round its far end
    low = np.exp(-((b.y - 150 - 6 * b.noise(31, 120, 0.5, 3)) / 17) ** 2) * (0.6 + 0.6 * b.noise(32, 90, 0.6, 5, (2.6, 0.7)))
    b.put(np.clip(low, 0, 1) * smooth(170, 330, b.x) * 0.36 * (1 - 0.7 * paint), mist_c * 1.15)
    b.put(smooth(505, 610, b.x + 18 * haze) * 0.55, mist_c * 1.05)
    return b.picture(201, 0.22, sat=1.04)


def blood_moon(b):
    """The red moon behind the works: chimney, water tower, palms and a sawtooth roof, mirrored in flood water."""
    cx, cy, r = 446.0, 82.0, 66.0
    line = 164.0
    near = b.far(cx, cy)
    b.col[:] = ramp([(0.0, lin("7E2018")), (0.18, lin("641915")), (0.40, lin("3E1114")), (0.72, lin("1E0C12")), (1.0, lin("0C080C"))], near / 470)
    b.col *= (0.80 + 0.35 * smooth(0, line, b.y))[..., None]
    haze = b.noise(4, 190, 0.6, 6, (3.0, 0.55))
    b.col *= (1 + 0.30 * haze)[..., None]
    disc, face = moon(b, cx, cy, r, 9, lin("FF7E50"), lin("DC4224"), 0.45)
    b.glow(np.exp(-np.clip(near - r, 0, None) / 20) * (1 - disc), lin("F2562E"), 0.24)
    b.glow(np.exp(-np.clip(near - r, 0, None) / 80), lin("C2301C"), 0.10)
    b.put(disc, face * 1.04)
    band = b.noise(6, 150, 0.55, 5, (3.4, 0.30)) + 0.55 * np.exp(-((b.y - 118) / 16) ** 2) + 0.34 * np.exp(-((b.y - 58) / 7) ** 2) - 0.12
    cloud = smooth(0.24, 0.95, band) * smooth(250, 380, b.x)
    b.put(cloud * 0.74, ramp([(0.0, lin("5A1A17")), (1.0, lin("2A0D10"))], near / 170))
    b.glow(b.edge(b.blur(cloud, 1.2), 0, -1.6) * np.exp(-near / 90), lin("FF8A5A"), 0.7)
    dark = lin("0A0508")
    # the far bank, then the works
    far_ = np.maximum(b.shape(curve([(-10, line, 1), (-10, line - 5, 1), (40, line - 8), (110, line - 5), (170, line - 10), (236, line - 6), (330, line - 10), (610, line - 8, 1), (610, line, 1)], 8)),
                      b.shape(saw_roof(150, line, 62, 9, 5, 5), saw_roof(60, line, 34, 7, 3, 4)))
    far_ = np.maximum(far_, b.lines(palm((132, line), (136, line - 22), 2, 13, 3, 11, 1.5, 0.2) + palm((232, line), (228, line - 27), -2, 14, 4, 11, 1.6, 0.2), 1.0))
    b.put(b.soft(far_) * 0.86, lin("240D10"))
    tp, tl = water_tower(505, line, 1.02)
    works = [saw_roof(262, line, 122, 20, 5, 15), *chimney(404, line, 112, 15), *tp, [(538, line), (538, line - 26), (566, line - 38), (610, line - 26), (610, line)],
             [(384, line), (384, line - 30), (424, line - 30), (424, line)]]
    trees = palm((352, line), (334, line - 74), 9, 33, 5, 13, 4.0, 0.25) + palm((566, line), (577, line - 92), -8, 35, 11, 13, 4.2, 0.25) + palm((458, line), (463, line - 38), -3, 19, 12, 12, 2.4, 0.2)
    sil = np.maximum(b.shape(*works), b.lines(tl + trees, 1.0))
    b.put(b.soft(sil), dark)
    b.glow(b.soft(b.edge(sil, -0.9, -0.5), 0.3) * np.exp(-near / 95) * smooth(-10, 40, b.x - cx), lin("FF7A48"), 0.55)
    b.glow(b.soft(b.edge(sil, 0.9, -0.5), 0.3) * np.exp(-near / 95) * smooth(10, -40, b.x - cx), lin("FF7A48"), 0.55)
    # its smoke, torn off to the left
    rng = np.random.default_rng(18)
    many = []
    for i in range(26):
        t = i / 25
        many.append((404 - 150 * t ** 1.25 + rng.uniform(-3, 3), line - 114 - 30 * t ** 0.7 + rng.uniform(-4, 4) * t, 3.5 + 15 * t))
    h = b.blur(puffs(b, many, 14, 9, 40, 0.25, 4), 1.2)
    n = b.normals(h, 0.9)
    c = b.lit(n, lin("2C1013") * np.ones_like(b.col), key=(0.75, 0.45, 0.45), key_c=(1.0, 0.45, 0.30), key_k=2.6, amb=(0.5, 0.5, 0.5), wrap=0.1)
    b.put(np.clip(h / 7, 0, 1) * smooth(250, 380, b.x) * 0.80, c)
    # a lit window, a lamp on the tower
    for x, y, w, h in ((398, line - 21, 5, 6), (408, line - 21, 5, 6), (590, line - 15, 5, 5)):
        k = b.shape([(x, y), (x + w, y), (x + w, y + h), (x, y + h)])
        b.put(k, lin("FFC766") * 1.3)
        b.glow(b.blur(k, 4), MARIGOLD, 0.9)
    # the flood
    wet, t = mirrored(b, line, 0.40, 1.25, 21, 0.4)
    wave = b.noise(22, 26, 0.55, 4, (3.2, 0.16))
    water = wet * (0.66 + 0.20 * wave)[..., None] + lin("2A0E10") * 0.16
    b.put(smooth(line - 0.4, line + 0.4, b.y), water)
    b.glow(np.exp(-((b.x - cx - 5 * wave) / 34) ** 2) * smooth(line, line + 4, b.y) * smooth(0.10, 0.75, wave) * np.exp(-(b.y - line) / 40), lin("FF7A4A"), 0.55)
    b.glow(np.exp(-((b.y - line - 0.8) / 0.8) ** 2) * smooth(180, 420, b.x), lin("FF6A3E"), 0.16)
    return b.picture(202, 0.24)


def pylon(cx, ground, k):
    """A power line tower: (lines, the ends of its arms), k points to a hundredth of its height."""
    def at(x, y):
        return cx + x * k, ground - y * k
    many = []
    legs = ((0, 13), (30, 8.2), (58, 4.2), (100, 1.8))
    for s in (-1, 1):
        many.append(([at(s * w, y) for y, w in legs], 1.7 * k, 0.7))
    rungs = (0, 12, 23, 33, 42, 50, 58, 66, 74, 82, 90, 97)
    wide = [float(np.interp(y, [q[0] for q in legs], [q[1] for q in legs])) for y in rungs]
    for i in range(len(rungs) - 1):
        for s in (-1, 1):
            many.append(([at(s * wide[i], rungs[i]), at(-s * wide[i + 1], rungs[i + 1])], 0.62 * k, 1.0))
        many.append(([at(-wide[i + 1], rungs[i + 1]), at(wide[i + 1], rungs[i + 1])], 0.62 * k, 1.0))
    ends = []
    for y, w in ((64, 22), (78, 18), (91, 13)):
        for s in (-1, 1):
            many += [([at(0, y), at(s * w, y)], 0.95 * k, 0.8), ([at(s * 1.8, y + 6), at(s * w, y)], 0.75 * k, 0.8)]
            for q in (0.35, 0.65):
                many.append(([at(s * w * q, y), at(s * w * (q - 0.14), y + 6 * (1 - q))], 0.45 * k, 1.0))
            many.append(([at(s * w, y), at(s * w, y - 5)], 0.9 * k, 1.0))                          # the insulators
            ends.append(at(s * w, y - 5))
    return many, ends


def lightning(seed, p0, p1, rough=0.24, branches=5):
    """A bolt from p0 to p1 and its branches: [(line, width, taper)]."""
    rng = np.random.default_rng(seed)

    def jag(a, c, k, depth=6):
        pts = [np.array(a, float), np.array(c, float)]
        for _ in range(depth):
            out = [pts[0]]
            for u, v in zip(pts, pts[1:]):
                d = v - u
                out += [(u + v) / 2 + np.array([-d[1], d[0]]) * rng.normal(0, k), v]
            pts = out
        return [tuple(q) for q in pts]
    main_ = jag(p0, p1, rough)
    many = [(main_, 1.0, 0.75)]
    for i in range(branches):
        at = main_[int(len(main_) * (0.14 + 0.66 * (i + rng.uniform(0, 0.9)) / branches))]
        s = rng.choice((-1, 1))
        L = rng.uniform(0.18, 0.42) * math.hypot(p1[0] - p0[0], p1[1] - p0[1])
        a = math.radians(90 + s * rng.uniform(28, 62))
        many.append((jag(at, (at[0] + math.cos(a) * L, at[1] + math.sin(a) * L), rough * 1.1, 5), 0.42, 0.25))
    return many


def cumulus(b, rng, balls, seed, levels=2, per=7, k=0.46, warp=7.0):
    """Heaped cloud: on every ball [(x, y, r)] smaller ones, and on these smaller ones again, their edges torn a little by
    noise; how high it stands towards the eye."""
    last = [(x, y, 0.0, r) for x, y, r in balls]
    heap = list(last)
    for _ in range(levels):
        last = [(x + math.cos(a) * d * r, y + math.sin(a) * d * r * 0.92, z + 0.86 * r * math.sqrt(1 - d * d), r * k * rng.uniform(0.7, 1.3))
                for x, y, z, r in last for a, d in [(rng.uniform(0, 2 * math.pi), math.sqrt(rng.uniform(0.12, 0.98))) for _ in range(per)]]
        heap += last
    X = b.x + b.noise(seed, 46, 0.55, 4) * warp + b.noise(seed + 1, 9, 0.6, 3) * warp * 0.22
    Y = b.y + b.noise(seed + 2, 46, 0.55, 4) * warp + b.noise(seed + 3, 9, 0.6, 3) * warp * 0.22
    h = np.zeros((b.H, b.W), F)
    for x, y, z, r in heap:
        R = r + warp * 1.7
        x0, x1, y0, y1 = max(0, int((x - R) * b.ss)), min(b.W, int((x + R) * b.ss) + 1), max(0, int((y - R) * b.ss)), min(b.H, int((y + R) * b.ss) + 1)
        if x1 > x0 and y1 > y0:
            d = ((X[y0:y1, x0:x1] - x) ** 2 + (Y[y0:y1, x0:x1] - y) ** 2) / (r * r)
            np.maximum(h[y0:y1, x0:x1], np.where(d < 1, z + r * np.sqrt(np.clip(1 - d, 0, 1)), 0), out=h[y0:y1, x0:x1])
    return h


def thunderhead(b):
    """Slate storm clouds, power line towers and a palm in the wind, one bolt."""
    ground = 178.0
    b.col[:] = ramp([(0.0, lin("0D171C")), (0.45, lin("1C2D34")), (0.78, lin("3F5457")), (0.93, lin("8C7F66")), (1.0, lin("B08A57"))], b.y / ground)
    b.col *= (0.34 + 0.66 * smooth(120, 520, b.x))[..., None]
    b.glow(np.exp(-(((b.x - 520) / 150) ** 2 + ((b.y - 172) / 20) ** 2)), lin("F0A24A"), 0.34)                     # the low sun behind it all
    hit = (424.0, 172.0)
    root = (446.0, 66.0)
    # rain that hangs under the clouds
    veil = b.noise(5, 60, 0.6, 4, (0.7, 7.0)) * 0.5 + 0.5
    b.put(np.clip(veil, 0, 1) * smooth(60, 120, b.y) * smooth(ground, 130, b.y) * (0.25 + 0.5 * np.exp(-((b.x - 330) / 110) ** 2)), lin("24373D"), 0.8)
    # the clouds: three heaps, the far one the lightest; large forms, on them smaller heads, all lit where the bolt starts
    rng = np.random.default_rng(7)
    flash_ = np.hypot((b.x - root[0]) / 1.5, b.y - root[1] + 6)
    for layer, (top, foot, dark, light) in enumerate(((-26, 78, "4D6066", 0.95), (-28, 62, "35474E", 1.0), (-30, 34, "212E34", 0.95))):
        many = []
        for _ in range(34):
            x = rng.uniform(140 - 30 * layer, 640)
            many.append((x, rng.uniform(top, foot - 26 * abs(x - 440) / 300), rng.uniform(15, 34) * (0.72 + 0.38 * smooth(200, 460, x))))
        many += [(x, rng.uniform(-26, 4), rng.uniform(14, 26)) for x in range(-20, 200, 24)]
        h = cumulus(b, rng, many, 40 + layer * 5)
        wide = b.blur(h, 5.0)
        n = b.normals(b.soft(h, 1.3) * 0.45 + wide * 1.05, 0.62)
        c = b.lit(n, lin(dark) * np.ones_like(b.col), key=(-0.42, -0.80, 0.42), key_c=(0.88, 1.0, 1.05), key_k=1.5 * light, amb=(0.14, 0.17, 0.19), wrap=0.22)
        c = c + np.clip(n[..., 1], 0, 1)[..., None] * lin("C98A50") * (0.24 * smooth(10, 80, b.y) * np.exp(-((b.x - 520) / 150) ** 2))[..., None]   # warm from below
        inside = np.exp(-flash_ / 32) * 1.15 + np.exp(-flash_ / 88) * 0.36
        way_ = np.clip(0.60 - 0.5 * n[..., 2] + 0.62 * np.clip(-(n[..., 0] * (b.x - root[0]) + n[..., 1] * (b.y - root[1] + 4)) / (flash_ + 12), -1, 1), 0.04, 1.3)
        c = c + (inside * way_)[..., None] * lin("BFEDE8")
        c *= (1 - 0.50 * smooth(1.0, -8.0, h - wide))[..., None]                                    # the valleys between the heads
        c *= (0.42 + 0.58 * smooth(90, 380, b.x))[..., None]
        b.put(b.soft(np.clip(h / 8.0, 0, 1), 0.7) ** 1.2, c)
    # the bolt; it comes out of the cloud, its beginning is only a light in there
    arcs = lightning(17, root, hit, 0.17, 6)
    m = b.lines(arcs, 2.7) * smooth(root[1] - 2, root[1] + 20, b.y)
    b.glow(b.blur(m, 16), lin("2FB5AB"), 1.3)
    b.glow(b.blur(m, 5), lin("7FE0D6"), 1.5)
    b.put(b.soft(m, 0.25), lin("F4FFFB") * 2.0)
    b.glow(np.exp(-(((b.x - hit[0]) / 74) ** 2 + ((b.y - hit[1]) / 13) ** 2)), lin("9FE8DF"), 0.60)
    # fields and trees on the ground line
    rng = np.random.default_rng(3)
    bush = [(x, ground + 2 + rng.uniform(-1, 3), rng.uniform(4, 9.5) * (0.6 + 0.6 * smooth(180, 480, x))) for x in np.arange(-8, 612, 5.5)]
    land = np.maximum(b.shape([(-5, ground), (605, ground), (605, 205), (-5, 205)]), smooth(0, 1.2, puffs(b, bush, 60, 3.0, 12, 0.5, 4)))
    dark = lin("060B0D")
    towers = []
    ends = []
    for x, g, k in ((618, 200, 2.15), (520, ground + 9, 1.42), (352, ground + 3, 0.86), (272, ground + 1, 0.55), (226, ground, 0.36), (198, ground, 0.24)):
        many, e = pylon(x, g, k)
        towers += many if x < 600 else []
        ends.append((e, k))
    wires = []
    for (e0, k0), (e1, k1) in zip(ends, ends[1:]):
        for i in range(6):
            (x0, y0), (x1, y1) = e0[i], e1[i]
            sag = abs(x1 - x0) * 0.085
            wires.append(([(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t + 4 * sag * t * (1 - t)) for t in np.linspace(0, 1, 15)], 0.34 * (k0 + k1) / 2 + 0.22, 1.0))
    sil = np.maximum(land, b.lines(towers + palm((566, ground + 3), (580, ground - 74), -10, 38, 6, 14, 5.0, -0.85) + palm((392, ground), (389, ground - 24), 2, 13, 8, 12, 1.9, -0.7), 1.0))
    b.put(b.soft(b.lines(wires, 1.0), 0.3) * 0.9, dark)
    b.put(b.soft(sil), dark)
    b.glow(b.soft(b.edge(sil, -0.7, -0.5), 0.3) * smooth(440, 520, b.x) * np.exp(-b.far(*hit) / 150), lin("BFF0E8"), 0.55)
    b.glow(b.soft(b.edge(sil, 0.7, -0.5), 0.3) * smooth(424, 340, b.x) * np.exp(-b.far(*hit) / 90), lin("BFF0E8"), 0.55)
    # rain in front of all of it
    b.glow(b.soft(rain(b, 71, 420, 0.34, (7, 20), 0.5), 0.25) * smooth(140, 420, b.x), lin("BFD6D6"), 0.12)
    return b.picture(203, 0.24)


def champion(b):
    """A golden cup in a wreath of leaves on teal rays."""
    cx, cy = 472.0, 98.0
    a = np.arctan2(b.y - cy - 6, b.x - cx)
    d = b.far(cx, cy + 6)
    b.col[:] = ramp([(0.0, lin("2FC4B4")), (0.16, lin("129A90")), (0.42, lin("0B5F5E")), (0.72, lin("0B3338")), (1.0, lin("08191E"))], d / 480)
    beam = smooth(-0.30, 0.30, np.sin(a * 13 + 0.5)) * 0.7 + smooth(-0.5, 0.5, np.sin(a * 29 + 1.3)) * 0.3
    b.col *= (1 + (beam - 0.5) * 0.62 * smooth(10, 90, d) * smooth(560, 190, d))[..., None]
    b.glow(np.exp(-(d / 66) ** 2), lin("CFF5E4"), 0.34)
    # confetti, only round the cup
    rng = np.random.default_rng(12)
    for _ in range(58):
        x, y = cx + rng.normal(0, 92), rng.uniform(4, 196)
        if x > 594 or x < 262 or math.hypot(x - cx, y - cy) < 74:
            continue
        w, h, t = rng.uniform(1.8, 3.6), rng.uniform(1.4, 6.0), rng.uniform(0, 3.14)
        q = [(x + math.cos(t) * u * w - math.sin(t) * v * h, y + math.sin(t) * u * w + math.cos(t) * v * h) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        with b.part(x - 9, y - 9, x + 9, y + 9) as c_:
            c_.put(c_.soft(c_.shape(q)) * 0.92, (MARIGOLD * 1.1, VERMILION, CREAM, lin("4FE0CE"))[int(rng.choice(4, p=(0.42, 0.18, 0.22, 0.18)))] * rng.uniform(0.7, 1.1))

    def gold(n, k=1.0):
        """Polished gold: what it mirrors changes with the way the surface looks."""
        u = n[..., 0] * 0.80 + n[..., 1] * 0.42
        c = ramp([(-1.0, lin("7A3E0C")), (-0.80, lin("C9781A")), (-0.62, lin("FFC24A")), (-0.46, lin("FFF0C0") * 1.25), (-0.32, lin("FFC24A")), (-0.08, lin("E8961C")), (0.14, lin("9A5410")),
                  (0.30, lin("6E340A")), (0.46, lin("C9781A")), (0.64, lin("FFBE48")), (0.78, lin("B4640F")), (0.92, lin("5FA89A")), (1.0, lin("2E8A80"))], u)
        return c * k
    # the wreath: two branches from the foot up, leaf over leaf, each folded along its rib. The ground is dimmer behind it and its
    # dark line is wide: gold, line and ground in one block of 4 x 4 points is more than the phone's packing keeps (UiArtTests)
    b.dim(np.exp(-((b.far(cx, cy + 5) - 76) / 15) ** 2), 0.30)
    R = 74.0
    leaves = []
    for s in (-1, 1):
        for i in range(15):
            t = i / 14
            ang = math.radians(90 + s * (16 + 132 * t))
            x, y = cx + R * math.cos(ang), cy + 5 + R * 0.98 * math.sin(ang)
            along = ang + s * math.pi / 2
            size = 21 - 6.5 * t
            for side in (-1, 1):
                if i == 14 and side == -s:
                    continue
                leaves.append((x, y, along + side * math.radians(34 - 8 * t), size, s))
    stem = [(curve([(cx + R * math.cos(math.radians(90 + s * (6 + 142 * t))), cy + 5 + R * 0.98 * math.sin(math.radians(90 + s * (6 + 142 * t)))) for t in np.linspace(0, 1, 12)], 4), 1.0, 0.4) for s in (-1, 1)]
    st = b.lines(stem, 3.0)
    outline(b, st, 1.6, lin("123A34"))
    b.put(b.soft(st), lin("A8661A"))
    for x, y, t, L, s in leaves:
        ux, uy = math.cos(t), math.sin(t)
        w = L * 0.27
        pt = lambda u, v: (x + ux * u * L - uy * v * w, y + uy * u * L + ux * v * w)              # noqa: E731
        up, down = [pt(u, math.sin(math.pi * u ** 0.8) ** 0.9) for u in np.linspace(0, 1, 13)], [pt(u, -math.sin(math.pi * u ** 0.8) ** 0.9) for u in np.linspace(0, 1, 13)]
        xs, ys_ = [q[0] for q in up + down], [q[1] for q in up + down]
        with b.part(min(xs) - 5, min(ys_) - 5, max(xs) + 5, max(ys_) + 5) as c_:
            outline(c_, c_.shape(up + down[::-1]), 2.7, lin("0C2E2C"))
            for half, sg in ((up, 1), (down, -1)):
                nx, ny = -uy * sg, ux * sg
                face = 0.55 + 0.75 * max(0.0, -(nx * 0.55 + ny * 0.80)) + 0.12 * max(0.0, nx)
                c = ramp([(0.0, lin("B5661A")), (0.5, lin("F0A21C")), (1.0, lin("FFD678"))], np.clip(((c_.x - x) * ux + (c_.y - y) * uy) / L, 0, 1)) * face
                c_.put(c_.soft(c_.shape(half)), c)
            c_.put(c_.soft(c_.line([pt(0.04, 0), pt(0.92, 0)], 0.7)) * 0.65, lin("8A4A10"))
    # the cup: a turned body, two handles, a dark foot
    prof = [(44, 33), (48, 34.5), (51, 33), (54, 31.5), (66, 31), (80, 28.5), (92, 23), (101, 15), (107, 8.5), (111, 5), (117, 4.4), (120, 8.5), (124, 9.5), (128, 5.5), (132, 5.6), (136, 11), (140, 18), (143, 20)]
    ys = [p[0] for p in prof]
    wd = np.interp(b.y, ys, [p[1] for p in prof])
    wd = b.blur(wd, 0.0, 1.0)
    inside = b.shape([(cx - w, y) for y, w in prof] + [(cx + w, y) for y, w in prof[::-1]])
    handles = np.zeros((b.H, b.W), F)
    for s in (-1, 1):
        p = curve([(cx + s * 31, 55), (cx + s * 45, 50), (cx + s * 53, 60), (cx + s * 49, 76), (cx + s * 36, 88), (cx + s * 25, 91)], 10)
        handles = np.maximum(handles, b.line(p, 5.4))
    foot = b.shape([(cx - 21, 143), (cx + 21, 143), (cx + 25, 160), (cx - 25, 160)])
    b.dim(b.blur(np.maximum(np.maximum(inside, handles), foot), 7), 0.42)
    outline(b, np.maximum(np.maximum(inside, handles), foot), 3.4, lin("0A2624"))
    n = b.normals(round_(b, handles, 2.7, 1.0), 1.1)
    b.put(b.soft(handles), gold(n))
    nx = np.clip((b.x - cx) / np.clip(wd, 1, None), -1, 1)
    slope_ = np.gradient(wd * b.ss, axis=0)
    ny = np.clip(-slope_ * 0.55, -0.75, 0.75)
    n = np.stack([nx, ny, np.sqrt(np.clip(1 - nx * nx, 0.04, 1))], -1)
    n /= np.sqrt((n * n).sum(-1, keepdims=True))
    c = gold(n)
    c *= (1 - 0.35 * np.exp(-((b.y - 54.5) / 1.3) ** 2) - 0.30 * np.exp(-((b.y - 84) / 0.9) ** 2) - 0.30 * np.exp(-((b.y - 87.4) / 0.9) ** 2))[..., None]
    b.put(b.soft(inside), c)
    mouth = b.disc(cx, 46.0, 31.5, 4.4)
    b.put(b.soft(mouth), ramp([(-1.0, lin("5A2C08")), (0.2, lin("9A5410")), (1.0, lin("FFC24A"))], (b.x - cx) / 31.5))
    b.glow(b.soft(np.clip(b.disc(cx, 45.4, 34, 6.0) - b.disc(cx, 46.6, 32.4, 5.0), 0, 1)) * (b.y < 50), lin("FFE7A8"), 0.55)
    c = b.lit(b.normals(np.clip(b.depth(foot, 3), 0, 3) * 1.2), lin("2C1A14") * np.ones_like(b.col), key_k=1.5, amb=(0.10, 0.10, 0.10), spec=0.5, gloss=14)
    b.put(b.soft(foot), c)
    plate = b.shape([(cx - 12, 147), (cx + 12, 147), (cx + 13, 156), (cx - 13, 156)])
    b.put(b.soft(plate), ramp([(-1.0, lin("C9781A")), (-0.3, lin("FFE09A")), (0.2, lin("E8961C")), (1.0, lin("9A5410"))], (b.x - cx) / 13))
    # the light on it
    for x, y, r in ((cx - 20, 60, 13), (cx + 41, 56, 7)):
        star = np.exp(-np.abs(b.y - y) / 0.6) * np.exp(-np.abs(b.x - x) / (r * 0.42)) + np.exp(-np.abs(b.x - x) / 0.6) * np.exp(-np.abs(b.y - y) / (r * 0.42))
        b.glow(star, lin("FFF6DC"), 0.95)
        b.glow(np.exp(-(b.far(x, y) / (r * 0.4)) ** 2), lin("FFE9B0"), 0.55)
    # the ribbon that ties the branches
    for pts in ([(cx - 3, 172), (cx - 22, 166), (cx - 26, 176), (cx - 8, 180)], [(cx + 3, 172), (cx + 22, 166), (cx + 26, 176), (cx + 8, 180)],
                [(cx - 4, 176), (cx - 16, 192), (cx - 8, 193), (cx + 1, 178)], [(cx + 4, 176), (cx + 16, 192), (cx + 8, 193), (cx - 1, 178)], [(cx - 6, 170), (cx + 6, 170), (cx + 6, 181), (cx - 6, 181)]):
        with b.part(cx - 36, 160, cx + 36, 200) as c_:
            k = c_.shape(pts)
            outline(c_, k, 1.4, lin("0A2624"))
            c_.put(c_.soft(k), c_.lit(c_.normals(round_(c_, k, 4, 0.8)), VERMILION * np.ones_like(c_.col), key_k=1.1, amb=(0.20, 0.20, 0.22), spec=0.15, gloss=10))
    return b.picture(204, 0.16, 0.35)


# ================================================================ the badge of an elimination
def cut_round(cx, cy, r, cut):
    """A round plate with its upper left corner cut straight, `cut` of its radius from the middle."""
    pts = []
    for i in range(240):
        t = 2 * math.pi * i / 240
        x, y = math.cos(t) * r, math.sin(t) * r
        over = -(x + y) / math.sqrt(2) - cut * r
        if over > 0:                                                                            # beyond the cut: down onto it
            x, y = x + over / math.sqrt(2), y + over / math.sqrt(2)
        pts.append((cx + x, cy + y))
    return pts


def flash(cx, cy, reach, dent, first, k=1.0):
    """A muzzle flash's outline: six spikes that reach differently far, `dent` between two of them; `first`: where the first
    one looks (degrees, 0 right, 90 down); all of it `k` times as big."""
    at = lambda r, a: (cx + r * k * math.cos(math.radians(a)), cy + r * k * math.sin(math.radians(a)))  # noqa: E731
    return [q for i, r in enumerate(reach) for q in (at(r, first + 60 * i), at(dent, first + 60 * i + 30))]


def badge(b):
    """A round dark plate with one cut corner, on it a flash of six spikes: vermilion at their ends, white hot in the middle, a
    bite out of the flank of one of them. All six can be counted: with one less it is a red star. See-through round it."""
    cx, cy = 192.0, 192.0
    plate, rim, well = (b.shape(cut_round(cx, cy, r, c)) for r, c in ((186, 0.80), (176, 0.795), (158, 0.785)))
    b.col[:] = lin("060C0F")
    h = b.soft(np.clip(np.minimum(b.depth(rim, 12), b.depth(1 - well, 12)), 0, 9), 0.9)
    c = b.lit(b.normals(h, 0.8), lin("C9BFA6") * np.ones_like(b.col), key=(-0.55, -0.62, 0.56), key_c=(1.0, 0.98, 0.92), key_k=1.05, amb=(0.12, 0.14, 0.15), spec=0.10, gloss=12)
    b.put(b.soft(np.clip(rim - well, 0, 1), 0.5), c)
    b.put(b.soft(well, 0.5), ramp([(0.0, lin("1C4650")), (0.55, lin("0F2A32")), (1.0, lin("081519"))], np.hypot(b.x - 150, b.y - 140) / 220))
    b.dim(b.edge(well, -5, -6) * 0.55)
    how = cx, cy, (150, 124, 144, 118, 148, 126), 56.0, -80
    star = flash(*how)
    # the bite: three teeth marks in the right flank of the spike at the top, the middle one the deepest
    (tx, ty), (dx, dy) = star[0], star[1]
    n = math.hypot(dx - tx, dy - ty)
    along, out = ((dx - tx) / n, (dy - ty) / n), ((ty - dy) / n * -1, (dx - tx) / n * -1)
    mx, my, bite = tx + (dx - tx) * 0.60, ty + (dy - ty) * 0.60, np.zeros((b.H, b.W), F)
    for k in (-1, 0, 1):
        deep = 6.0 - 3.5 * abs(k)
        bite = np.maximum(bite, (b.far(mx + along[0] * k * 14.7 - out[0] * deep, my + along[1] * k * 14.7 - out[1] * deep) < 14).astype(F))
    left = b.shape(star) * (1 - bite)
    b.glow(b.blur(left, 14) * well, VERMILION, 0.45)
    outline(b, left, 6.0, lin("05090B"))
    b.put(b.soft(left, 0.4), ramp([(0.0, lin("FFB347")), (0.32, lin("FF7A38")), (0.58, lin("F04E2D")), (1.0, lin("CC341C"))], b.far(cx, cy) / 150))
    b.glow(b.soft(b.edge(left, -1.8, -2.2), 0.4), lin("FFC9A8"), 0.45)
    b.dim(b.soft(b.edge(left, 1.8, 2.4), 0.4) * 0.35)
    heart = b.shape(flash(*how, 0.42)) * (1 - bite)
    b.glow(b.blur(heart, 9) * left, lin("FFB347"), 0.8)
    b.put(b.soft(heart, 0.8), lin("FFF3DC") * 1.05)
    # what was bitten off: three crumbs that fly away
    for far, u, size in ((30, -0.5, 10), (44, 0.30, 8), (52, -0.15, 6)):
        a = math.atan2(out[1], out[0]) + u
        x, y = mx + math.cos(a) * far, my + math.sin(a) * far
        k = b.shape([(x + math.cos(a + v) * size, y + math.sin(a + v) * size) for v in (0.2, 2.2, 4.4)])
        outline(b, k, 4.0, lin("05090B"))
        b.put(b.soft(k, 0.4), lin("F2553A"))
    return cutout(b, b.soft(plate, 0.4))


def cutout(b, alpha):
    """The board as a see-through picture: the colours are kept clean up to the edge."""
    c = np.clip(b.col, 0, None)
    c = np.where(c > 0.80, 0.80 + 0.20 * (1 - np.exp(-(c - 0.80) / 0.20)), c)
    cells = lambda q: q.reshape(b.h, b.ss, b.w, b.ss, -1).mean(axis=(1, 3))                        # noqa: E731
    al = cells(alpha[..., None])
    c = cells(c * alpha[..., None]) / np.maximum(al, 1e-4)
    out = np.concatenate([srgb(c) * (al > 1e-3), np.clip(al, 0, 1)], -1)
    return Image.fromarray((out * 255 + 0.5).astype(np.uint8), "RGBA")


# ================================================================ light that is a mask: the shader gives it its colour
def wave_of_light(b):
    """A wave of light that rises behind his left shoulder, curls over away from him and breaks into spray; it fades out to
    the bottom. Grey: how bright. His head stands left of it (his face before 0..0.26 across, 0.19..0.59 down)."""
    rng = np.random.default_rng(77)
    light = np.zeros((b.H, b.W), F)
    dots, tails = np.zeros((b.H, b.W), F), []

    def spot(x, y, r, k):
        if 14 < x < 498 and 12 < y < 500:
            with b.part(x - r - 3, y - r - 3, x + r + 3, y + r + 3) as c:
                Y, X = slice(c.oy, c.oy + c.H), slice(c.ox, c.ox + c.W)
                dots[Y, X] = np.maximum(dots[Y, X], c.disc(x, y, r) * k)

    def curl(back, face, count, k, crest):
        """One breaking wave between its back and its face (both from the foot to the lip): threads of water along it, a
        bright rim over the crest, foam and spray off it. `crest`: where along the back it begins to break."""
        nonlocal light
        n = len(back)

        def at(t, s_):
            q = min(max(t, 0.0), 1.0) * (n - 1)
            i = min(int(q), n - 2)
            u = q - i
            return tuple((back[i][j] * (1 - s_) + face[i][j] * s_) * (1 - u) + (back[i + 1][j] * (1 - s_) + face[i + 1][j] * s_) * u for j in (0, 1))

        def threads(many, long_, width, near):
            out = []
            for _ in range(many):
                t0 = rng.uniform(0.0, 0.90)
                t1 = min(1.0, t0 + rng.uniform(*long_))
                s0 = rng.uniform(0, 1) ** near
                s1, ph, f = float(np.clip(s0 + rng.uniform(-0.12, 0.12), 0, 1)), rng.uniform(0, 6.28), rng.uniform(5, 11)
                pts = []
                for u in np.linspace(0, 1, max(8, int((t1 - t0) * 60))):
                    t = t0 + (t1 - t0) * u
                    pts.append(at(t, s0 + (s1 - s0) * u + 0.035 * math.sin(ph + f * t) * (1 - 0.6 * t)))
                out.append((pts, rng.uniform(0.5, 1.3), 0.25))
            return b.lines(out, width)
        body = b.shape(back + face[::-1])
        soft = b.blur(body, 8)
        inner = b.depth(body, 60)
        light += k * (0.20 * soft + 0.20 * np.exp(-inner / 15) * soft)                              # thin water, brighter at its rims
        faint, mid, hot = threads(count, (0.12, 0.45), 4.0, 1.0), threads(count * 6 // 10, (0.12, 0.40), 3.0, 1.5), threads(count // 4, (0.14, 0.42), 2.8, 1.8)
        light += k * (0.17 * b.soft(faint, 0.8) + 0.26 * b.soft(mid, 0.7) + 0.42 * b.soft(hot, 0.6) + 0.34 * b.blur(hot, 7) + 0.18 * b.blur(mid, 6))
        m0 = int(n * crest)
        rim, under = b.line(back[m0:], 5.0), b.line(face[int(n * (crest + 0.12)):], 3.0, 0.8)
        glow_in = smooth(0, 1, b.blur(b.line(back[int(n * (crest + 0.08)):], 26), 9))
        light += k * (0.74 * b.soft(rim, 0.8) + 0.42 * b.soft(under, 0.8) + 0.62 * b.blur(rim, 8) + 0.55 * b.blur(rim, 22) + 0.20 * glow_in)
        size = math.hypot(back[-1][0] - back[m0][0], back[-1][1] - back[m0][1]) / 260 + 0.45
        for i_, many in ((0, int(330 * size)), (1, int(150 * size))):                                # foam along the rim, then what flies
            for _ in range(many):
                i = int(rng.triangular(n * (crest + 0.04), n * 0.80, n - 1))
                x, y = back[i]
                (x0, y0), (x1, y1) = back[max(i - 1, 0)], back[min(i + 1, n - 1)]
                ln = math.hypot(x1 - x0, y1 - y0) or 1.0
                nx, ny = (y1 - y0) / ln, -(x1 - x0) / ln                                              # away from the wave
                if i_ == 0:
                    out = abs(rng.normal(0, 1)) * (8 + 13 * i / n) * size - 6
                    spot(x + nx * out + rng.normal(0, 2), y + ny * out + rng.normal(0, 2), rng.uniform(1.0, 5.0) * math.exp(-max(out, 0) / 32), k * rng.uniform(0.35, 0.95))
                else:
                    a = math.atan2(ny, nx) + rng.normal(0.15, 0.5)
                    v, t = rng.uniform(20, 92) * size, rng.uniform(0.35, 1.0)
                    x2, y2 = x + math.cos(a) * v * t, y + math.sin(a) * v * t + 40 * t * t * size
                    spot(x2, y2, rng.uniform(0.9, 3.4) * (1.2 - 0.6 * v / (92 * size)), k * rng.uniform(0.4, 1.0))
                    if rng.uniform() < 0.35:
                        tails.append(([(x2, y2), (x2 - math.cos(a) * v * 0.2, y2 - math.sin(a) * v * 0.2 - 10 * t * size)], rng.uniform(0.4, 0.8), 0.1))
    def slim(pts, n):                                                          # so narrow that the spray at the right flies out before the edge
        return [(84 + (x - 84) * 0.925, y) for x, y in curve(pts, n)]
    curl(slim([(84, 520), (108, 452), (134, 386), (162, 318), (196, 238), (244, 154), (312, 92), (390, 66), (452, 86), (486, 142), (484, 204), (454, 250), (414, 262)], 16),
         slim([(392, 520), (372, 464), (346, 408), (322, 352), (312, 294), (320, 240), (346, 200), (384, 184), (418, 194), (434, 214), (434, 234), (424, 250), (408, 256)], 16), 130, 1.0, 0.40)
    curl(slim([(300, 530), (318, 474), (340, 424), (372, 378), (412, 348), (452, 350), (474, 378), (468, 408), (444, 420)], 14),
         slim([(420, 530), (410, 486), (402, 446), (406, 414), (420, 394), (438, 390), (450, 400), (450, 412), (440, 416)], 14), 46, 0.72, 0.34)
    light += 0.68 * dots + 0.42 * b.blur(dots, 5) + 0.24 * b.soft(b.lines(tails, 2.4), 0.6)
    # it fades to the bottom and before the edges, and leaves his face dark
    fade = smooth(502, 270, b.y) ** 1.1
    edge = smooth(4, 26, b.x) * smooth(508, 486, b.x) * smooth(4, 24, b.y) * smooth(508, 470, b.y)
    head = 1 - 0.9 * smooth(152, 120, b.x) * smooth(80, 110, b.y) * smooth(330, 300, b.y)
    g = 1 - np.exp(-1.35 * np.clip(light, 0, None))
    g = (g * fade * edge * head).reshape(b.h, b.ss, b.w, b.ss).mean(axis=(1, 3))
    return Image.fromarray((np.clip(g, 0, 1) * 255 + 0.5).astype(np.uint8))


# ================================================================ the table: file -> what draws it, its size, how fine
AVATARS, BANNERS = ("UI", "avatars"), ("UI", "banners")
PICTURES = {
    "night_mask": (night_shift, AVATARS, 256, 256, 4),
    "howler": (moonrise, AVATARS, 256, 256, 4),
    "frostbite": (downpour, AVATARS, 256, 256, 4),
    "neon_fang": (neon_sign, AVATARS, 256, 256, 4),
    "feral": (hot_work, AVATARS, 256, 256, 4),
    "claw_mark": (three_hits, AVATARS, 256, 256, 4),
    "visor": (visor, AVATARS, 256, 256, 4),
    "toxic": (toxic, AVATARS, 256, 256, 4),
    "banner_7": (night_train, BANNERS, 600, 200, 3),
    "banner_8": (blood_moon, BANNERS, 600, 200, 3),
    "banner_9": (thunderhead, BANNERS, 600, 200, 3),
    "banner_12": (champion, BANNERS, 600, 200, 3),
    "aura_wolf": (wave_of_light, ("Aura",), 512, 512, 2),
    "badge_elim": (badge, ("Hud",), 384, 384, 3),
}


def place(name, out=None):
    """The file of a picture: under Resources/Art, or in the folder `out`."""
    folder = PICTURES[name][1]
    return os.path.join(out, name + ".png") if out else os.path.join(ART, *folder, name + ".png")


def draw(name, ss=None):
    """The picture, painted now (`ss`: how many cells across a point, fewer for a quick look)."""
    fn, _, w, h, fine = PICTURES[name]
    return fn(Board(w, h, ss or fine))


def apart(img, path):
    """How far the file's pixels are from the picture, in steps of 255 (None: no such file, or another size or kind)."""
    if not os.path.exists(path):
        return None
    with Image.open(path) as old:
        if old.mode != img.mode or old.size != img.size:
            return None
        return float(np.abs(np.asarray(old, float) - np.asarray(img, float)).mean())


def main(args):
    check = "--check" in args
    out = None
    if "--out" in args:
        i = args.index("--out")
        out = args[i + 1]
        args = args[:i] + args[i + 2:]
    names = [a for a in args if a != "--check"] or list(PICTURES)
    for name in names:
        if name not in PICTURES:
            sys.exit("no picture %r: %s" % (name, ", ".join(PICTURES)))
    other = 0
    for name in names:
        img, path = draw(name), place(name, out)
        d = apart(img, path)
        if d == 0:
            print("same ", name)
        elif check:                                    # another numpy or Pillow may round a pixel the other way
            fine = d is not None and d < 0.5
            other += not fine
            print("same " if fine else "OTHER", name, "" if d is None else "(%.2f of 255 apart)" % d)
        else:
            os.makedirs(os.path.dirname(path), exist_ok=True)
            img.save(path, optimize=True)
            print("wrote", name, "%.0f KB" % (os.path.getsize(path) / 1024))
    return 1 if other else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
