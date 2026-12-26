#!/usr/bin/env python3
"""The glow pictures of our own outfits (Resources/Art/character/meshy/<body>_glow.png): 512 x 512 on the body's own texture
layout, grey, white where the light in the clothes is (Core.Rules Looks, LookGlow gives it its colour and how strong it is).
Made from nothing but the body's own files: its colour picture says where the cream hem, the stripes or the wet cloth are,
its mesh says where on the body a point of the picture lies, so that a face, hair and hands never get any light.
The same every time: --check says whether the game's file is what this script makes from the body as it is now.

  python3 Tools/art/look_glow.py cheel                 make the picture of one body (its name in Looks.cs, LookInfo.Body)
  python3 Tools/art/look_glow.py cheel --out <file>    make it there instead (to look at)
  python3 Tools/art/look_glow.py --check               all of them: as made? (exit 1: one is not)"""
import argparse
import json
import os
import struct
import sys

import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
BODIES = os.path.normpath(os.path.join(HERE, "..", "..", "Assets", "WolfArena", "Resources", "Art", "character", "meshy"))
SIZE, WORK = 512, 1024              # the picture, and how fine it is worked out


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def read(body):
    """The mesh's points (m, y up, feet at 0, he looks along +z, arms out), normals, places on the picture and triangles."""
    raw = open(os.path.join(BODIES, body + ".glb"), "rb").read()
    n = struct.unpack("<I", raw[12:16])[0]
    j, data = json.loads(raw[20:20 + n]), raw[28 + n:]
    mesh = j["meshes"][0]["primitives"][0]

    def take(i):
        a = j["accessors"][i]
        v = j["bufferViews"][a["bufferView"]]
        kind = {5123: np.uint16, 5125: np.uint32, 5126: np.float32}[a["componentType"]]
        wide = {"SCALAR": 1, "VEC2": 2, "VEC3": 3}[a["type"]]
        return np.frombuffer(data, kind, a["count"] * wide, v.get("byteOffset", 0) + a.get("byteOffset", 0)).reshape(-1, wide)

    at = mesh["attributes"]
    return take(at["POSITION"]).astype(float), take(at["NORMAL"]).astype(float), take(at["TEXCOORD_0"]).astype(float), \
        take(mesh["indices"]).reshape(-1, 3).astype(int)


class Body:
    """A body's picture and, for each point of it, where on the body it lies (NaN: nowhere)."""

    def __init__(self, name):
        self.name = name
        im = Image.open(os.path.join(BODIES, name + "_albedo.jpg")).convert("RGB").resize((WORK, WORK), Image.LANCZOS)
        self.rgb = np.asarray(im, float) / 255.0
        self.high, self.low = self.rgb.max(-1), self.rgb.min(-1)
        self.sat = (self.high - self.low) / np.maximum(self.high, 1e-3)
        pos, normal, uv, tri = read(name)
        self.pos, self.tri = pos, tri
        self.at = np.full((WORK, WORK, 3), np.nan)
        self.way = np.zeros((WORK, WORK, 3))
        px = uv * WORK - 0.5
        for t in tri:
            p = px[t]
            x0, y0 = np.floor(p.min(0)).astype(int) - 1
            x1, y1 = np.ceil(p.max(0)).astype(int) + 2
            x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, WORK), min(y1, WORK)
            d = (p[1, 1] - p[2, 1]) * (p[0, 0] - p[2, 0]) + (p[2, 0] - p[1, 0]) * (p[0, 1] - p[2, 1])
            if abs(d) < 1e-9 or x1 <= x0 or y1 <= y0:
                continue
            y, x = np.mgrid[y0:y1, x0:x1]
            a = ((p[1, 1] - p[2, 1]) * (x - p[2, 0]) + (p[2, 0] - p[1, 0]) * (y - p[2, 1])) / d
            b = ((p[2, 1] - p[0, 1]) * (x - p[2, 0]) + (p[0, 0] - p[2, 0]) * (y - p[2, 1])) / d
            c = 1.0 - a - b
            rim = 1.2 / max(np.sqrt(abs(d)), 1.0)           # (a point's width over the edge: the seams get their light too)
            inside = (a >= -rim) & (b >= -rim) & (c >= -rim)
            w = np.stack([a, b, c], -1)[inside]
            self.at[y0:y1, x0:x1][inside] = w @ pos[t]
            self.way[y0:y1, x0:x1][inside] = w @ normal[t]
        self.x, self.y, self.z = (np.nan_to_num(self.at[..., i], nan=-9.0) for i in range(3))
        self.there = ~np.isnan(self.at[..., 0])

    def colour(self, rgb, near, far):
        """1 where the picture has this colour (0 .. 255 each), 0 from `far` off it on (a distance in the same numbers)."""
        d = np.sqrt((((self.rgb * 255.0) - np.array(rgb, float)) ** 2).sum(-1))
        return smooth(far, near, d)


def soft(a, px):
    return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(px)), float) / 255.0


def pieces(on):
    """Each piece of a mask (points that touch each other) by a number of its own, 0 outside; how many there are."""
    top, runs, parent = [], [], []

    def root(i):
        while parent[i] != i:
            parent[i] = i = parent[parent[i]]
        return i

    for y in range(on.shape[0]):
        row = np.flatnonzero(np.diff(np.concatenate([[0], on[y].astype(np.int8), [0]])))
        now = []
        for x0, x1 in zip(row[::2], row[1::2]):
            i = len(parent)
            parent.append(i)
            for a, b, j in top:
                if a <= x1 and b >= x0:
                    parent[root(j)] = root(i)
            now.append((x0, x1, i))
        runs += [(y,) + r for r in now]
        top = now
    names, out = {}, np.zeros(on.shape, int)
    for y, x0, x1, i in runs:
        out[y, x0:x1] = names.setdefault(root(i), len(names) + 1)
    return out, len(names)


def whole(a, least):
    """Without the pieces smaller than `least` points of the fine picture."""
    n, _ = pieces(a > 0.2)
    big = np.bincount(n.ravel()) >= least
    big[0] = False
    return a * soft(big[n], 0.8)


def clean(a, floor=0.25, px=1.2):
    """Single points go, the rest closes to one line."""
    a = soft(a, px)
    return smooth(floor, floor + 0.45, a)


def noise(p, seed):
    """Soft noise in space, 0 .. 1 (p: points, one unit a lump)."""
    f = np.floor(p).astype(np.int64)
    d = p - f
    d = d * d * (3.0 - 2.0 * d)
    out = np.zeros(p.shape[:-1])
    for i in range(8):
        c = [(i >> k) & 1 for k in range(3)]
        h = ((f[..., 0] + c[0]) * 73856093 ^ (f[..., 1] + c[1]) * 19349663 ^ (f[..., 2] + c[2]) * 83492791 ^ seed * 2654435761) & 0xFFFFFFFF
        h = (h ^ (h >> 15)) * 2246822519 & 0xFFFFFFFF
        h = (h ^ (h >> 13)) * 3266489917 & 0xFFFFFFFF
        out += (h ^ (h >> 16)) / 4294967296.0 * np.prod([d[..., k] if c[k] else 1.0 - d[..., k] for k in range(3)], axis=0)
    return out


# ---------------------------------------------------------------- the bodies

def cheel(b):
    """The cream borders of his poncho: its hem, its cuffs, the rim of his hood. Not his face, his hands or the glass round his neck."""
    cream = smooth(0.42, 0.62, b.high) * smooth(0.50, 0.36, b.sat) * smooth(-0.005, 0.03, b.rgb[..., 0] - b.rgb[..., 2])
    face = (np.abs(b.x) < 0.066) & (b.y > 1.55) & (b.y < 1.716) & (b.z > 0.09)
    return clean(whole(cream * ~face, 90))


def garaj(b):
    """Water on his overalls, from the boots to the belt: runs that hang down the cloth, and a little of it everywhere. Not on
    the tools, the bags, his arms or above the belt."""
    teal = smooth(0.0, 0.035, b.rgb[..., 1] - b.rgb[..., 0]) * smooth(0.0, 0.03, b.rgb[..., 2] - b.rgb[..., 0])
    p = np.stack([b.x, b.y, b.z], -1)
    runs = smooth(0.50, 0.86, 0.6 * noise(p * [74.0, 4.2, 74.0], 3) + 0.4 * noise(p * [150.0, 9.0, 150.0], 8)) ** 1.3
    low = (b.y > 0.0) * smooth(1.06, 0.98, b.y) * (np.abs(b.x) < 0.42)
    boots = smooth(0.17, 0.12, b.y) * smooth(-0.1, 0.5, b.way[..., 1]) * 0.7
    return soft(np.maximum(teal * (0.2 + 0.8 * runs) * low, boots * (b.y > 0.0) * (0.3 + 0.7 * runs)), 0.9)


def koel(b):
    """The lamp of the radio at her belt: the upper of its two knobs, and its light on the box round it."""
    far = np.sqrt((b.x + 0.132) ** 2 + (b.y - 1.138) ** 2 + (b.z - 0.124) ** 2)
    return np.maximum(smooth(0.0135, 0.0095, far), 0.3 * smooth(0.045, 0.012, far))


def jugnu(b):
    """The glass of the two lamps on her harness, a reflecting line along the middle of each strap, and a reflecting band round
    each forearm and each shin. The strips are not in her clothes' colours: the place says where they are."""
    dark = smooth(0.34, 0.24, b.high) * b.there
    x = np.abs(b.x)
    straps = dark * np.where(b.z > 0.0, (x > 0.05) & (x < 0.155), x < 0.17) * (b.y > 1.0) * (b.y < 1.42)
    lines = straps * smooth(0.74, 0.86, soft(straps, 6.0)) * smooth(1.13, 1.16, b.y)
    glass = smooth(0.34, 0.46, b.high) * smooth(0.5, 0.36, b.sat) * (x > 0.06) * (x < 0.15) * (np.abs(b.y - 1.373) < 0.034) * (b.z > 0.05)
    lamps = clean(glass, 0.15, 2.0)

    def band(along, at, wide):
        return smooth(wide * 0.5 + 0.004, wide * 0.5 - 0.002, np.abs(along - at))
    sleeve, shin = (x > 0.3) * b.there, (b.y < 0.6) * (x < 0.35) * b.there
    bands = sleeve * band(x, 0.43, 0.03) + shin * band(b.y, 0.38, 0.034)
    return np.clip(np.maximum(np.maximum(whole(clean(lines, 0.2, 1.0), 200) * 0.6, lamps), 0.65 * soft(bands, 0.8)), 0, 1)


GLOWS = {"cheel": cheel, "garaj": garaj, "koel": koel, "jugnu": jugnu}


def make(body):
    b = Body(body)
    a = GLOWS[body](b) * b.there
    small = Image.fromarray((np.clip(a, 0, 1) * 255.0 + 0.5).astype(np.uint8)).resize((SIZE, SIZE), Image.BOX)
    return small


def main():
    p = argparse.ArgumentParser()
    p.add_argument("body", nargs="*")
    p.add_argument("--out")
    p.add_argument("--check", action="store_true")
    a = p.parse_args()
    wrong = 0
    for body in a.body or sorted(GLOWS):
        file, made = os.path.join(BODIES, body + "_glow.png"), make(body)
        if a.check:
            same = os.path.exists(file) and np.array_equal(np.asarray(Image.open(file)), np.asarray(made))
            wrong += not same
            print(body + "_glow.png: " + ("as this script makes it" if same else "NOT as this script makes it"))
            continue
        out = a.out or file
        made.save(out, optimize=True)
        print(out, made.size, made.mode, os.path.getsize(out), "bytes, %.1f %% of it lit" % (np.asarray(made).mean() / 2.55))
    return 1 if wrong else 0


if __name__ == "__main__":
    sys.exit(main())
