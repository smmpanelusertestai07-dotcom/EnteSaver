#!/usr/bin/env python3
"""Makes the glow map of a character made in Meshy (assets/character/meshy/, tools/character/meshy_fit.py):
KEY_glow.png beside its base colour map, the texels of its neon trim in their own colour and every
other texel black, and records it in manifest.json (the entry's "glow": its file, size and energy).
The game lights the trim with it on MEDIUM graphics and up, as it lights the outfits' glow
(scripts/bundle_body.gd; CharacterModel.glow_wanted: off on LOW, where the map is never loaded).
Pure Python (numpy + Pillow); the same output every run.

usage: python3 tools/character/meshy_glow.py [KEY ...]     (default: every body GLOWS lists)

Which texels glow (GLOWS, per body): those of the trim's hue whose colour is strong and bright
enough, each by how surely it is trim: a smooth step in from the hue range's edges (SOFT_DEG), in
saturation and in brightness, so the lines keep soft edges and the greyish or dark fabric of the
same hue stays dark. NIGHT ALPHA's hero (hero_75) is the one body that glows: its cyan lines are
thin lines on black (about 3 % of the map). The other bodies' trims are whole panels of their colour
(orange, purple, yellow: 11 to 12 % of each map), which would glow as patches, not lines.
The map is RGB (the trim's own colour; the game multiplies it by the entry's energy) at GLOW_PX, a
quarter of the base colour map's texels: the lines are mostly 4 to 10 texels wide there, and the game
imports it VRAM compressed with mipmaps (tools/qa/texture_import.py), about 0.7 MiB of video memory.
"""
import json
import os
import sys

import numpy as np
from PIL import Image

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
DIR = os.path.join(ROOT, "assets", "character", "meshy")
GLOW_PX = 1024
SOFT_DEG = 12.0
# key -> hue range (deg), saturation and brightness ramps ([from, to]: 0 below, 1 above), energy
GLOWS = {
    "hero_75": {"hue": (170.0, 200.0), "sat": (0.45, 0.6), "val": (0.28, 0.45), "energy": 1.6},
}


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def glow_map(albedo, spec):
    """The glow map (H x W x 3, 0..1) of a base colour map (H x W x 3, 0..1)."""
    r, g, b = albedo[..., 0], albedo[..., 1], albedo[..., 2]
    hi = albedo.max(axis=-1)
    lo = albedo.min(axis=-1)
    d = hi - lo
    safe = np.where(d > 1e-6, d, 1.0)
    hue = np.where(hi == r, ((g - b) / safe) % 6.0, np.where(hi == g, (b - r) / safe + 2.0, (r - g) / safe + 4.0)) * 60.0
    hue = np.where(d > 1e-6, hue, -1.0)
    sat = np.where(hi > 1e-6, d / np.where(hi > 1e-6, hi, 1.0), 0.0)
    h0, h1 = spec["hue"]
    w = smoothstep(h0 - SOFT_DEG, h0, hue) * (1.0 - smoothstep(h1, h1 + SOFT_DEG, hue))
    w *= smoothstep(spec["sat"][0], spec["sat"][1], sat) * smoothstep(spec["val"][0], spec["val"][1], hi)
    return albedo * w[..., None]


def make(key, man, dir_=DIR):
    entry = next((c for c in man.get("characters", []) if c.get("key") == key), None)
    if entry is None:
        raise SystemExit("%s: not in manifest.json" % key)
    spec = GLOWS[key]
    src = os.path.join(dir_, entry["textures"]["albedo"])
    albedo = np.asarray(Image.open(src).convert("RGB"), dtype=np.float64) / 255.0
    glow = glow_map(albedo, spec)
    img = Image.fromarray(np.round(np.clip(glow, 0.0, 1.0) * 255.0).astype(np.uint8))
    if img.size != (GLOW_PX, GLOW_PX):
        img = img.resize((GLOW_PX, GLOW_PX), Image.LANCZOS)
    name = key + "_glow.png"
    img.save(os.path.join(dir_, name), optimize=True)
    share = float((np.asarray(img, dtype=np.float64).max(axis=-1) > 32.0).mean())
    entry["glow"] = {"file": name, "px": GLOW_PX, "energy": spec["energy"]}
    print("%s: %s, %d px, %.1f %% of its texels lit" % (key, name, GLOW_PX, 100.0 * share))


def main():
    keys = sys.argv[1:] or sorted(GLOWS)
    for k in keys:
        if k not in GLOWS:
            raise SystemExit("%s: no glow (GLOWS lists %s)" % (k, ", ".join(sorted(GLOWS))))
    path = os.path.join(DIR, "manifest.json")
    man = json.load(open(path))
    for k in keys:
        make(k, man)
    with open(path, "w") as f:
        json.dump(man, f, indent=1)
        f.write("\n")


if __name__ == "__main__":
    main()
