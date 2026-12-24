"""The picture of the muddy water that rises in a hall (Unity: Game/World/WaterSurface.cs, Shaders/Resources/Water.shader).

Usage: python3 make_water.py [out.png]
Writes the 256 x 256 tile WaterRipple.png (default: beside the shader in the Unity project), plain numbers in four
channels, not a colour picture (it is imported as linear data):
  R, G  the ripples' slope along the tile's width and height, 0.5 is flat
  B     torn foam: a threshold of 1 - x leaves the share x of the tile white
  A     long streaks of silt, dark to light, as often dark as light
Everything is periodic, so the tile has no seam; one seed, so the same bytes come out every time. numpy and PIL only.
"""
from __future__ import annotations

import os
import sys

import numpy as np
from PIL import Image

N = 256
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "Unity", "Assets", "WolfArena", "Shaders", "Resources", "WaterRipple.png"))


def waves(rng, low, high, spread, along=0.0):
    """Periodic noise of the wave numbers low .. high (waves over the tile), running within `spread` rad of `along`."""
    f = np.fft.fftfreq(N, 1.0 / N)
    fx, fy = np.meshgrid(f, f)
    k = np.hypot(fx, fy)
    turn = np.abs(np.angle(np.exp(1j * (np.arctan2(fy, fx) - along))))
    turn = np.minimum(turn, np.pi - turn)
    with np.errstate(divide="ignore"):
        size = np.where((k >= low) & (k <= high), k ** -1.6, 0.0) * np.exp(-((turn / spread) ** 2))
    spec = size * (rng.standard_normal((N, N)) + 1j * rng.standard_normal((N, N)))
    out = np.fft.ifft2(spec).real
    return (out - out.mean()) / out.std()


def even(a):
    """The same picture with every value 0 .. 1 as often as every other (its rank)."""
    order = np.argsort(a, axis=None, kind="stable")
    rank = np.empty(a.size)
    rank[order] = (np.arange(a.size) + 0.5) / a.size
    return rank.reshape(a.shape)


def cells(rng, count):
    """Distance to the nearest and the second nearest of `count` x `count` jittered points, in cells, wrapped around."""
    p = (np.arange(N) + 0.5) * count / N
    x, y = np.meshgrid(p, p)
    jitter = rng.random((count, count, 2))
    near = np.full((N, N), 9.0)
    second = np.full((N, N), 9.0)
    for j in range(-1, count + 1):
        for i in range(-1, count + 1):
            px, py = jitter[j % count, i % count]
            d = np.hypot(x - i - px, y - j - py)
            second = np.where(d < near, near, np.minimum(second, d))
            near = np.minimum(near, d)
    return near, second


def make():
    rng = np.random.default_rng(1220)
    # the ripples: short waves that mostly run one way, their crests drawn together, and a finer chop across them
    h = waves(rng, 4, 11, 0.7) + 0.35 * waves(rng, 10, 26, 1.3, 0.5)
    h = 1.0 - np.abs(np.tanh(h * 0.75)) ** 1.25
    f = np.fft.fft2(h)
    k = np.fft.fftfreq(N, 1.0 / N)
    f *= np.exp(-(np.hypot(*np.meshgrid(k, k)) / 40.0) ** 2)
    h = np.fft.ifft2(f).real
    sx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5
    sy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5
    top = np.percentile(np.hypot(sx, sy), 99.0)
    slope = [np.clip(s / top, -1.0, 1.0) * 0.5 + 0.5 for s in (sx, sy)]
    # the foam: a torn web of two sizes of bubbles, thicker in some places than in others
    web = 0.0
    for count, weight in ((9, 1.0), (21, 0.6)):
        near, second = cells(rng, count)
        web = web + weight * np.exp(-((second - near) / 0.16) ** 2)
    foam = even(web + 0.55 * waves(rng, 2, 7, 3.0) + 0.25 * waves(rng, 14, 50, 3.0))
    # the silt: streaks drawn out the way the ripples run
    y, x = np.mgrid[0:N, 0:N]
    silt = waves(rng, 1, 7, 0.35, np.pi / 2)
    bend = (6.0 * waves(rng, 1, 3, 3.0)).round().astype(int)
    silt = even(silt[(y + bend) % N, x])
    return np.stack([slope[0], slope[1], foam, silt], axis=-1)


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else OUT
    data = np.clip(np.round(make() * 255.0), 0, 255).astype(np.uint8)
    Image.fromarray(data, "RGBA").save(out, optimize=True)
    print("%s: %d x %d, %d bytes" % (out, N, N, os.path.getsize(out)))


if __name__ == "__main__":
    main()
